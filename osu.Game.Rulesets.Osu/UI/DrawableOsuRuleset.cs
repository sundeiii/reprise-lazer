// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Input;
using osu.Framework.Input.StateChanges;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Input.Handlers;
using osu.Game.Replays;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Configuration;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osuTK;
using static osu.Game.Input.Handlers.ReplayInputHandler;

namespace osu.Game.Rulesets.Osu.UI
{
    public partial class DrawableOsuRuleset : DrawableRuleset<OsuHitObject>
    {
        private Bindable<bool>? cursorHideEnabled;

        public new OsuInputManager KeyBindingInputManager =>
            (OsuInputManager)base.KeyBindingInputManager;

        public new OsuPlayfield Playfield =>
            (OsuPlayfield)base.Playfield;

        protected new OsuRulesetConfigManager Config =>
            (OsuRulesetConfigManager)base.Config;

        // Hidden Relax state.
        private readonly RelaxHitTiming relaxTiming = new RelaxHitTiming();

        private bool relaxWasEnabled;
        private bool relaxIsDown;
        private bool relaxWasLeft;
        private double relaxLastStateChangeTime;

        // Companion Relax tapping like a real player (GameplayOverrides.RelaxTappingProfileName); null for perfect tapping.
        private RelaxTapper? overrideTapper;
        private string overrideProfileName = string.Empty;
        private RelaxTappingProfile? overrideProfile;
        private bool overrideCopyTiming;

        // Aim correction is a soft magnet, not a lock. Each frame the cursor is set to the player's live hand position plus a
        // fraction of the way toward the next circle — an offset on top of their own movement, never a fixed destination. It stays
        // glued to the hand (smooth under raw input, no snap-back), and the fraction (the envelope) ramps in before the hit and
        // fades out after, so blocking the child's own movement to avoid a double-sampled trail never causes a jump.
        private const double aim_pull_fallback_lead = 90; // real ms the magnet ramps over before the hit, with no measured profile
        private const double aim_pull_tail = 40;          // real ms the magnet fades out over after the hit
        private const float aim_pull_strength = 0.85f;    // peak fraction toward the centre at the hit (lands within the circle, not dead centre)
        private const double aim_pull_cap = 60;           // AimCorrectionStrength caps the range here; the approach timing is read at this distance

        private DrawableHitCircle? aimPullCircle;          // the circle currently magnetised toward (kept through its post-hit fade)
        private Vector2 aimPullPosition;                   // its playfield position, remembered so the fade continues after it is hit or gone
        private float aimPullRadius;                       // its radius, remembered too: a pooled circle loses its HitObject once freed
        private double aimPullHitTime;
        private bool aimMagnetBlocking;

        // The aim correction moves like xootynator by default — you don't have to pick her as the companion player. If the picked
        // player has their own measured aim, it uses theirs instead; otherwise (anyone, or no one, picked) it stays xootynator's.
        private static readonly RelaxTappingProfile.AimMovement? default_aim_movement = RelaxTappingProfile.Load("xootynator")?.Aim;
        private string? aimProfileName;
        private RelaxTappingProfile.AimMovement? aimMovement = default_aim_movement;

        public DrawableOsuRuleset(
            Ruleset ruleset,
            IBeatmap beatmap,
            IReadOnlyList<Mod>? mods = null)
            : base(ruleset, beatmap, mods)
        {
        }

        [BackgroundDependencyLoader]
        private void load(ReplayPlayer? replayPlayer)
        {
            if (replayPlayer != null)
            {
                ReplayAnalysisOverlay analysisOverlay;

                PlayfieldAdjustmentContainer.Add(
                    analysisOverlay =
                        new ReplayAnalysisOverlay(
                            replayPlayer.Score.Replay));

                Overlays.Add(
                    analysisOverlay.CreateProxy().With(
                        proxy =>
                            proxy.Depth =
                                float.NegativeInfinity));

                replayPlayer.AddSettings(
                    new ReplayAnalysisSettings(Config));

                cursorHideEnabled =
                    Config.GetBindable<bool>(
                        OsuRulesetSetting
                            .ReplayCursorHideEnabled);

                cursorHideEnabled.BindValueChanged(
                    enabled =>
                        Playfield.Cursor.FadeTo(
                            enabled.NewValue ? 0 : 1),
                    true);
            }
        }

        protected override void Update()
        {
            base.Update();

            updateOverrideRelax();
            updateOverrideAimCorrection();
        }

        private void updateOverrideRelax()
        {
            bool enabled = GameplayOverrides.Relax;

            /*
             * Never generate Relax input while watching a replay.
             */
            bool hasReplay =
                KeyBindingInputManager.ReplayInputHandler != null;

            if (hasReplay)
            {
                if (relaxWasEnabled)
                    disableOverrideRelax();

                relaxWasEnabled = false;
                return;
            }

            /*
             * Detect live setting changes.
             */
            if (enabled != relaxWasEnabled)
            {
                relaxWasEnabled = enabled;

                if (enabled)
                    enableOverrideRelax();
                else
                    disableOverrideRelax();
            }

            if (!enabled)
                return;

            /*
             * Reprise: a picked tapping profile taps like that player; otherwise the simple alternating press below.
             */
            string profileName = GameplayOverrides.RelaxTappingProfileName;

            if (profileName != overrideProfileName)
            {
                overrideProfileName = profileName;
                overrideProfile = RelaxTappingProfile.Load(string.IsNullOrEmpty(profileName) ? null : profileName);
                overrideTapper?.ReleaseAll();
                overrideTapper = null;
            }

            if (overrideProfile != null)
            {
                if (overrideTapper == null || overrideCopyTiming != GameplayOverrides.RelaxCopyTiming)
                {
                    releaseRelaxInput();
                    overrideTapper?.ReleaseAll();
                    overrideCopyTiming = GameplayOverrides.RelaxCopyTiming;
                    overrideTapper = new RelaxTapper(KeyBindingInputManager, Beatmap.HitObjects, overrideRelaxRate(), overrideProfile, overrideCopyTiming);
                }

                overrideTapper.Update(Playfield);
                return;
            }

            if (overrideTapper != null)
            {
                overrideTapper.ReleaseAll();
                overrideTapper = null;
            }

            bool requiresHold = false;
            bool requiresHit = false;

            double time = Playfield.Clock.CurrentTime;

            foreach (DrawableOsuHitObject drawable in
                     Playfield.HitObjectContainer
                              .AliveObjects
                              .OfType<DrawableOsuHitObject>())
            {
                /*
                 * Not close enough to the object's hit time.
                 */
                if (time <
                    drawable.HitObject.StartTime -
                    OsuModRelax.RELAX_LENIENCY)
                {
                    break;
                }

                if (drawable.Judged)
                    forgetRelaxTiming(drawable);

                /*
                 * Already judged, or beyond the object's
                 * hittable duration.
                 */
                if (drawable.IsHit ||
                    drawable.HitObject is IHasDuration duration &&
                    time > duration.EndTime)
                {
                    continue;
                }

                switch (drawable)
                {
                    case DrawableHitCircle circle:
                        handleHitCircle(circle);
                        break;

                    case DrawableSlider slider:
                        /*
                         * Handles overlapping / 2B slider heads.
                         */
                        if (!slider.HeadCircle.IsHit)
                            handleHitCircle(slider.HeadCircle);

                        /*
                         * Holding presses the key, which would hit the slider
                         * head early, so only hold once the hit time is reached.
                         */
                        if (time >=
                            getRelaxHitTime(
                                slider.HeadCircle.HitObject))
                        {
                            requiresHold |=
                                slider.SliderInputManager
                                      .IsMouseInFollowArea(
                                          slider.Tracking.Value);
                        }

                        break;

                    case DrawableSpinner spinner:
                        requiresHold |=
                            spinner.HitObject.SpinsRequired > 0;
                        break;
                }
            }

            if (requiresHit)
            {
                changeRelaxState(false, time);
                changeRelaxState(true, time);
            }

            if (requiresHold)
            {
                changeRelaxState(true, time);
            }
            else if (relaxIsDown &&
                     time - relaxLastStateChangeTime >
                     AutoGenerator.KEY_UP_DELAY)
            {
                changeRelaxState(false, time);
            }

            void handleHitCircle(
                DrawableHitCircle circle)
            {
                if (!circle.HitArea.IsHovered)
                    return;

                double hitTime =
                    getRelaxHitTime(circle.HitObject);

                if (time < hitTime)
                    return;

                Debug.Assert(
                    circle.HitObject.HitWindows != null);

                requiresHit |=
                    circle.HitObject.HitWindows.CanBeHit(
                        time -
                        circle.HitObject.StartTime);
            }
        }

        private double getRelaxHitTime(OsuHitObject hitObject) =>
            relaxTiming.GetHitTime(
                hitObject,
                GameplayOverrides.RelaxOffset,
                GameplayOverrides.RelaxJitter);

        private double overrideRelaxRate() =>
            Mods.OfType<IApplicableToRate>().Aggregate(1.0, (r, m) => m.ApplyToRate(0, r));

        private void forgetRelaxTiming(DrawableOsuHitObject drawable)
        {
            relaxTiming.Forget(drawable.HitObject);

            if (drawable is DrawableSlider slider)
                relaxTiming.Forget(slider.HeadCircle.HitObject);
        }

        private void updateOverrideAimCorrection()
        {
            if (!GameplayOverrides.AimAssist || KeyBindingInputManager.ReplayInputHandler != null)
            {
                stopAimMagnet();
                return;
            }

            // Default to xootynator's aim; a picked player with their own measured aim uses theirs instead.
            string profileName = GameplayOverrides.RelaxTappingProfileName;

            if (profileName != aimProfileName)
            {
                aimProfileName = profileName;
                aimMovement = RelaxTappingProfile.Load(profileName)?.Aim ?? default_aim_movement;
            }

            double time = Playfield.Clock.CurrentTime;
            double rate = overrideRelaxRate();

            // How early the magnet ramps, from the player's measured approach duration (real ms) on the gameplay clock (map ms, which
            // runs rate times faster), and how long it fades out after the hit.
            double lead = Math.Clamp(aimMovement?.ApproachMs(aim_pull_cap) ?? aim_pull_fallback_lead, 25, 150) * rate;
            double tail = aim_pull_tail * rate;

            // Let the current pull fade out fully, then release it (kept through the hit so control returns smoothly, not abruptly).
            if (aimPullCircle != null && time > aimPullHitTime + tail)
                aimPullCircle = null;

            // Acquire the next circle once free: the nearest un-hit circle or slider head whose hit is now within a lead.
            if (aimPullCircle == null)
            {
                DrawableOsuHitObject? target =
                    Playfield.HitObjectContainer.AliveObjects
                             .OfType<DrawableOsuHitObject>()
                             .Where(drawable => !drawable.IsHit)
                             .OrderBy(drawable => drawable.HitObject.StartTime)
                             .FirstOrDefault();

                DrawableHitCircle? targetCircle = target is null or DrawableSpinner ? null : getJudgementCircle(target);

                if (targetCircle == null || targetCircle.IsHit)
                {
                    stopAimMagnet();
                    return;
                }

                // Relax clicks at its hit time, so aim at that; otherwise at the object's start.
                double hitTime = GameplayOverrides.Relax
                    ? getRelaxHitTime(targetCircle.HitObject)
                    : targetCircle.HitObject.StartTime;

                if (time < hitTime - lead)
                {
                    stopAimMagnet();
                    return;
                }

                aimPullCircle = targetCircle;
                aimPullPosition = targetCircle.Position;
                aimPullRadius = (float)targetCircle.HitObject.Radius;
                aimPullHitTime = hitTime;
            }

            // The envelope: the fraction of the way the cursor is pulled toward the centre. It ramps up over the lead following the
            // player's measured closing curve (their velocity profile — this is where their feel lives), peaks at the hit so the
            // relax tap lands, then eases back to zero over the tail so the cursor flows off the circle instead of releasing abruptly.
            double timeToHit = aimPullHitTime - time;
            double envelope = timeToHit >= 0
                ? aimMovement?.Closing(Math.Clamp(1 - timeToHit / lead, 0, 1)) ?? smoothstep(1 - timeToHit / lead)
                : (aimMovement?.Closing(1) ?? 1) * Math.Clamp(1 + timeToHit / tail, 0, 1);

            // How far the magnet reaches (osu! px): the AimCorrectionStrength setting, optionally plus the circle's radius, capped.
            float range = GameplayOverrides.AimCorrectionStrength.Value;

            if (GameplayOverrides.AimCorrectionRelative)
                range += aimPullRadius + 1;

            range = Math.Min(range, 60f);

            if (range < 1f)
            {
                stopAimMagnet();
                return;
            }

            // The player's live hand position (read through the input manager from its parent, so it is valid even while blocked).
            Vector2 hand = Playfield.ToLocalSpace(KeyBindingInputManager.HandScreenPosition);

            // Already sitting on a different circle they could hit — on the notes, playing accurately. Don't pull toward the next one:
            // that tug while the hand rests on a note is the wobble on good play. (The target circle itself is handled by the near-gate
            // below, which fades the pull out as they land on it rather than cutting it, so the assist stays smooth.)
            if (handOverHittableCircle(hand, time, aimPullCircle))
            {
                stopAimMagnet();
                return;
            }

            float distance = Vector2.Distance(hand, aimPullPosition);

            // Spatial falloff: full pull when comfortably within range, fading to nothing at its edge so nothing distant tugs.
            float spaceGate = Math.Clamp((range - distance) / (range * 0.25f), 0, 1);

            // Near-gate: fade the pull to nothing over the last half-radius into the circle, so the assist lets go smoothly as the hand
            // lands on it and never nudges a cursor that is already on the note.
            float radius = aimPullRadius;
            float nearGate = Math.Clamp((distance - radius) / (radius * 0.5f), 0, 1);

            float strength = (float)(aim_pull_strength * envelope * spaceGate * nearGate);

            if (strength <= 0.0001f)
            {
                stopAimMagnet();
                return;
            }

            // Block the child's own cursor movement so the trail is not sampled twice a frame (hand, then hand + offset), which would
            // jitter it under raw input. The hand position still comes through from the parent, so the magnet keeps tracking it.
            if (!aimMagnetBlocking)
            {
                KeyBindingInputManager.AllowUserCursorMovement = false;
                aimMagnetBlocking = true;
            }

            KeyBindingInputManager.ApplyAimMagnet(Playfield.ToScreenSpace(aimPullPosition), strength);
        }

        private static double smoothstep(double t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }

        // Hands cursor control back to the player whenever the magnet is not pulling.
        private void stopAimMagnet()
        {
            if (aimMagnetBlocking)
            {
                KeyBindingInputManager.AllowUserCursorMovement = true;
                aimMagnetBlocking = false;
            }
        }

        // Whether the hand is already inside a circle it could hit right now, other than <paramref name="except"/> (the magnet's own
        // target, faded by the near-gate instead): the player is on the notes, so the magnet should keep off.
        private bool handOverHittableCircle(Vector2 hand, double time, DrawableHitCircle? except)
        {
            foreach (var drawable in Playfield.HitObjectContainer.AliveObjects.OfType<DrawableOsuHitObject>())
            {
                DrawableHitCircle? circle = getJudgementCircle(drawable);

                if (circle == null || circle == except || circle.IsHit || circle.HitObject.HitWindows == null)
                    continue;

                if (!circle.HitObject.HitWindows.CanBeHit(time - circle.HitObject.StartTime))
                    continue;

                if (Vector2.Distance(hand, circle.Position) <= circle.HitObject.Radius)
                    return true;
            }

            return false;
        }

        private static DrawableHitCircle?
            getJudgementCircle(
                DrawableOsuHitObject drawable)
        {
            return drawable switch
            {
                DrawableHitCircle circle =>
                    circle,

                DrawableSlider slider
                    when !slider.HeadCircle.IsHit =>
                    slider.HeadCircle,

                _ => null,
            };
        }

        private void enableOverrideRelax()
        {
            /*
             * Prevent physical keyboard/mouse tapping from
             * being sent as gameplay input while hidden
             * Relax is active.
             */
            KeyBindingInputManager.AllowGameplayInputs =
                false;

            /*
             * Start from a released input state.
             */
            releaseRelaxInput();
        }

        private void disableOverrideRelax()
        {
            /*
             * Release any generated key before restoring
             * normal tapping.
             */
            releaseRelaxInput();

            overrideTapper?.ReleaseAll();
            overrideTapper = null;
            overrideProfileName = string.Empty;
            overrideProfile = null;

            KeyBindingInputManager.AllowGameplayInputs =
                true;
        }

        private void changeRelaxState(
            bool down,
            double time)
        {
            if (relaxIsDown == down)
                return;

            relaxIsDown = down;
            relaxLastStateChangeTime = time;

            var state = new ReplayState<OsuAction>
            {
                PressedActions =
                    new List<OsuAction>()
            };

            if (down)
            {
                state.PressedActions.Add(
                    relaxWasLeft
                        ? OsuAction.LeftButton
                        : OsuAction.RightButton);

                relaxWasLeft = !relaxWasLeft;
            }

            state.Apply(
                KeyBindingInputManager.CurrentState,
                KeyBindingInputManager);
        }

        private void releaseRelaxInput()
        {
            if (!relaxIsDown)
                return;

            relaxIsDown = false;

            var state = new ReplayState<OsuAction>
            {
                PressedActions =
                    new List<OsuAction>()
            };

            state.Apply(
                KeyBindingInputManager.CurrentState,
                KeyBindingInputManager);
        }

        public override DrawableHitObject<OsuHitObject>?
            CreateDrawableRepresentation(
                OsuHitObject hitObject) => null;

        public override bool ReceivePositionalInputAt(
            Vector2 screenSpacePos) => true;

        protected override Playfield CreatePlayfield() =>
            new OsuPlayfield();

        protected override PassThroughInputManager
            CreateInputManager() =>
                new OsuInputManager(
                    Ruleset.RulesetInfo);

        public override PlayfieldAdjustmentContainer
            CreatePlayfieldAdjustmentContainer() =>
                new OsuPlayfieldAdjustmentContainer
                {
                    AlignWithStoryboard = true
                };

        protected override ResumeOverlay
            CreateResumeOverlay()
        {
            if (Mods.Any(
                    mod =>
                        mod is OsuModAutopilot
                            or OsuModTouchDevice))
            {
                return new DelayedResumeOverlay
                {
                    Scale = new Vector2(0.65f)
                };
            }

            return new OsuResumeOverlay();
        }

        protected override ReplayInputHandler
            CreateReplayInputHandler(
                Replay replay) =>
                    new OsuFramedReplayInputHandler(
                        replay);

        protected override ReplayRecorder
            CreateReplayRecorder(
                Score score) =>
                    new OsuReplayRecorder(score);

        public override double GameplayStartTime
        {
            get
            {
                if (Objects.FirstOrDefault()
                    is OsuHitObject first)
                {
                    return first.StartTime -
                           Math.Max(
                               2000,
                               first.TimePreempt);
                }

                return 0;
            }
        }
    }
}