// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using ManagedBass.Fx;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Audio.Effects;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play
{
    /// <summary>
    /// Manage the animation to be applied when a player fails. Applies the animation to children.
    /// Single use and automatically disposed after use.
    /// </summary>
    public partial class FailAnimationContainer : Container
    {
        public Action? OnComplete;

        private readonly DrawableRuleset drawableRuleset;
        private readonly BindableDouble trackFreq = new BindableDouble(1);
        private readonly BindableDouble volumeAdjustment = new BindableDouble(0.5);

        private Container filters = null!;

        private Box redFlashLayer = null!;

        private Track track = null!;

        private AudioFilter failLowPassFilter = null!;
        private AudioFilter failHighPassFilter = null!;

        private const float duration = 2500;

        private SkinnableSound failSample = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private SkinManager? skinManager { get; set; }

        protected override Container<Drawable> Content { get; } = new Container
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            RelativeSizeAxes = Axes.Both,
        };

        /// <summary>
        /// The player screen background, used to adjust appearance on failing.
        /// </summary>
        public BackgroundScreen? Background { private get; set; }

        public FailAnimationContainer(DrawableRuleset drawableRuleset)
        {
            this.drawableRuleset = drawableRuleset;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio, IBindable<WorkingBeatmap> beatmap)
        {
            track = beatmap.Value.Track;
            AddInternal(failSample = new SkinnableSound(new SampleInfo("Gameplay/failsound")));

            AddRangeInternal(new Drawable[]
            {
                filters = new Container
                {
                    Children = new Drawable[]
                    {
                        failLowPassFilter = new AudioFilter(audio.TrackMixer),
                        failHighPassFilter = new AudioFilter(audio.TrackMixer, BQFType.HighPass),
                    },
                },
                Content,
                redFlashLayer = new Box
                {
                    Colour = Color4.Red.Opacity(0.6f),
                    RelativeSizeAxes = Axes.Both,
                    Blending = BlendingParameters.Additive,
                    Depth = float.MinValue,
                    Alpha = 0
                },
            });
        }

        private bool started;
        private bool filtersRemoved;

        /// <summary>
        /// Start the fail animation playing.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if started more than once.</exception>
        public void Start()
        {
            if (started) throw new InvalidOperationException("Animation cannot be started more than once.");
            if (filtersRemoved) throw new InvalidOperationException("Animation cannot be started after filters have been removed.");

            started = true;

            // Reprise: osu!stable's, with its pause and fail menus (OsuSetting.StablePauseMenu) and a legacy skin.
            if (config.Get<bool>(OsuSetting.StablePauseMenu) && skinManager?.CurrentSkin.Value is LegacySkin)
            {
                startStable();
                return;
            }

            this.TransformBindableTo(trackFreq, 0, duration).OnComplete(_ =>
            {
                // Don't reset frequency as the pause screen may appear post transform, causing a second frequency sweep.
                removeFilters(false);
                OnComplete?.Invoke();
            });

            failHighPassFilter.CutoffTo(300);
            failLowPassFilter.CutoffTo(300, duration, Easing.OutCubic);
            failSample.Play();

            track.AddAdjustment(AdjustableProperty.Frequency, trackFreq);
            track.AddAdjustment(AdjustableProperty.Volume, volumeAdjustment);
            volumeAdjusted = true;

            applyToPlayfield(drawableRuleset.Playfield);
            drawableRuleset.Playfield.HitObjectContainer.FadeOut(duration / 2);

            if (config.Get<bool>(OsuSetting.FadePlayfieldWhenHealthLow))
                redFlashLayer.FadeOutFromOne(1000);

            Content.Masking = true;

            Content.Add(new Box
            {
                Colour = Color4.Black,
                RelativeSizeAxes = Axes.Both,
                Depth = float.MaxValue
            });

            Content.ScaleTo(0.85f, duration, Easing.OutQuart);
            Content.RotateTo(1, duration, Easing.OutQuart);
            Content.FadeColour(Color4.Gray, duration);

            // Will be restored by `ApplyToBackground` logic in `SongSelect`.
            Background?.FadeColour(OsuColour.Gray(0.3f), 60);
        }

        /// <summary>
        /// Stops any and all persistent effects added by the ongoing fail animation.
        /// </summary>
        public void Stop()
        {
            failSample.Stop();
            removeFilters();
        }

        private void removeFilters(bool resetTrackFrequency = true)
        {
            filtersRemoved = true;

            if (!started)
                return;

            if (resetTrackFrequency)
                track.RemoveAdjustment(AdjustableProperty.Frequency, trackFreq);

            if (volumeAdjusted)
                track.RemoveAdjustment(AdjustableProperty.Volume, volumeAdjustment);

            if (filters.Parent == null)
                return;

            RemoveInternal(filters, true);
        }

        protected override void Update()
        {
            base.Update();

            if (!started || stable)
                return;

            applyToPlayfield(drawableRuleset.Playfield);
        }

        private bool volumeAdjusted;

        #region Reprise: osu!stable's fail

        // osu!stable's fail, as its Player.updateFailed does it, a step every 60th of a second until the music has stopped: the song's
        // frequency down 300 Hz a step (from 44.1 kHz: 147 steps, about 2.45 s, the last at 300 Hz), so it slows and drops in pitch as one, the notes
        // with it; the hit objects fading 0.007 a step; each object falling (its height ×1.01 a step, so the lower the faster; above the
        // playfield ×0.6) and turning (a random ±0.02 rad first, then 0.01 rad more a step, the way it started). Then the fail menu.
        // No filters, red flash, darkening, shrinking or quieter music: those are lazer's. The fail sound plays as lazer's.

        private const double stable_step = 1000 / 60.0;
        private const int stable_initial_frequency = 44100;
        private const int stable_frequency_step = 300;

        /// <summary>osu!stable's steps until the music stops (it goes on while the frequency is above 101 Hz).</summary>
        public const int STABLE_STEPS = (stable_initial_frequency - 101 + stable_frequency_step - 1) / stable_frequency_step;

        /// <summary>How long osu!stable's fail takes, before its fail menu.</summary>
        public const double STABLE_DURATION = STABLE_STEPS * stable_step;

        private bool stable;

        /// <summary>Whether this fail is osu!stable's.</summary>
        public bool IsStable => stable;
        private double stableStartTime;
        private readonly Dictionary<HitObjectLifetimeEntry, StableFall> stableFalls = new Dictionary<HitObjectLifetimeEntry, StableFall>();

        private sealed class StableFall
        {
            public Vector2 Position;
            public int FirstStep;
            public float FirstRotation;
        }

        private void startStable()
        {
            stable = true;
            stableStartTime = Time.Current;

            // Its last step's frequency (300 Hz of 44.1 kHz), reached as stable's, evenly.
            double endFrequency = (stable_initial_frequency - (STABLE_STEPS - 1) * stable_frequency_step) / (double)stable_initial_frequency;

            this.TransformBindableTo(trackFreq, endFrequency, STABLE_DURATION).OnComplete(_ =>
            {
                removeFilters(false);
                OnComplete?.Invoke();
            });

            failSample.Play();
            track.AddAdjustment(AdjustableProperty.Frequency, trackFreq);

            drawableRuleset.Playfield.HitObjectContainer.FadeTo(Math.Max(0, 1 - STABLE_STEPS * 0.007f), STABLE_DURATION);
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            // The falling: osu!'s objects (whose positions are the playfield's, as stable's sprites').
            if (stable && drawableRuleset.Ruleset.RulesetInfo.OnlineID == 0)
                applyStableFall(drawableRuleset.Playfield, Math.Min(STABLE_STEPS, (int)((Time.Current - stableStartTime) / stable_step) + 1));
        }

        private void applyStableFall(Playfield playfield, int steps)
        {
            foreach (var nested in playfield.NestedPlayfields)
                applyStableFall(nested, steps);

            foreach (var entry in playfield.HitObjectContainer.AliveEntries)
            {
                var obj = entry.Value;

                if (!stableFalls.TryGetValue(entry.Key, out var fall))
                {
                    // Stable stops its movement (and turns from where it is).
                    obj.ClearTransforms(false, nameof(Position));
                    obj.ClearTransforms(false, nameof(Rotation));
                    stableFalls[entry.Key] = fall = new StableFall
                    {
                        Position = obj.Position,
                        FirstStep = steps,
                        FirstRotation = RNG.NextSingle(-0.02f, 0.02f),
                    };
                }

                int n = steps - fall.FirstStep + 1;
                float y = fall.Position.Y < 0 ? fall.Position.Y * MathF.Pow(0.6f, n) : fall.Position.Y * MathF.Pow(1.01f, n);
                float radians = fall.FirstRotation + MathF.Sign(fall.FirstRotation) * 0.01f * (n - 1);

                obj.Position = new Vector2(fall.Position.X, y);
                obj.Rotation = MathHelper.RadiansToDegrees(radians);
            }
        }

        #endregion

        private readonly List<DrawableHitObject> appliedObjects = new List<DrawableHitObject>();

        private void applyToPlayfield(Playfield playfield)
        {
            double failTime = playfield.Time.Current;

            foreach (var nested in playfield.NestedPlayfields)
                applyToPlayfield(nested);

            foreach (var entry in playfield.HitObjectContainer.AliveEntries)
            {
                var obj = entry.Value;

                if (appliedObjects.Contains(obj))
                    continue;

                float rotation = RNG.NextSingle(-90, 90);
                Vector2 originalPosition = obj.Position;
                Vector2 originalScale = obj.Scale;

                dropOffScreen(obj, failTime, rotation, originalScale, originalPosition);

                // need to reapply the fail drop after judgement state changes
                obj.ApplyCustomUpdateState += (_, _) => dropOffScreen(obj, failTime, rotation, originalScale, originalPosition);

                appliedObjects.Add(obj);
            }
        }

        private void dropOffScreen(DrawableHitObject obj, double failTime, float randomRotation, Vector2 originalScale, Vector2 originalPosition)
        {
            using (obj.BeginAbsoluteSequence(failTime))
            {
                obj.RotateTo(randomRotation, duration);
                obj.ScaleTo(originalScale * 0.5f, duration);
                obj.MoveTo(originalPosition + new Vector2(0, 400), duration);
            }
        }
    }
}
