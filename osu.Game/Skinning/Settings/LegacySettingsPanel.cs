// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.Settings.Rendering;
using osu.Game.Overlays.Settings.Rendering.Stable;
using osuTK;
using M = osu.Game.Overlays.Settings.Rendering.Stable.StableOptionsMetrics;

namespace osu.Game.Skinning.Settings
{
    /// <summary>
    /// Reprise: osu!stable's options panel (b20151228's) for the game's settings, built from Torii's stable options elements (MIT:
    /// Shikkesora's, in Overlays/Settings/Rendering/Stable) at stable's sizes: the 40-unit tab bar (stable's units are its 480-high
    /// layout's, 1.6 in the 768-high one), the 274-unit panel sliding open beside it (a tenth of the way each frame, as stable's),
    /// "Options", its line and the search, each section's title, its subsections and stable's controls, and the back button.
    /// </summary>
    public partial class LegacySettingsPanel : CompositeDrawable
    {
        private const float layout_height = 768;

        // Stable's panel, after its tab bar.
        private const float content_width = 274 * M.U;

        [Cached]
        private readonly LegacySettingsStyle style = new LegacySettingsStyle();

        [Cached]
        private readonly SettingsFlyoutLayer flyoutLayer = new SettingsFlyoutLayer();

        private readonly IReadOnlyList<SettingsSection> sections;
        private readonly Action close;

        private Container layout = null!;
        private Container tooltips = null!;
        private Container contentClip = null!;
        private Box background = null!;
        private Container tabs = null!;
        private OsuScrollContainer scroll = null!;
        private Container scrollContent = null!;
        private SearchContainer<SettingsSection> sectionsFlow = null!;
        private FillFlowContainer tabButtons = null!;
        private SettingsSearchTextBox search = null!;
        private StableBackButton backButton = null!;

        /// <summary>How far open, in stable's units (0 to 275, easing a tenth of the way there each frame).</summary>
        private float openWidth;

        public bool IsOpen { get; private set; }

        public readonly Bindable<SettingsSection?> CurrentSection = new Bindable<SettingsSection?>();

        public LegacySettingsPanel(IEnumerable<SettingsSection> sections, Action close)
        {
            this.sections = sections.ToArray();
            this.close = close;
            RelativeSizeAxes = Axes.Y;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = layout = new OsuContextMenuContainer
            {
                Height = layout_height,
                Width = M.SIDEBAR_WIDTH + content_width,
                // Not a tooltip container of its own: the game's shows its tooltips (StableTooltip, at stable's size). One of its own as
                // well showed a dragged slider's value twice (every tooltip container shows a dragged drawable's).
                Child = tooltips = new Container
                {
                    RelativeSizeAxes = Axes.Y,
                    Width = M.SIDEBAR_WIDTH + content_width,
                    // Reprise: popovers (renaming a skin) open over the screen; without a container for them, opening one crashed the game.
                    Child = new PopoverContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            // The panel: its dark backing (behind the tab bar too) and the scrolling options, both shown as far as it's open.
                            contentClip = new Container
                            {
                                RelativeSizeAxes = Axes.Y,
                                Masking = true,
                                Children = new Drawable[]
                                {
                                    background = new Box
                                    {
                                        RelativeSizeAxes = Axes.Y,
                                        Width = M.SIDEBAR_WIDTH + content_width,
                                        Colour = M.PANEL_BACKGROUND,
                                    },
                                    scroll = new OsuScrollContainer
                                    {
                                        X = M.SIDEBAR_WIDTH,
                                        RelativeSizeAxes = Axes.Y,
                                        Width = content_width,
                                        Child = scrollContent = new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Children = new Drawable[]
                                            {
                                                new FillFlowContainer
                                                {
                                                    RelativeSizeAxes = Axes.X,
                                                    AutoSizeAxes = Axes.Y,
                                                    Direction = FillDirection.Vertical,
                                                    Children = new Drawable[]
                                                    {
                                                        new StablePanelHeader("Options", "Change the way osu! behaves"),
                                                        new StableSearchBar(search = new SettingsSearchTextBox { RelativeSizeAxes = Axes.X }),
                                                        sectionsFlow = new SearchContainer<SettingsSection>
                                                        {
                                                            RelativeSizeAxes = Axes.X,
                                                            AutoSizeAxes = Axes.Y,
                                                            Direction = FillDirection.Vertical,
                                                            Children = sections,
                                                        },
                                                        // Room after the last, clear of the back button.
                                                        new Container { RelativeSizeAxes = Axes.X, Height = 100 * M.U },
                                                    }
                                                },
                                                // An open dropdown's list, in front of the options below it.
                                                flyoutLayer,
                                            }
                                        },
                                    },
                                }
                            },
                            // The tab bar: opaque, the section tabs in the middle of the screen's height.
                            tabs = new Container
                            {
                                RelativeSizeAxes = Axes.Y,
                                Width = M.SIDEBAR_WIDTH,
                                Children = new Drawable[]
                                {
                                    new Box { RelativeSizeAxes = Axes.Both, Colour = M.SIDEBAR_BACKGROUND },
                                    tabButtons = new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                    },
                                }
                            },
                            backButton = new StableBackButton { Action = () => close() },
                        }
                    }
                }
            };

            // Stable has no per-ruleset categories: their sections stay in the list but get no tab (as Torii's).
            foreach (var section in sections.Where(s => s is not osu.Game.Overlays.Settings.Sections.RulesetSection))
            {
                tabButtons.Add(new StableSidebarButton(section)
                {
                    RelativeSizeAxes = Axes.X,
                    Action = () => scroll.ScrollTo(section),
                });
            }

            search.Current.BindValueChanged(term => sectionsFlow.SearchTerm = term.NewValue);

            CurrentSection.BindValueChanged(section =>
            {
                foreach (var button in tabButtons.OfType<ISettingsSidebarButton>())
                    button.Selected = button.Section == section.NewValue;

                foreach (var s in sections)
                {
                    foreach (var frame in s.ChildrenOfType<ISettingsSectionFrame>())
                        frame.UpdateState(s == section.NewValue, false);
                }
            });

            Alpha = 0;
        }

        public void Open()
        {
            IsOpen = true;
            this.FadeIn();
            search.Current.Value = string.Empty;

            // Stable's: the list comes in from a little lower.
            scroll.ScrollToStart(false);
            scrollContent.MoveToY(100).MoveToY(0, 500, Easing.OutQuint);
        }

        public void Close()
        {
            IsOpen = false;
            GetContainingFocusManager()?.ChangeFocus(null);
        }

        public void TakeSearchFocus() => GetContainingFocusManager()?.ChangeFocus(search);

        /// <summary>
        /// Scrolls to a control (the game's "show me this setting").
        /// </summary>
        public void ScrollToControl<T>() where T : Drawable
        {
            var target = sectionsFlow.ChildrenOfType<T>().FirstOrDefault();

            if (target != null)
                scroll.ScrollTo(target);
        }

        /// <summary>
        /// Scrolls to a setting.
        /// </summary>
        public void ScrollTo(Drawable target) => scroll.ScrollTo(target);

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Height = layout_height;
            // The screen's width (in the panel's units): a tooltip kept inside only the panel was pushed off the screen's left edge.
            Drawable root = this;
            while (root.Parent != null)
                root = root.Parent;
            tooltips.Width = System.Math.Max(M.SIDEBAR_WIDTH + content_width, layout.ToLocalSpace(root.ScreenSpaceDrawQuad.TopRight).X);
            Width = (M.SIDEBAR_WIDTH + openWidth * M.U) * unit;

            // Stable's: open and closed by a tenth of the way each 60th of a second; the options fading with it, and the tab bar, the back button and
            // the dark backing behind them four times as fast (all of it, so nothing's left standing once it's shut: the backing stayed dark).
            const float full = 275;
            float target = IsOpen ? full : 0;
            double frames = Time.Elapsed / (1000 / 60.0);

            openWidth -= (openWidth - target) * (float)Math.Min(1, 0.1 * frames);
            if (Math.Abs(openWidth - target) < 0.5f)
                openWidth = target;

            float open = openWidth / full;
            float shown = Math.Min(1, open * 4);
            contentClip.Width = M.SIDEBAR_WIDTH + openWidth * M.U;
            tabs.Alpha = shown;
            backButton.Alpha = shown;
            background.Alpha = shown;
            scroll.Alpha = open;

            if (!IsOpen && openWidth == 0)
                Alpha = 0;

            // The section in view: the last whose top is in the top third.
            SettingsSection? current = null;

            foreach (var section in sections)
            {
                if (!section.IsPresent)
                    continue;

                float top = scrollContent.ToLocalSpace(section.ScreenSpaceDrawQuad.TopLeft).Y;

                if (current == null || top <= scroll.Current + scroll.DrawHeight / 3)
                    current = section;
            }

            CurrentSection.Value = current;
        }
    }
}
