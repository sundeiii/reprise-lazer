// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Audio;
using osu.Game.Graphics.Sprites;
using osu.Game.Input.Bindings;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Volume
{
    /// <summary>
    /// Reprise: osu!stable's volume control (b20151228's): three circles at the bottom of the screen (effects, master, music), the one picked
    /// brighter and larger, each with a white ring around its level and its percentage, over a dark gradient; shown all together, bouncing in,
    /// and gone 0.8 seconds after the last change (1.6 with the cursor in the bottom third). In a layout 768 high (stable's 480 units times 1.6).
    /// </summary>
    public partial class LegacyVolumeControl : CompositeDrawable, IStableVolumeControl
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        private readonly Container layout;
        private readonly Sprite gradient;
        private readonly Meter effect, master, music;
        private readonly Meter[] meters;
        private Meter selected;

        /// <summary>When the control was last shown or changed (it hides itself a while after).</summary>
        private double lastTouched;

        private ISample? sliderSample;

        [Resolved]
        private ISkinSource skin { get; set; } = null!;

        /// <summary>Whether it's on screen (any of its circles).</summary>
        public bool IsShown => meters.Any(m => m.Shown);

        /// <summary>Once it's gone again.</summary>
        public event Action? Hidden;

        public LegacyVolumeControl(Bindable<double> effectVolume, Bindable<double> masterVolume, Bindable<double> musicVolume)
        {
            RelativeSizeAxes = Axes.Both;

            InternalChildren = new Drawable[]
            {
                gradient = new Sprite
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Alpha = 0,
                },
                layout = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Height = layout_height,
                    Children = meters = new[]
                    {
                        effect = new Meter("effect volume", new Vector2(-100, 170) * u, 0.8f, effectVolume),
                        master = new Meter("master volume", new Vector2(0, 140) * u, 1, masterVolume),
                        music = new Meter("music volume", new Vector2(100, 170) * u, 0.8f, musicVolume),
                    }
                },
            };

            selected = master;

            foreach (var meter in meters)
                meter.Hovered = () => select(meter);
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            gradient.Texture = textures.Get(@"Stable/volume-background-gradient@2x");
            // 466 high at stable's 1x (its own texture's half).
            gradient.Height = 466;

            foreach (var meter in meters)
                meter.LoadTextures(textures);

            master.Select(true);
            effect.Select(false);
            music.Select(false);

            skin.SourceChanged += loadSample;
            loadSample();
        }

        private void loadSample() => sliderSample = skin.GetSample(new SampleInfo(@"sliderbar"));

        /// <summary>
        /// The game's volume keys and scrolling, as stable takes them: shown on the first, then each changes the circle picked by 5%; the next and
        /// previous meter picks the one beside it.
        /// </summary>
        public bool Adjust(GlobalAction action, float amount = 1, bool isPrecise = false)
        {
            switch (action)
            {
                case GlobalAction.IncreaseVolume:
                case GlobalAction.DecreaseVolume:
                    // Stable's: the first press only brings it up (on the master circle).
                    if (!showAll())
                        return true;

                    // A scroll comes as "up" by its (signed) amount: down is negative.
                    scroll(selected, (action == GlobalAction.IncreaseVolume ? 1 : -1) * amount, isPrecise);
                    return true;

                case GlobalAction.NextVolumeMeter:
                case GlobalAction.PreviousVolumeMeter:
                    if (!IsShown)
                        return false;

                    int index = Array.IndexOf(meters, selected) + (action == GlobalAction.NextVolumeMeter ? 1 : -1);
                    select(meters[(index + meters.Length) % meters.Length]);
                    return true;
            }

            return false;
        }

        /// <summary>Shows it (as a change elsewhere does); whether it was already up.</summary>
        public bool Touch() => showAll();

        protected override bool OnScroll(ScrollEvent e)
        {
            var over = meters.FirstOrDefault(m => m.IsHovered);
            if (over == null || !IsShown)
                return false;

            select(over);
            scroll(over, e.ScrollDelta.Y, e.IsPrecise);
            return true;
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => IsShown && meters.Any(m => m.ReceivePositionalInputAt(screenSpacePos));

        // A smooth scroll's (or touchpad's) fractions of a notch, kept until they add up to a percent.
        private double scrollAccumulation;

        /// <summary>Stable's 5% a notch (or press); a smooth scroll's small steps added up and applied a percent at a time.</summary>
        private void scroll(Meter meter, double notches, bool isPrecise)
        {
            if (!isPrecise)
            {
                scrollAccumulation = 0;
                change(meter, notches * 0.05);
                return;
            }

            scrollAccumulation += notches * 0.05;

            double whole = Math.Truncate(scrollAccumulation * 100) / 100;

            if (whole == 0)
            {
                showAll();
                return;
            }

            scrollAccumulation -= whole;
            change(meter, whole);
        }

        private double lastSound;

        private void change(Meter meter, double delta)
        {
            showAll();
            double before = meter.Volume.Value;
            meter.Volume.Value = Math.Clamp(Math.Round((before + delta) * 100) / 100, 0, 1);

            // Stable's slider sound, pitched by the level (lower when it's at an end and didn't move).
            // At most every 30ms (a smooth scroll changes it many times a second).
            if (Time.Current - lastSound > 30 && sliderSample?.GetChannel() is SampleChannel channel)
            {
                lastSound = Time.Current;
                channel.Frequency.Value = 1.1 - (0.5 - meter.Volume.Value) * 0.15 * (Math.Abs(meter.Volume.Value - before) > 0.001 ? 1 : 4);
                channel.Play();
            }
        }

        private void select(Meter meter)
        {
            if (selected == meter)
                return;

            selected.Select(false);
            selected = meter;
            selected.Select(true);
            showAll();
        }

        private bool showAll()
        {
            bool wasShown = IsShown;
            lastTouched = Time.Current;

            foreach (var meter in meters)
                meter.Show();

            gradient.FadeIn(300);
            return wasShown;
        }

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Width = DrawWidth / unit;
            // Stable's gradient fills the screen's width; its height is in the layout's units.
            gradient.Scale = new Vector2(1, unit);

            if (!IsShown)
                return;

            // Up 0.8 seconds after the last change, 1.6 with the cursor in the bottom third (on its way to it).
            var mouse = GetContainingInputManager()?.CurrentState.Mouse.Position;
            bool low = mouse != null && ToLocalSpace(mouse.Value).Y > DrawHeight / 3 * 2;

            if (Time.Current - lastTouched > (low ? 1600 : 800))
                HideNow();
        }

        public void HideNow()
        {
            if (!IsShown)
                return;

            foreach (var meter in meters)
                meter.Hide();

            gradient.FadeOut(300);
            Hidden?.Invoke();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (skin.IsNotNull())
                skin.SourceChanged -= loadSample;
        }

        /// <summary>One of stable's volume circles.</summary>
        private partial class Meter : CompositeDrawable
        {
            private static readonly Color4 selected_colour = new Color4(102, 68, 204, 255);
            private static readonly Color4 unselected_colour = new Color4(68, 17, 136, 255);

            public readonly Bindable<double> Volume = new Bindable<double>();

            public Action? Hovered;

            public bool Shown { get; private set; }

            private readonly float scale;
            private readonly Sprite background, foreground, outline;
            private readonly CircularProgress level;
            private readonly Container back, front;
            private readonly OsuSpriteText percent, label;
            private bool isSelected;
            private double shownLevel;

            public Meter(string name, Vector2 position, float scale, Bindable<double> volume)
            {
                this.scale = scale;
                Volume.BindTo(volume);

                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
                Position = position;
                // Stable's circle (175 at 1x), for hovering it.
                Size = new Vector2(175);

                InternalChildren = new Drawable[]
                {
                    back = new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(175),
                        Alpha = 0,
                        Child = background = new Sprite { RelativeSizeAxes = Axes.Both },
                    },
                    // Its level: a white disc from the bottom round clockwise, 40.2 of stable's units across from its middle, under the
                    // middle circle so it shows as a ring round it.
                    level = new CircularProgress
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(40.2f * u * 2),
                        Rotation = 180,
                        InnerRadius = 1,
                        Colour = Color4.White,
                        Alpha = 0,
                    },
                    front = new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(130),
                        Alpha = 0,
                        Children = new Drawable[]
                        {
                            foreground = new Sprite { RelativeSizeAxes = Axes.Both },
                            outline = new Sprite { RelativeSizeAxes = Axes.Both },
                            percent = new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Font = StableFont.Get(14),
                                Colour = Color4.White,
                            },
                        }
                    },
                    label = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        // Stable's: at 220 of its units below the middle of the screen.
                        Y = (220 - position.Y / u) * u,
                        Text = name,
                        Font = StableFont.Get(12),
                        Colour = Color4.White,
                        Alpha = 0,
                    },
                };

                back.Scale = front.Scale = new Vector2(0.6f * scale);
            }

            public void LoadTextures(TextureStore textures)
            {
                background.Texture = textures.Get(@"Stable/volume-circle-bg@2x");
                foreground.Texture = textures.Get(@"Stable/volume-circle-fg@2x");
                outline.Texture = textures.Get(@"Stable/volume-circle-fg2@2x");
            }

            private float targetScale => (isSelected ? 1 : 0.95f) * scale;

            public void Select(bool select)
            {
                isSelected = select;
                background.FadeColour(select ? selected_colour : unselected_colour, 100);
                foreground.FadeColour(select ? selected_colour : unselected_colour, 100);

                if (Shown)
                {
                    back.ScaleTo(targetScale, 600, Easing.OutElastic);
                    front.ScaleTo(targetScale, 600, Easing.OutElastic);
                }
            }

            public new void Show()
            {
                if (Shown)
                    return;

                Shown = true;
                back.FadeIn(80).ScaleTo(targetScale, 600, Easing.OutElastic);
                front.FadeIn(150).ScaleTo(targetScale, 600, Easing.OutElastic);
                label.FadeIn(250);
                shownLevel = 0;
            }

            public new void Hide()
            {
                if (!Shown)
                    return;

                Shown = false;
                back.FadeOut(200).ScaleTo(0.6f * scale, 1000, Easing.Out);
                front.FadeOut(50).ScaleTo(0.6f * scale, 1000, Easing.Out);
                label.FadeOut(250);
            }

            protected override bool OnHover(HoverEvent e)
            {
                Hovered?.Invoke();
                return true;
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) =>
                Shown && Vector2.Distance(ToLocalSpace(screenSpacePos), DrawSize / 2) < 175 / 2f * back.Scale.X;

            protected override void Update()
            {
                base.Update();

                // Its level comes round to the volume (a hundredth of the way per millisecond, as stable's), once it's in.
                if (Shown && front.Alpha > 0.98f)
                {
                    double target = Volume.Value;
                    shownLevel = Math.Clamp(shownLevel + (target - shownLevel) / 100 * Math.Min(Time.Elapsed, 100), 0, 1);
                    percent.Text = $@"{Math.Round(shownLevel * 100)}%";
                }
                else if (!Shown && front.Alpha == 0)
                    percent.Text = string.Empty;

                level.Progress = shownLevel;
                level.Scale = back.Scale;
                level.Alpha = (float)Math.Pow(front.Alpha, 8);
            }
        }
    }
}
