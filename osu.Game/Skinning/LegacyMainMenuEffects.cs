// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.Containers;
using osuTK;

namespace osu.Game.Skinning
{
    /// <summary>
    /// osu!stable's (2015) menu flashes: "menu-flash" up the left and right edges, additive. In kiai, left and right in turn each beat;
    /// otherwise both on a bar's first beat; as bright as the music's left and right (half at most), fading over a beat.
    /// </summary>
    public partial class StableSideFlashes : BeatSyncedContainer
    {
        private Sprite left = null!;
        private Sprite right = null!;

        private int beatIndex;
        private int beatsPerBar = 4;
        private double beatLength = 1000;

        public StableSideFlashes()
        {
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            var texture = textures.Get(@"Stable/menu-flash@2x");

            // Its own size (310x192, as stable draws its textures: their pixels at 1024x768), four times as tall; the left one mirrored.
            var size = new Vector2(310, 192 * 4);

            Children = new Drawable[]
            {
                left = new Sprite
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreRight,
                    Size = size,
                    Scale = new Vector2(-1, 1),
                    Texture = texture,
                    Blending = BlendingParameters.Additive,
                    Alpha = 0,
                },
                right = new Sprite
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Size = size,
                    Texture = texture,
                    Blending = BlendingParameters.Additive,
                    Alpha = 0,
                },
            };
        }

        protected override void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
        {
            base.OnNewBeat(beatIndex, timingPoint, effectPoint, amplitudes);

            this.beatIndex = beatIndex;
            beatsPerBar = Math.Max(1, timingPoint.TimeSignature.Numerator);
            beatLength = timingPoint.BeatLength;
        }

        protected override void Update()
        {
            base.Update();

            var clock = BeatSyncSource.Clock;

            if (clock?.IsRunning != true)
            {
                if (left.Alpha > 0 || right.Alpha > 0)
                {
                    left.FadeOut(50);
                    right.FadeOut(50);
                }

                return;
            }

            bool kiai = IsKiaiTime;

            if (!kiai && (beatIndex % beatsPerBar != 0 || beatIndex <= 0))
                return;

            // Stable's channel levels (0 to 0.5).
            var levels = BeatSyncSource.CurrentAmplitudes;
            float leftLevel = Math.Clamp((2 * levels.LeftChannel * 32768 - 20000) / 45536, 0, 1) / 2;
            float rightLevel = Math.Clamp((2 * levels.RightChannel * 32768 - 20000) / 45536, 0, 1) / 2;
            double fade = Math.Max(300, beatLength);

            // Stable sets this each frame through the beat: up to the level quickly, then away over a beat.
            if (!kiai || beatIndex % 2 == 0)
                flash(left, leftLevel, fade);
            if (!kiai || beatIndex % 2 != 0)
                flash(right, rightLevel, fade);
        }

        private static void flash(Sprite sprite, float level, double fade)
        {
            sprite.ClearTransforms(targetMember: nameof(Alpha));
            sprite.FadeTo(level, 64).Then().FadeOut(fade, Easing.In);
        }
    }

    /// <summary>
    /// osu!stable's (2015) kiai fountains: when a kiai section starts in the menu, a hundred "star2"s burst up from each bottom corner,
    /// falling back down (off the screen's sides they bounce back).
    /// </summary>
    public partial class StableKiaiStars : BeatSyncedContainer
    {
        private Texture? star;
        private bool wasKiai;
        private double lastBurst = double.MinValue;

        private readonly List<(Sprite Sprite, Vector2 Velocity, double Start)> moving = new List<(Sprite, Vector2, double)>();

        public StableKiaiStars()
        {
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            star = textures.Get(@"Stable/star2@2x");
        }

        protected override void Update()
        {
            base.Update();

            var clock = BeatSyncSource.Clock;
            bool kiai = IsKiaiTime && clock?.IsRunning == true;

            // Stable's: only as a kiai section starts (not when it's come into partway), not twice within half a second.
            if (kiai && !wasKiai && Time.Current - lastBurst > 500 && clock != null && Math.Abs(clock.CurrentTime - EffectPoint.Time) < 500)
            {
                burst();
                lastBurst = Time.Current;
            }

            wasKiai = kiai;

            // Stable's physics, in its field (x1.6 here): falling 14.4 faster each frame (at 60 a second), bouncing off the sides.
            float field = 1.6f;
            float gravity = 8 * (1 + 80 / 100f) * 60;

            for (int i = moving.Count - 1; i >= 0; i--)
            {
                var (sprite, velocity, start) = moving[i];

                // Gone once it's faded (not by IsAlive, which isn't set until it's first updated: a new star was dropped at once).
                if (sprite.Parent == null || Time.Current > sprite.LifetimeEnd)
                {
                    moving.RemoveAt(i);
                    continue;
                }

                if (Time.Current < start)
                    continue;

                float seconds = (float)Time.Elapsed / 1000;
                velocity.Y += gravity * seconds;
                sprite.Position += velocity * field * seconds;

                if ((sprite.X < 0 && velocity.X < 0) || (sprite.X > DrawWidth && velocity.X > 0))
                    velocity.X = -velocity.X;

                moving[i] = (sprite, velocity, start);
            }
        }

        private void burst()
        {
            if (star == null)
                return;

            float fieldWidth = DrawWidth / 1.6f;
            int direction = RNG.Next(-1, 2);

            for (int i = 0; i < 100; i++)
            {
                double start = Time.Current + i * 10;
                double duration = RNG.Next(300, 1300);
                float scale = RNG.NextSingle(1, 2.8f);
                float rotationFrom = RNG.NextSingle(-2, 2);
                float rotationTo = RNG.NextSingle(-2, 2);

                foreach (bool fromLeft in new[] { true, false })
                {
                    var velocity = new Vector2(direction * (i - 50f) / 50f * (fromLeft ? 450 : -450) + RNG.Next(-50, 50), RNG.Next(-800, -700));

                    var sprite = new Sprite
                    {
                        Origin = Anchor.Centre,
                        Position = new Vector2(fromLeft ? 100 : fieldWidth - 100, 490) * 1.6f,
                        // "star2" at its own size (33x34 at 1024x768, as stable draws its textures).
                        Size = new Vector2(33, 34),
                        Texture = star,
                        Blending = BlendingParameters.Additive,
                        Alpha = 0,
                    };

                    AddInternal(sprite);

                    using (sprite.BeginAbsoluteSequence(start))
                    {
                        sprite.FadeTo(1).FadeOut(duration, Easing.Out)
                              .ScaleTo(1).ScaleTo(scale, duration, Easing.Out)
                              .RotateTo(MathHelper.RadiansToDegrees(rotationFrom)).RotateTo(MathHelper.RadiansToDegrees(rotationTo), duration, Easing.Out);
                    }

                    sprite.LifetimeEnd = start + duration;
                    moving.Add((sprite, velocity, start));
                }
            }
        }
    }
}
