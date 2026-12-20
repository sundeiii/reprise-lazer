// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays.Settings.Rendering.Stable;
using osuTK;
using osuTK.Graphics;
using M = osu.Game.Overlays.Settings.Rendering.Stable.StableOptionsMetrics;

namespace osu.Game.Screens.Play
{
    /// <summary>
    /// Reprise: osu!stable's visual settings (its VisualSettings): the bar along the bottom with the background dim and the beatmap's
    /// storyboard, skin and hitsound toggles. Shown extended as a map first loads (the map waits while the mouse is on it), peeking 45 up
    /// while paused (extended when hovered), off the screen in gameplay (in a replay, shown when the mouse is at the bottom). In a layout
    /// 768 high (stable's 480 units times 1.6).
    /// </summary>
    public partial class LegacyVisualSettings : CompositeDrawable
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        private const float initial_display = 45 * u;
        private const float extended_display = 150 * u;

        /// <summary>Stable's (0, 78, 155) line along its top.</summary>
        private static readonly Color4 line_colour = new Color4(0, 78, 155, 255);

        private readonly bool hasStoryboard;

        private readonly Container layout;
        private Container bar = null!;

        /// <summary>Whether it's extended (the mouse on it, or as the map first loads).</summary>
        public bool Activated { get; private set; }

        /// <summary>Whether it hides off the screen (gameplay, replays) rather than peeking (paused, loading).</summary>
        public bool HideOffscreen { get; set; } = true;

        /// <summary>Whether the mouse at the bottom shows it while it's off the screen (a replay's, as stable's).</summary>
        public bool ShowOffscreenOnHover { get; set; }

        /// <summary>
        /// How much of the pause screen shows (stable fades it out as this extends over it: gone above its highest bounce back).
        /// </summary>
        public float PauseScreenAlpha => 1 - Math.Max(0, (offscreenY - bar.Y - initial_display - 30 * u) / (extended_display - initial_display - 30 * u));

        private readonly BindableInt dim = new BindableInt { MinValue = 0, MaxValue = 100 };
        private readonly Bindable<bool> disableStoryboard = new Bindable<bool>();
        private readonly Bindable<bool> disableVideo = new Bindable<bool>();
        private readonly Bindable<bool> ignoreSkin = new Bindable<bool>();
        private readonly Bindable<bool> ignoreHitsounds = new Bindable<bool>();

        private Bindable<double> dimLevel = null!;
        private Bindable<bool> showStoryboard = null!;
        private Bindable<bool> beatmapSkins = null!;
        private Bindable<bool> beatmapHitsounds = null!;

        private InputManager inputManager = null!;

        [Resolved]
        private osu.Game.Overlays.SkinEditor.SkinEditorOverlay? skinEditor { get; set; }
        private Vector2? mouseInitial;
        private bool mouseHasMoved;
        private double lastShow;

        /// <param name="hasStoryboard">Whether the map has a storyboard (stable greys its toggle out when it hasn't).</param>
        public LegacyVisualSettings(bool hasStoryboard)
        {
            this.hasStoryboard = hasStoryboard;

            RelativeSizeAxes = Axes.Both;
            InternalChild = layout = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Height = layout_height,
            };
        }

        private float offscreenY => layout_height;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            dimLevel = config.GetBindable<double>(OsuSetting.DimLevel);
            showStoryboard = config.GetBindable<bool>(OsuSetting.ShowStoryboard);
            beatmapSkins = config.GetBindable<bool>(OsuSetting.BeatmapSkins);
            beatmapHitsounds = config.GetBindable<bool>(OsuSetting.BeatmapHitsounds);

            const float padding = 20;
            const float col_width = 240;

            layout.Add(bar = new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 3 * u + extended_display,
                Y = offscreenY,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 3 * u,
                        Colour = line_colour,
                    },
                    // Black at 180, 150 high: it takes the mouse (stable's pause screen doesn't while this is out).
                    new BlockingBox
                    {
                        RelativeSizeAxes = Axes.X,
                        Y = 3 * u,
                        Height = extended_display,
                        Colour = new Color4(0, 0, 0, 180),
                    },
                    text("Visual", 24, new Vector2(0, 3), new Color4(173, 216, 230, 255)),
                    text("Settings", 22, new Vector2(50, 18), Color4.White),
                    text("Background dim:", 10, new Vector2(padding, 48), Color4.White),
                    text("Toggles", 10, new Vector2(padding + col_width, 48), Color4.White),
                    new StableSliderBar<int>(v => $"{v}% dimmed")
                    {
                        PlaySliderSound = true,
                        Origin = Anchor.CentreLeft,
                        Position = new Vector2(padding, 68) * u,
                        Size = new Vector2((col_width - padding * 2) * u, M.SLIDER_NUB_SIZE),
                        Current = dim,
                    },
                    checkbox("Disable storyboard", new Vector2(padding + col_width, 68), disableStoryboard, hasStoryboard),
                    // lazer's storyboard setting covers a map's video too: nothing of its own to turn off.
                    checkbox("Disable video", new Vector2(padding * 2 + col_width * 2, 68), disableVideo, false),
                    checkbox("Ignore beatmap skin", new Vector2(padding + col_width, 88), ignoreSkin, true),
                    checkbox("Ignore beatmap hitsounds", new Vector2(padding + col_width, 108), ignoreHitsounds, true),
                },
            });

            // Two-way with the game's settings (stable's are its config's too, until a map's own override them).
            dimLevel.BindValueChanged(v => dim.Value = (int)Math.Round(v.NewValue * 100), true);
            dim.BindValueChanged(v => dimLevel.Value = v.NewValue / 100.0);
            invert(showStoryboard, disableStoryboard);
            invert(beatmapSkins, ignoreSkin);
            invert(beatmapHitsounds, ignoreHitsounds);

            // Greyed out ones can't be changed (once they show the setting).
            if (!hasStoryboard)
                disableStoryboard.Disabled = true;
            disableVideo.Disabled = true;
        }

        private static void invert(Bindable<bool> setting, Bindable<bool> toggle)
        {
            setting.BindValueChanged(v => toggle.Value = !v.NewValue, true);
            toggle.BindValueChanged(v => setting.Value = !v.NewValue);
        }

        // pText: bold, with a shadow; positions in stable's units from the line's top.
        private static OsuSpriteText text(LocalisableString content, float size, Vector2 position, Color4 colour) => new OsuSpriteText
        {
            Text = content,
            Font = M.Font(M.Text(size), osu.Game.Graphics.FontWeight.Bold),
            Position = position * u,
            Colour = colour,
            Shadow = true,
        };

        // pCheckbox at 0.8: its circle's centre 8 across and down from its position; grey when it can't be changed.
        private static Drawable checkbox(LocalisableString label, Vector2 position, Bindable<bool> current, bool enabled)
        {
            var control = new StableCheckboxControl(label)
            {
                Origin = Anchor.CentreLeft,
                Position = new Vector2(position.X, position.Y + 8) * u,
                Current = current,
            };

            if (!enabled)
                control.Colour = Color4.Gray;

            return control;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            inputManager = GetContainingInputManager()!;
        }

        /// <summary>Out, extended (stable's Show); <paramref name="extended"/> keeps it out at least half a second (as a map loads).</summary>
        public void Show(bool extended = false, bool instant = false)
        {
            lastShow = Time.Current + (extended ? 500 : 0);

            if (Activated)
                return;

            Activated = true;
            float target = offscreenY - extended_display;

            if (instant)
            {
                bar.ClearTransforms();
                bar.Y = target;
            }
            else
                bar.MoveToY(target, 400, Easing.Out);
        }

        /// <summary>
        /// Back in (stable's Hide): to peeking, or off the screen with <paramref name="hideOffscreen"/>, which is kept for later.
        /// Not while it's to stay out (<see cref="Show"/> extended), unless <paramref name="force"/>.
        /// </summary>
        public void Hide(bool? hideOffscreen = null, bool force = false)
        {
            if (!force && (Time.Current < lastShow || (hideOffscreen == HideOffscreen && !Activated)))
                return;

            if (hideOffscreen.HasValue)
                HideOffscreen = hideOffscreen.Value;

            float target = offscreenY - (HideOffscreen ? 0 : initial_display);
            bool upwards = bar.Y >= target;

            bar.ClearTransforms();
            bar.MoveToY(target, upwards ? 400 : 600, upwards ? Easing.In : Easing.OutBounce);

            Activated = false;
        }

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Width = DrawWidth / unit;

            // Not while the skin editor's open (over a replay or a play): it isn't part of the skin, and came out over the editor.
            bool editing = skinEditor?.State.Value == Visibility.Visible;
            Alpha = editing ? 0 : 1;

            if (editing)
            {
                if (Activated)
                    Hide(force: true);
                return;
            }

            var mouse = layout.ToLocalSpace(inputManager.CurrentState.Mouse.Position);

            // Stable's: only once the mouse has moved 30 from where it was (so a mouse left at the bottom doesn't hold the map).
            mouseInitial ??= mouse;
            if (!mouseHasMoved && Vector2.Distance(mouseInitial.Value, mouse) > 30 * u)
                mouseHasMoved = true;

            float top = offscreenY - (Activated ? extended_display : initial_display);
            bool mouseInRange = mouseHasMoved && mouse.Y > top && mouse.Y < offscreenY + 20 * u && mouse.X >= 0 && mouse.X < layout.Width;

            if ((!HideOffscreen || ShowOffscreenOnHover) && mouseInRange)
                Show();
            else if (!mouseInRange && Activated)
                Hide();
        }

        /// <summary>The bar's background: the mouse on it goes no further (not to the pause screen, nor gameplay).</summary>
        private partial class BlockingBox : Box
        {
            public override bool HandlePositionalInput => true;

            protected override bool OnMouseDown(MouseDownEvent e) => true;

            protected override bool OnClick(ClickEvent e) => true;

            protected override bool OnHover(HoverEvent e) => true;

            protected override bool OnScroll(ScrollEvent e) => true;
        }
    }
}
