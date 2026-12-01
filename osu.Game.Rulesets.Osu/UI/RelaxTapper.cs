// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osuTK;
using static osu.Game.Input.Handlers.ReplayInputHandler;

namespace osu.Game.Rulesets.Osu.UI
{
    /// <summary>
    /// Reprise: presses the gameplay keys the way a real player does, from their measured <see cref="RelaxTappingProfile"/> — the same
    /// tapping <see cref="OsuModRelax"/> does with a profile, for the companion overrides' live Relax (never a replay there, so this only
    /// drives live input). The owner creates one per profile and calls <see cref="Update"/> each frame, and <see cref="ReleaseAll"/> to let go.
    /// </summary>
    public class RelaxTapper
    {
        private readonly OsuInputManager input;
        private readonly RelaxTappingProfile profile;
        private readonly bool copyTiming;
        private readonly double rate;
        private readonly Random random = new Random();

        private readonly Dictionary<OsuHitObject, NotePlan> plans = new Dictionary<OsuHitObject, NotePlan>();
        private double? lastPlannedStart;
        private OsuAction? lastPlannedKey;

        private readonly HashSet<OsuAction> held = new HashSet<OsuAction>();
        private readonly Dictionary<OsuAction, double> releaseAt = new Dictionary<OsuAction, double>();
        private OsuAction lastPressed = OsuAction.LeftButton;

        private Vector2? lastMouse;
        private double lastUpdateTime;
        private double frameInterval = 1000 / 60.0;

        private readonly Dictionary<OsuHitObject, OsuHitObject> nextObject = new Dictionary<OsuHitObject, OsuHitObject>();

        public RelaxTapper(OsuInputManager input, IReadOnlyList<OsuHitObject> objects, double rate, RelaxTappingProfile profile, bool copyTiming)
        {
            this.input = input;
            this.profile = profile;
            this.copyTiming = copyTiming;
            this.rate = rate;

            for (int i = 0; i + 1 < objects.Count; i++)
                nextObject[objects[i]] = objects[i + 1];
        }

        private record NotePlan(OsuAction Key, double Offset, double Hold);

        /// <summary>The latest a late hit on <paramref name="note"/> can safely wait for while the cursor is still on it, as the player's copied timing may want.</summary>
        private double cursorLeaves(OsuHitObject note, DrawableSlider? slider)
        {
            double radius = note.Radius;

            if (slider != null)
                return slider.HitObject.Velocity > 0 && slider.HitObject.Path.Distance > radius ? note.StartTime + 0.8 * radius / slider.HitObject.Velocity : double.PositiveInfinity;

            if (!nextObject.TryGetValue(note, out var next) || next is Spinner)
                return double.PositiveInfinity;

            double distance = Vector2.Distance(note.StackedPosition, next.StackedPosition);
            if (distance <= radius)
                return double.PositiveInfinity;

            return note.StartTime + 0.8 * 0.5 * (next.StartTime - note.StartTime) * radius / distance;
        }

        /// <summary>The key, timing and hold of a note, drawn from the player's measures for the gap before it (in the order notes come).</summary>
        private NotePlan plan(OsuHitObject note)
        {
            if (plans.TryGetValue(note, out var existing))
                return existing;

            double gap = lastPlannedStart is double previous ? (note.StartTime - previous) / rate : double.PositiveInfinity;
            var measures = profile.For(gap);

            OsuAction key;
            if (lastPlannedKey is not OsuAction last || gap >= RelaxTappingProfile.BREAK_GAP)
                key = random.NextDouble() < profile.FirstKeyLeft ? OsuAction.LeftButton : OsuAction.RightButton;
            else if (random.NextDouble() < measures.SwitchFrom(last == OsuAction.LeftButton))
                key = last == OsuAction.LeftButton ? OsuAction.RightButton : OsuAction.LeftButton;
            else
                key = last;

            double offset = 0;

            if (copyTiming)
            {
                double meh = note.HitWindows.WindowFor(HitResult.Meh);
                offset = Math.Clamp(RelaxTappingProfile.Sample(measures.Offset, random, 0) * rate, -meh + 1, meh - 1);
            }

            double hold = Math.Max(10, RelaxTappingProfile.Sample(measures.Hold, random, AutoGenerator.KEY_UP_DELAY) * rate);

            lastPlannedStart = note.StartTime;
            lastPlannedKey = key;
            return plans[note] = new NotePlan(key, offset, hold);
        }

        public void Update(Playfield playfield)
        {
            double time = playfield.Clock.CurrentTime;
            bool requiresHold = false;
            bool pressed = false;
            double lookahead = Math.Max(OsuModRelax.RELAX_LENIENCY, copyTiming ? 200 : 0);

            var mouse = input.CurrentState.Mouse.Position;
            if (time > lastUpdateTime)
                frameInterval = Math.Clamp(Math.Max(time - lastUpdateTime, frameInterval * 0.95), 1, 50);
            var mouseVelocity = lastMouse is Vector2 previous && time > lastUpdateTime ? (mouse - previous) / (float)(time - lastUpdateTime) : Vector2.Zero;
            lastMouse = mouse;
            lastUpdateTime = time;

            foreach (var h in playfield.HitObjectContainer.AliveObjects.OfType<DrawableOsuHitObject>())
            {
                if (time < h.HitObject.StartTime - lookahead)
                    break;

                if (h.IsHit || (h.HitObject is IHasDuration hasEnd && time > hasEnd.EndTime))
                    continue;

                switch (h)
                {
                    case DrawableHitCircle circle:
                        tryHit(circle, null);
                        break;

                    case DrawableSlider slider:
                        if (!slider.HeadCircle.IsHit)
                            tryHit(slider.HeadCircle, slider);

                        requiresHold |= slider.HeadCircle.Judged && slider.SliderInputManager.IsMouseInFollowArea(slider.Tracking.Value);
                        break;

                    case DrawableSpinner spinner:
                        requiresHold |= time >= spinner.HitObject.StartTime && spinner.HitObject.SpinsRequired > 0;
                        break;
                }
            }

            if (requiresHold)
            {
                if (!held.Contains(lastPressed))
                    press(lastPressed, time);
                releaseAt[lastPressed] = Math.Max(releaseAt.GetValueOrDefault(lastPressed), time + 1);
            }

            foreach (var key in held.ToArray())
            {
                if (time >= releaseAt.GetValueOrDefault(key))
                    release(key);
            }

            void tryHit(DrawableHitCircle circle, DrawableSlider? slider)
            {
                if (pressed)
                    return;

                var note = plan(circle.HitObject);
                double pressAt = circle.HitObject.StartTime + (copyTiming ? note.Offset : -OsuModRelax.RELAX_LENIENCY);

                if (!circle.HitArea.IsHovered)
                    return;

                double start = circle.HitObject.StartTime;

                if (!copyTiming)
                {
                    if (time < start - OsuModRelax.RELAX_LENIENCY)
                        return;
                }
                else if (time < pressAt)
                {
                    double leaves = cursorLeaves(circle.HitObject, slider);
                    bool lastChance = time + frameInterval > leaves;
                    bool nearest = time + frameInterval / 2 > pressAt;
                    bool leaving = Vector2.Dot(mouseVelocity, circle.HitArea.ScreenSpaceDrawQuad.Centre - mouse) < 0
                                   && !circle.HitArea.ReceivePositionalInputAt(mouse + mouseVelocity * (float)(frameInterval * 1.5));

                    if (time < start - Math.Max(OsuModRelax.RELAX_LENIENCY, frameInterval) || (!lastChance && !leaving && !nearest))
                        return;
                }

                Debug.Assert(circle.HitObject.HitWindows != null);
                if (!circle.HitObject.HitWindows.CanBeHit(time - circle.HitObject.StartTime))
                    return;

                if (held.Contains(note.Key))
                    release(note.Key);

                press(note.Key, time);
                pressed = true;

                releaseAt[note.Key] = slider != null
                    ? slider.HitObject.EndTime + Math.Max(0, RelaxTappingProfile.Sample(profile.SliderRelease, random, AutoGenerator.KEY_UP_DELAY) * rate)
                    : time + note.Hold;
            }
        }

        public void ReleaseAll()
        {
            if (held.Count == 0)
                return;

            held.Clear();
            applyHeld();
        }

        private void press(OsuAction key, double time)
        {
            held.Add(key);
            lastPressed = key;
            releaseAt[key] = time + AutoGenerator.KEY_UP_DELAY;
            applyHeld();
        }

        private void release(OsuAction key)
        {
            if (!held.Remove(key))
                return;

            applyHeld();
        }

        private void applyHeld()
        {
            var state = new ReplayState<OsuAction> { PressedActions = held.ToList() };
            state.Apply(input.CurrentState, input);
        }
    }
}
