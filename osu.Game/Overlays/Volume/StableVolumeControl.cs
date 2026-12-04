// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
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
    /// Reprise: osu!stable's volume control as it is today (osu!'s stable source, VolumeControlSet and VolumeControl): three circles in the
    /// bottom right (master large in the corner, effects and music small beside it), the one picked white and the others faint, each with a
    /// ring round its level glowing blue, its percentage and its name, over a gradient in the corner; shown all together, bouncing in, and gone
    /// a second after the last change. Hovering one picks it; scrolling over one, or dragging it up and down, changes it. In a layout 768 high
    /// (stable's 480 units times 1.6).
    /// </summary>
    public partial class StableVolumeControl : CompositeDrawable, IStableVolumeControl
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        private readonly Container layout;
        private readonly Sprite gradient;
        private readonly Meter effect, master, music;
        private readonly Meter[] meters;
        private Meter selected;

        private ISample? sliderSample;

        [Resolved]
        private ISkinSource skin { get; set; } = null!;

        public bool IsShown => meters.Any(m => m.Shown);

        public event Action? Hidden;

        public StableVolumeControl(Bindable<double> effectVolume, Bindable<double> masterVolume, Bindable<double> musicVolume)
        {
            RelativeSizeAxes = Axes.Both;

            InternalChild = layout = new Container
            {
                Anchor = Anchor.BottomRight,
                Origin = Anchor.BottomRight,
                Height = layout_height,
                Children = new Drawable[]
                {
                    gradient = new Sprite
                    {
                        Anchor = Anchor.BottomRight,
                        Origin = Anchor.BottomRight,
                        // 554 by 558 at @2x.
                        Size = new Vector2(277, 279),
                        Alpha = 0,
                    },
                    effect = new Meter("effect", new Vector2(115, 75), Vector2.Zero, 0.5f, effectVolume),
                    master = new Meter("master", new Vector2(57, 57), new Vector2(5, 20), 1, masterVolume),
                    music = new Meter("music", new Vector2(87.5f, 110), Vector2.Zero, 0.5f, musicVolume),
                }
            };

            meters = new[] { effect, master, music };
            selected = master;

            foreach (var meter in meters)
            {
                meter.Hovered = () => select(meter);
                meter.Dragged = steps => change(meter, steps / 100.0);
                meter.Volume.ValueChanged += _ => touchIfShown();
            }
        }

        [BackgroundDependencyLoader]
        private void load(TextureStore textures)
        {
            gradient.Texture = textures.Get(@"Stable/volume-background-gradient-latest@2x");

            foreach (var meter in meters)
                meter.LoadTextures(textures);

            master.Select(true);
            effect.Select(false);
            music.Select(false);

            skin.SourceChanged += loadSample;
            loadSample();
        }

        private void loadSample() => sliderSample = skin.GetSample(new SampleInfo(@"sliderbar"));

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

        public bool Touch() => showAll();

        protected override bool OnScroll(ScrollEvent e)
        {
            // Stable's: scrolling with the cursor over a circle changes the one picked (the one under it).
            if (!IsShown || !meters.Any(m => m.IsHovered))
                return false;

            scroll(selected, e.ScrollDelta.Y, e.IsPrecise);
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
            double before = meter.Volume.Value;
            double after = Math.Clamp(Math.Round((before + delta) * 100) / 100, 0, 1);

            if (Math.Abs(after - before) < 0.001)
                return;

            showAll();
            meter.Volume.Value = after;

            // At most every 30ms (a smooth scroll changes it many times a second).
            if (Time.Current - lastSound > 30 && sliderSample?.GetChannel() is SampleChannel channel)
            {
                lastSound = Time.Current;
                channel.Frequency.Value = 1.1 - (0.5 - after) * 0.15;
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

        // Stable's: a change keeps it up (it shows it again).
        private void touchIfShown()
        {
            if (IsShown)
                showAll();
        }

        private bool showAll()
        {
            bool wasShown = master.Shown;

            if (!wasShown)
                select(master);

            foreach (var meter in meters)
                meter.Show();

            return wasShown;
        }

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Width = DrawWidth / unit;

            // The corner's gradient shows as the master circle does.
            gradient.Alpha = master.BackgroundAlpha;

            if (IsShown && meters.All(m => !m.Shown || Time.Current - m.LastShown > 1000))
                HideNow();
        }

        public void HideNow()
        {
            if (!IsShown)
                return;

            foreach (var meter in meters)
                meter.Hide();

            Hidden?.Invoke();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (skin.IsNotNull())
                skin.SourceChanged -= loadSample;
        }

        /// <summary>One of stable's volume circles (VolumeControl).</summary>
        private partial class Meter : CompositeDrawable
        {
            private static readonly Color4 active_colour = Color4.White;
            private static readonly Color4 inactive_colour = new Color4(255, 255, 255, 80);

            public readonly Bindable<double> Volume = new Bindable<double>();

            public Action? Hovered;
            public Action<float>? Dragged;

            public bool Shown { get; private set; }
            public double LastShown { get; private set; }

            public float BackgroundAlpha => background.Alpha;

            private readonly float scale;
            private readonly Sprite background, backgroundMax;
            private readonly GlowRing ring;
            private readonly Container back, front;
            private readonly OsuSpriteText percent, label;
            private float activeScale;
            private double progress;

            public Meter(string name, Vector2 position, Vector2 textOffset, float scale, Bindable<double> volume)
            {
                this.scale = scale;
                Volume.BindTo(volume);

                // In stable's field from the bottom right.
                Anchor = Anchor.BottomRight;
                Origin = Anchor.Centre;
                Position = -position * u;
                Size = new Vector2(120);

                InternalChildren = new Drawable[]
                {
                    back = new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(120),
                        Children = new Drawable[]
                        {
                            background = new Sprite { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new Vector2(120), Alpha = 0 },
                            backgroundMax = new Sprite { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new Vector2(139), Alpha = 0 },
                            // Radius 50, 8 wide, glowing 10 either side.
                            ring = new GlowRing(50, 8, 10) { Anchor = Anchor.Centre, Origin = Anchor.Centre, Alpha = 0 },
                        }
                    },
                    front = new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Alpha = 0,
                        Child = percent = new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Font = StableFont.Get(14),
                            Colour = Color4.White,
                        },
                    },
                    // Its name: its right end 36 (times its size) left of the circle's middle, less its offset (master's a little lower).
                    label = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.CentreRight,
                        Position = new Vector2(-(36 * scale - textOffset.X), textOffset.Y) * u,
                        Text = name,
                        Font = StableFont.Get(12),
                        Colour = Color4.White,
                        Alpha = 0,
                    },
                };
            }

            public void LoadTextures(TextureStore textures)
            {
                background.Texture = textures.Get(@"Stable/volume-circle-bg-latest@2x");
                backgroundMax.Texture = textures.Get(@"Stable/volume-circle-bg-max@2x");
            }

            public void Select(bool active)
            {
                activeScale = active ? 1 : 0.95f;
                background.FadeColour(active ? active_colour : inactive_colour, 100);

                if (Shown)
                {
                    back.ScaleTo(activeScale * scale, 600, Easing.OutElastic);
                    front.ScaleTo(activeScale * scale, 600, Easing.OutElastic);
                }
            }

            public new void Show()
            {
                LastShown = Time.Current;

                if (Shown)
                    return;

                Shown = true;
                background.FadeIn(80);
                ring.FadeIn(80);
                backgroundMax.Alpha = Volume.Value >= 1 ? 1 : 0;
                back.ScaleTo(activeScale * scale, 600, Easing.OutElastic);
                front.FadeIn(150).ScaleTo(activeScale * scale, 600, Easing.OutElastic);
                label.FadeIn(250);
                progress = 0;
            }

            public new void Hide()
            {
                if (!Shown)
                    return;

                Shown = false;
                background.FadeOut(200);
                ring.FadeOut(200);
                backgroundMax.FadeOut(200);
                back.ScaleTo(0.6f * activeScale * scale, 1000, Easing.Out);
                front.FadeOut(50).ScaleTo(0.6f * activeScale * scale, 1000, Easing.Out);
                label.FadeOut(250);
                progress = 0;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                back.Scale = front.Scale = new Vector2(0.6f * activeScale * scale);

                // At 100%, its glowing outline.
                Volume.BindValueChanged(v =>
                {
                    if (!Shown)
                        return;

                    if (v.NewValue >= 1)
                        backgroundMax.FadeIn(150);
                    else
                        backgroundMax.FadeOut(150);
                });
            }

            protected override bool OnHover(HoverEvent e)
            {
                Hovered?.Invoke();
                return true;
            }

            // Stable's: pressed on, then dragged up or down, a step a pixel.
            protected override bool OnMouseDown(MouseDownEvent e) => Shown;

            protected override bool OnDragStart(DragStartEvent e)
            {
                dragPixels = 0;
                return Shown;
            }

            // The drag's screen pixels not yet a step: a slow drag moves under a pixel (and the scaled UI's units under one) a frame,
            // each frame's dropped they never added up, so it only moved when dragged fast, and by several at a time.
            private float dragPixels;

            protected override void OnDrag(DragEvent e)
            {
                dragPixels -= e.ScreenSpaceMousePosition.Y - e.ScreenSpaceLastMousePosition.Y;

                float steps = MathF.Truncate(dragPixels);

                if (steps == 0)
                    return;

                dragPixels -= steps;
                Dragged?.Invoke(steps);
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) =>
                Shown && Vector2.Distance(ToLocalSpace(screenSpacePos), DrawSize / 2) < 60 * back.Scale.X;

            protected override void Update()
            {
                base.Update();

                // Its ring comes round to the volume (the rest of the way times 0.99 each millisecond, as stable's), once it's in.
                if (Shown && background.Alpha > 0.98f)
                {
                    double aim = Volume.Value;
                    double difference = progress - aim;
                    progress = Math.Abs(difference) < 0.0001 ? aim : Math.Clamp(aim + difference * Math.Pow(0.99, Math.Min(Time.Elapsed, 1000)), 0, 1);
                    percent.Text = $@"{Math.Round(progress * 100)}%";
                }
                else if (!Shown && front.Alpha == 0)
                    percent.Text = string.Empty;

                ring.Progress = progress;
                ring.Alpha = (float)Math.Pow(background.Alpha, 8);
            }
        }

        /// <summary>
        /// Stable's circular progress bar (sh_CircularProgressBar): a ring from the top round clockwise, white where it's filled over a dark ring,
        /// a blue glow either side of it (full where it's filled, a fifth elsewhere), all added onto what's behind.
        /// </summary>
        private partial class GlowRing : CompositeDrawable
        {
            private static readonly Color4 background_colour = new Color4(54, 72, 78, 255);
            private static readonly Color4 glow_colour = new Color4(17, 136, 170, 255);

            // The glow's falloff, in steps (a linear fade either side of the ring).
            private const int glow_steps = 5;

            private readonly CircularProgress foreground;
            private readonly CircularProgress[] activeGlow;

            public double Progress
            {
                set
                {
                    foreground.Progress = value;
                    foreach (var glow in activeGlow)
                        glow.Progress = value;
                }
            }

            public GlowRing(float radius, float lineWidth, float glowWidth)
            {
                Size = new Vector2((radius + glowWidth) * 2);
                Blending = BlendingParameters.Additive;

                var children = new System.Collections.Generic.List<Drawable>();
                var active = new System.Collections.Generic.List<CircularProgress>();

                // Each step a ring a little wider than the last, so the glow fades out over its width.
                for (int i = 1; i <= glow_steps; i++)
                {
                    float outer = radius + glowWidth * i / glow_steps;
                    float inner = radius - lineWidth - glowWidth * i / glow_steps;
                    float alpha = 1f / glow_steps;

                    children.Add(ring(outer, inner, glow_colour, alpha * 0.2f, 1));

                    var glow = ring(outer, inner, glow_colour, alpha * 0.8f, 0);
                    active.Add(glow);
                    children.Add(glow);
                }

                children.Add(ring(radius, radius - lineWidth, background_colour, 1, 1));
                children.Add(foreground = ring(radius, radius - lineWidth, Color4.White, 1, 0));

                activeGlow = active.ToArray();
                InternalChildren = children;
            }

            private static CircularProgress ring(float outer, float inner, Color4 colour, float alpha, double progress) => new CircularProgress
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(outer * 2),
                InnerRadius = Math.Clamp((outer - Math.Max(0, inner)) / outer, 0, 1),
                Colour = colour,
                Alpha = alpha,
                Progress = progress,
                Blending = BlendingParameters.Additive,
            };
        }
    }
}
