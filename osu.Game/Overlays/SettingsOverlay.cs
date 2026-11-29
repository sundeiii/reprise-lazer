// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.Settings.Sections;
using osu.Game.Overlays.Settings.Sections.Input;
using osu.Game.Rulesets;
using osuTK.Graphics;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.Skinning;
using osu.Game.Skinning.Settings;

namespace osu.Game.Overlays
{
    public partial class SettingsOverlay : SettingsPanel, INamedOverlayComponent
    {
        public IconUsage Icon => OsuIcon.Settings;
        public LocalisableString Title => SettingsStrings.HeaderTitle;
        public LocalisableString Description => SettingsStrings.HeaderDescription;

        private readonly List<SettingsSubPanel> subPanels = new List<SettingsSubPanel>();

        private SettingsSubPanel? lastOpenedSubPanel;

        protected override Drawable CreateHeader() => new SettingsHeader(Title, Description);

        protected override Drawable CreateFooter() => new OsuContextMenuContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Child = new SettingsFooter()
        };

        public SettingsOverlay()
            : base(false)
        {
        }

        public override bool AcceptsFocus => lastOpenedSubPanel == null || lastOpenedSubPanel.State.Value == Visibility.Hidden;

        public void ShowAtControl<T>() where T : Drawable
        {
            if (wantsStable)
            {
                Show();
                stablePanel?.ScrollToControl<T>();
                return;
            }

            // if search isn't cleared then the target control won't be visible if it doesn't match the query
            SearchTextBox.Current.SetDefault();

            Show();

            // wait for load of sections
            if (!SectionsContainer.Any())
            {
                Scheduler.Add(ShowAtControl<T>);
                return;
            }

            SectionsContainer.ScrollTo(SectionsContainer.ChildrenOfType<T>().Single());
        }

        protected override float ExpandedPosition => lastOpenedSubPanel?.State.Value == Visibility.Visible ? -PANEL_WIDTH : base.ExpandedPosition;

        private RulesetStore rulesets = null!;
        private KeyBindingPanel keyBindingPanel = null!;

        // Reprise: osu!stable's options panel instead of this one's (OsuSetting.StableSettings, with a legacy skin), with its own copy of the
        // sections (drawn in stable's look); made the first time it's wanted.
        private Bindable<bool> stableSettings = null!;
        private LegacySettingsPanel? stablePanel;
        private bool stableShown;

        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        private bool wantsStable => stableSettings.Value && skinManager.CurrentSkin.Value is LegacySkin;

        [BackgroundDependencyLoader]
        private void load(RulesetStore rulesets, OsuConfigManager config)
        {
            this.rulesets = rulesets;
            stableSettings = config.GetBindable<bool>(OsuSetting.StableSettings);
            keyBindingPanel = createSubPanel(new KeyBindingPanel());

            foreach (var s in createSections())
                AddSection(s);

            foreach (var s in subPanels)
                ContentContainer.Add(s);

            // Reprise: stable's panel made here, with the overlay (which the game loads in the background), when it's wanted from the start;
            // made on opening, it held the game up for a few seconds. (A hidden overlay doesn't update, so it can't be made later until it's shown.)
            if (wantsStable)
                AddInternal(stablePanel = new LegacySettingsPanel(createSections(), Hide));
        }

        private List<SettingsSection> createSections()
        {
            var sections = new List<SettingsSection>
            {
                // This list should be kept in sync with ScreenBehaviour.
                new GeneralSection(),
                new SkinSection(),
                new InputSection(keyBindingPanel),
                new UserInterfaceSection(),
                new GameplaySection()
            };

            foreach (Ruleset ruleset in rulesets.AvailableRulesets.Select(info => info.CreateInstance()))
            {
                try
                {
                    SettingsSubsection? section = ruleset.CreateSettings();

                    if (section != null)
                        sections.Add(new RulesetSection(ruleset, section));
                }
                catch (Exception e)
                {
                    RulesetStore.LogRulesetFailure(ruleset.RulesetInfo, e);
                }
            }

            sections.AddRange(new SettingsSection[]
            {
                new AudioSection(),
                new GraphicsSection(),
                new OnlineSection(),
                new MaintenanceSection(),
                new DebugSection()
            });

            var today = DateTimeOffset.Now;
            if (today.Month == 4 && today.Day == 1)
                sections.Insert(9, new AfToggleSection());

            return sections;
        }

        protected override void PopIn()
        {
            if (!wantsStable)
            {
                if (stableShown)
                {
                    stableShown = false;
                    stablePanel?.Close();
                }

                base.PopIn();
                return;
            }

            stableShown = true;

            // The game's panel stays away.
            ContentContainer.MoveToX(-WIDTH);
            Sidebar?.MoveToX(-SettingsSidebar.EXPANDED_WIDTH);
            this.FadeIn();

            // Made ahead of time (prepareStablePanel); if it isn't ready yet, it opens once it is.
            if (stablePanel == null)
            {
                prepareStablePanel();
                return;
            }

            openStablePanel();
        }

        private void openStablePanel()
        {
            if (stablePanel == null)
                return;

            stablePanel.Open();
            Schedule(() => stablePanel.TakeSearchFocus());
        }

        private bool preparingStablePanel;

        /// <summary>
        /// Reprise: makes stable's panel in the background (all of the settings, hundreds of controls) when it's wanted after the overlay's
        /// loaded (stable settings or a legacy skin turned on later), opening it once it's ready if it's been asked for meanwhile.
        /// </summary>
        private void prepareStablePanel()
        {
            if (stablePanel != null || preparingStablePanel || !wantsStable)
                return;

            preparingStablePanel = true;

            LoadComponentAsync(new LegacySettingsPanel(createSections(), Hide), panel =>
            {
                preparingStablePanel = false;
                AddInternal(stablePanel = panel);

                if (stableShown && State.Value == Visibility.Visible)
                    openStablePanel();
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            stableSettings.BindValueChanged(_ => prepareStablePanel());
            skinManager.CurrentSkin.BindValueChanged(_ => Schedule(prepareStablePanel), true);
        }

        protected override void PopOut()
        {
            base.PopOut();

            if (stableShown)
            {
                stablePanel?.Close();
                // Stable's closes as it opens (its own easing, hiding itself once closed), not with the game's fade.
                ClearTransforms(targetMember: nameof(Alpha));
                Alpha = 1;
            }
        }

        protected override void OnFocus(FocusEvent e)
        {
            if (stableShown)
            {
                stablePanel?.TakeSearchFocus();
                return;
            }

            base.OnFocus(e);
        }

        private T createSubPanel<T>(T subPanel)
            where T : SettingsSubPanel
        {
            subPanel.Depth = 1;
            subPanel.Anchor = Anchor.TopRight;
            subPanel.State.ValueChanged += e => subPanelStateChanged(subPanel, e);

            subPanels.Add(subPanel);

            return subPanel;
        }

        private void subPanelStateChanged(SettingsSubPanel panel, ValueChangedEvent<Visibility> state)
        {
            // Reprise: with osu!stable's panel, a sub-panel (key configuration) takes its place while it's open, instead of showing
            // through it with the game's panel half out; back on it, stable's comes back.
            if (stableShown)
            {
                if (state.NewValue == Visibility.Visible)
                {
                    lastOpenedSubPanel = panel;
                    stablePanel?.Close();
                }
                else
                {
                    stablePanel?.Open();
                    Schedule(() => stablePanel?.TakeSearchFocus());
                }

                return;
            }

            switch (state.NewValue)
            {
                case Visibility.Visible:
                    Sidebar.Expanded.Value = false;
                    Sidebar.FadeColour(Color4.DarkGray, 300, Easing.OutQuint);

                    SectionsContainer.FadeOut(300, Easing.OutQuint);
                    ContentContainer.MoveToX(-PANEL_WIDTH, 500, Easing.OutQuint);

                    lastOpenedSubPanel = panel;

                    break;

                case Visibility.Hidden:
                    Sidebar.Expanded.Value = true;
                    Sidebar.FadeColour(Color4.White, 300, Easing.OutQuint);

                    SectionsContainer.FadeIn(500, Easing.OutQuint);
                    // With osu!stable's panel, the game's goes back out of sight.
                    ContentContainer.MoveToX(stableShown ? -WIDTH : 0, 500, Easing.OutQuint);
                    break;
            }
        }
    }
}
