// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play
{
    /// <summary>
    /// Reprise: what osu!stable shows as a map starts (osu!'s stable source, Player.InitializeWarnings and InitializeMetadataDisplay): its
    /// epilepsy warning in the middle for three seconds (on maps with one, not on a retry), and from the second retry on, how many retries
    /// sliding in at the top left. In a layout 768 high (stable's 480 units times 1.6).
    /// </summary>
    public partial class LegacyMapStart : CompositeDrawable
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        private readonly bool epilepsyWarning;
        private readonly int retries;
        private readonly Container layout;
        private Sprite? warning;
        private OsuSpriteText? retryText;

        public LegacyMapStart(bool epilepsyWarning, int retries)
        {
            this.epilepsyWarning = epilepsyWarning;
            this.retries = retries;

            RelativeSizeAxes = Axes.Both;
            InternalChild = layout = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Height = layout_height,
            };
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            if (epilepsyWarning)
            {
                warning = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Texture = textures.Get(@"Stable/epilepsy@2x"),
                    // 1018 by 406 at @2x.
                    Size = new Vector2(509, 203),
                    Alpha = 0,
                };

                layout.Add(warning);
            }

            // Stable's: from the second retry on.
            if (retries > 1)
            {
                retryText = new OsuSpriteText
                {
                    Text = $@"{retries} retries and counting...",
                    Font = StableFont.Get(14, true),
                    Colour = Color4.White,
                    Position = new Vector2(-20, 30) * u,
                    Alpha = 0,
                };

                layout.Add(retryText);
            }
        }

        // From when gameplay's shown (the player loads before that).
        protected override void LoadComplete()
        {
            base.LoadComplete();

            warning?.FadeIn(200).Then().Delay(2800).FadeOut(400).Expire();

            if (retryText != null)
            {
                using (retryText.BeginDelayedSequence(1000))
                {
                    retryText.MoveTo(new Vector2(0, 30) * u, 500, Easing.Out);
                    retryText.FadeIn(500).Then().Delay(2000).FadeOut(1000).Expire();
                }
            }
        }

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Width = DrawWidth / unit;
        }
    }

    /// <summary>
    /// Reprise: osu!stable's loading spinner (pStatusDialog.CreateSpinner): its beatmap import spinner in one of its four colours, turning
    /// once every 1.5 seconds and popping in.
    /// </summary>
    public partial class LegacyLoadingSpinner : CompositeDrawable
    {
        private static readonly Color4[] colours =
        {
            new Color4(255, 192, 0, 255),
            new Color4(0, 202, 0, 255),
            new Color4(18, 124, 255, 255),
            new Color4(242, 24, 57, 255),
        };

        private readonly Sprite spinner;

        public LegacyLoadingSpinner()
        {
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            // 212 at @2x.
            Size = new Vector2(106);
            Alpha = 0;

            InternalChild = spinner = new Sprite
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
                Colour = colours[osu.Framework.Utils.RNG.Next(colours.Length)],
            };
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            spinner.Texture = textures.Get(@"Stable/beatmapimport-spinner@2x");
        }

        /// <summary>Shown after a second (if it's still wanted then), as stable's shows while a map takes a while to load.</summary>
        public void ShowAfterDelay()
        {
            ClearTransforms();
            Alpha = 0;
            spinner.Spin(1500, RotationDirection.Clockwise);

            using (BeginDelayedSequence(1000))
            {
                this.FadeIn(400);
                spinner.ScaleTo(0.5f).ScaleTo(1.3f, 200, Easing.Out).Then().ScaleTo(0.9f, 200, Easing.In).Then().ScaleTo(1, 100, Easing.Out);
            }
        }

        protected override void Update()
        {
            base.Update();

            // Its size in a layout 768 high.
            if (Parent != null)
                Scale = new Vector2(Parent.DrawHeight / 768);
        }

        public new void Hide()
        {
            ClearTransforms();
            this.FadeOut(Alpha > 0 ? 500 : 0);
        }
    }
}
