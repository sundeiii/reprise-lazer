// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Configuration;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Timing;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play
{
    /// <summary>
    /// Reprise: what osu!stable shows as a map starts (osu!'s stable source, Player.InitializeWarnings and InitializeMetadataDisplay): the
    /// map's artist and title large across the screen (the "display title" the server sends with its scores: the artist's line small, the
    /// title's large and bold, each with a twice-as-large faint copy, drifting sideways in turn, in time with the song), its epilepsy warning
    /// in the middle for three seconds (on maps with one, not on a retry), and from the second retry on, how many retries sliding in at the
    /// top left. In a layout 768 high (stable's 480 units times 1.6).
    /// </summary>
    public partial class LegacyMapStart : CompositeDrawable
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        private readonly bool epilepsyWarning;
        private readonly int retries;
        private readonly string[] titleLines;
        private readonly IFrameBasedClock? songClock;
        private Container titleLayer = null!;
        private readonly List<(OsuSpriteText Text, bool Background, bool Right, double FadeIn, double FadeOut)> title = new List<(OsuSpriteText, bool, bool, double, double)>();
        private readonly Container layout;
        private Sprite? warning;
        private OsuSpriteText? retryText;
        private readonly bool dimmed;
        private readonly Bindable<double> dimLevel = new Bindable<double>();

        /// <param name="displayTitle">The server's display title for the map (stable's format: lines split by "|", each maybe starting with
        /// "[size:..,bold:..,colour:r.g.b,wait:..,time:..,hold:..]"); none when empty.</param>
        /// <param name="songClock">The song's clock: the title's timed to it (as stable's, on its audio clock), so seeking back (a replay)
        /// shows it again.</param>
        /// <param name="dimmed">Stable's metadata layer (the title, the warning): darkened as the background is (its background dim).</param>
        public LegacyMapStart(bool epilepsyWarning, int retries, string displayTitle, IFrameBasedClock? songClock, bool dimmed = false)
        {
            this.dimmed = dimmed;
            this.epilepsyWarning = epilepsyWarning;
            this.retries = retries;
            this.songClock = songClock;
            titleLines = string.IsNullOrEmpty(displayTitle) ? Array.Empty<string>() : displayTitle.Split('|');

            RelativeSizeAxes = Axes.Both;
            InternalChild = layout = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Height = layout_height,
            };
        }

        /// <summary>The display title the server sends with a map's scores (TomYum's, as Bancho's): its artist small, then its title.</summary>
        public static string DisplayTitle(string artist, string title) => $@"[bold:0,size:20]{artist}|{title}";

        // Stable's InitializeMetadataDisplay: each line twice (itself, and twice as large, faint and added), from 90 above the middle.
        private void createTitle()
        {
            var lines = new List<OsuSpriteText>();
            var timing = new List<(double fadeIn, double fadeOut)>();
            float y = -90;
            double t1 = 200;
            double t2 = 3800 + titleLines.Length * 800;

            foreach (string line in titleLines)
            {
                if (line.Length == 0)
                    continue;

                float size = 40;
                bool bold = true;
                var colour = Color4.White;
                double wait = 500;
                string text = line;
                int end = line.IndexOf(']');

                if (line[0] == '[' && end > 0)
                {
                    foreach (string format in line.Substring(1, end - 1).Split(','))
                    {
                        string[] keyValue = format.Split(':');
                        if (keyValue.Length != 2)
                            continue;

                        switch (keyValue[0])
                        {
                            case @"size":
                                float.TryParse(keyValue[1], NumberStyles.Float, CultureInfo.InvariantCulture, out size);
                                break;

                            case @"bold":
                                bold = keyValue[1] == @"1";
                                break;

                            case @"colour":
                                string[] rgb = keyValue[1].Split('.');
                                if (rgb.Length == 3 && byte.TryParse(rgb[0], out byte r) && byte.TryParse(rgb[1], out byte g) && byte.TryParse(rgb[2], out byte b))
                                    colour = new Color4(r, g, b, 255);
                                break;

                            case @"wait":
                                double.TryParse(keyValue[1], NumberStyles.Float, CultureInfo.InvariantCulture, out wait);
                                break;

                            case @"time":
                                if (double.TryParse(keyValue[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double time))
                                {
                                    t1 = time;
                                    t2 = t1 + 4000 + titleLines.Length * 800;
                                }

                                break;

                            case @"hold":
                                if (double.TryParse(keyValue[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double hold))
                                    t2 = t1 + hold;
                                break;
                        }
                    }

                    text = line.Substring(end + 1);
                }

                t1 += wait;
                t2 += wait;

                foreach (bool background in new[] { false, true })
                {
                    lines.Add(new TitleText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = text,
                        // Its sizes are in stable's 640x480 (x1.6 in the 1024x768 layout): StableFont.Get's are points (x4/3), so 1.2 times
                        // those (it was a fifth too small).
                        Font = StableFont.Get((background ? size * 2 : size) * 1.2f, bold),
                        Colour = colour,
                        Shadow = true,
                        Blending = background ? BlendingParameters.Additive : BlendingParameters.Inherit,
                        Y = y * u,
                        Alpha = 0,
                    });
                    timing.Add((t1, t2));
                }

                y += 60 * (size / 40);
            }

            for (int i = 0; i < lines.Count; i++)
            {
                // Lines in turn to the right and to the left; all moved up by half their height (and 50).
                lines[i].Y -= (50 + y / 2) * u;
                title.Add((lines[i], i % 2 == 1, i / 2 % 2 == 0, timing[i].fadeIn, timing[i].fadeOut));
                titleLayer.Add(lines[i]);
            }
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures, OsuConfigManager? config)
        {
            // Stable: spriteManagerMetadata.Blackness = the background's, so the title's as dark as the background dim makes it.
            if (dimmed && config != null)
            {
                config.BindWith(OsuSetting.DimLevel, dimLevel);
                dimLevel.BindValueChanged(dim => layout.FadeColour(new Color4((float)(1 - dim.NewValue), (float)(1 - dim.NewValue), (float)(1 - dim.NewValue), 1), 200), true);
            }

            layout.Add(titleLayer = new Container
            {
                RelativeSizeAxes = Axes.Both,
            });

            if (songClock != null)
                titleLayer.Clock = songClock;

            createTitle();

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

            // Stable's from its second retry on; here from the first (the player's choice), in stable's words.
            if (retries > 0)
            {
                retryText = new OsuSpriteText
                {
                    Text = retries == 1 ? @"1 retry and counting..." : $@"{retries} retries and counting...",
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

            // The title at its times in the song, kept (not expired) so seeking back plays it again.
            foreach (var (text, background, right, fadeIn, fadeOut) in title)
            {
                float alpha = background ? 0.1f : 1;
                // Its sideways drift, from its first fade to its last: 50 either way, or (the large copy) half its width.
                float drift = background ? text.DrawWidth / 2 : 50 * u;
                float direction = right ? 1 : -1;
                double length = fadeOut + 500 - fadeIn;

                text.X = -direction * drift;

                using (text.BeginAbsoluteSequence(fadeIn))
                {
                    text.MoveToX(-direction * drift).MoveToX(direction * drift, length);
                    text.FadeOut().FadeTo(alpha, 500).Then().Delay(fadeOut - fadeIn - 500).FadeOut(500);
                }
            }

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

        /// <summary>A line of the title: its fades and drift kept once done, to be played again when the song's sought back.</summary>
        private partial class TitleText : OsuSpriteText
        {
            public override bool RemoveCompletedTransforms => false;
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

        public LegacyLoadingSpinner(Color4? colour = null)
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
                Colour = colour ?? colours[osu.Framework.Utils.RNG.Next(colours.Length)],
            };
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            spinner.Texture = textures.Get(@"Stable/beatmapimport-spinner@2x");
        }

        /// <summary>Whether it sizes itself to its parent's height (a 768-high layout); off where its parent is that layout already.</summary>
        public bool ScaleWithParent { get; init; } = true;

        /// <summary>Shown straight away (stable's song select, while its scores load: in over 200ms).</summary>
        public void ShowNow()
        {
            ClearTransforms();
            spinner.Spin(1500, RotationDirection.Clockwise);
            this.FadeIn(200);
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
            if (ScaleWithParent && Parent != null)
                Scale = new Vector2(Parent.DrawHeight / 768);
        }

        public new void Hide()
        {
            ClearTransforms();
            this.FadeOut(Alpha > 0 ? 500 : 0);
        }
    }
}
