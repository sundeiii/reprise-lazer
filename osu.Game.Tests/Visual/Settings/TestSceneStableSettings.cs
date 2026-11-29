// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.Settings.Sections;
using osu.Game.Skinning;
using osu.Game.Skinning.Settings;
using osu.Game.Overlays.Settings.Rendering.Stable;

namespace osu.Game.Tests.Visual.Settings
{
    /// <summary>
    /// Reprise: osu!stable's options panel for the settings (OsuSetting.StableSettings, with a legacy skin).
    /// </summary>
    public partial class TestSceneStableSettings : OsuManualInputManagerTestScene
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private SettingsOverlay settings = null!;

        private LegacySettingsPanel panel => settings.ChildrenOfType<LegacySettingsPanel>().Single();

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("use stable settings", () => config.SetValue(OsuSetting.StableSettings, true));
            AddStep("create settings", () =>
            {
                settings?.Expire();
                Add(settings = new SettingsOverlay { State = { Value = Visibility.Visible } });
            });
            AddUntilStep("stable panel open", () => settings.ChildrenOfType<LegacySettingsPanel>().SingleOrDefault() is { IsLoaded: true, IsOpen: true });
        }

        [Test]
        public void TestStablePanel()
        {
            AddUntilStep("every section in it", () => panel.ChildrenOfType<SettingsSection>().Count() >= 9);
            AddAssert("sections titled as stable's", () => panel.ChildrenOfType<StableSectionFrame>().Count() == panel.ChildrenOfType<SettingsSection>().Count());
            AddAssert("stable's checkboxes", () => panel.ChildrenOfType<StableCheckbox>().Count() > 20);
            AddAssert("stable's sliders", () => panel.ChildrenOfType<StableSettingsItem>().Any(r => r.GetType().Name.StartsWith("StableSlider", System.StringComparison.Ordinal)));
            AddAssert("stable's dropdowns", () => panel.ChildrenOfType<StableSettingsItem>().Any(r => r.GetType().Name.StartsWith("StableDropdown", System.StringComparison.Ordinal)));
            AddUntilStep("the first section current", () => panel.CurrentSection.Value is GeneralSection);
            AddUntilStep("opened all the way", () => panel.DrawWidth > 300);

            AddStep("close", () => settings.Hide());
            AddUntilStep("closed", () => panel.Alpha == 0);
        }

        [Test]
        public void TestClosingFadesItsBackingToo()
        {
            // Its dark backing (behind the tab bar too) fades as it shuts, with the tab bar: it stayed fully dark, a strip left standing until
            // the panel was shut, then gone at once.
            Box backing = null!;

            AddUntilStep("opened all the way", () => panel.DrawWidth > 300);
            AddStep("find its backing", () => backing = panel.ChildrenOfType<Box>().First(b => b.Colour == StableOptionsMetrics.PANEL_BACKGROUND));
            AddStep("close", () => settings.Hide());
            AddUntilStep("backing fading while it's still shutting", () => backing.Alpha < 0.9f && panel.Alpha > 0);
            AddUntilStep("closed", () => panel.Alpha == 0);
        }

        [Test]
        public void TestMadeBeforeItsOpened()
        {
            // Made in the background as soon as it's wanted: made on opening, it held the game up for a few seconds.
            AddStep("new settings, not shown", () =>
            {
                settings.Expire();
                Add(settings = new SettingsOverlay());
            });
            AddUntilStep("stable's panel ready", () => settings.ChildrenOfType<LegacySettingsPanel>().SingleOrDefault() is { LoadState: >= LoadState.Ready, IsOpen: false });
            AddStep("open", () => settings.Show());
            AddAssert("open at once", () => panel.IsOpen);
        }

        [Test]
        public void TestButtonRunsItsAction()
        {
            bool clicked = false;
            SettingsButtonV2 button = null!;

            AddUntilStep("a button loaded", () => (button = panel.ChildrenOfType<SettingsButtonV2>().FirstOrDefault(b => b.IsLoaded && b.Enabled.Value
                                                                     && b.ChildrenOfType<StableButton.ButtonBody>().Any())!) != null);
            AddStep("watch its action", () => button.Action = () => clicked = true);
            AddStep("scroll to it", () => panel.ScrollTo(button));
            AddWaitStep("let it scroll", 5);
            AddStep("click stable's button", () =>
            {
                InputManager.MoveMouseTo(button.ChildrenOfType<StableButton.ButtonBody>().Single());
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddAssert("its action ran", () => clicked);
        }

        [Test]
        public void TestRenameOpensItsPopover()
        {
            SkinSection.RenameSkinButton button = null!;

            AddUntilStep("rename button loaded", () => (button = panel.ChildrenOfType<SkinSection.RenameSkinButton>().FirstOrDefault(b => b.IsLoaded)!) != null);
            AddStep("let it be clicked", () => button.Enabled.Value = true);
            AddStep("scroll to it", () => panel.ScrollTo(button));
            AddWaitStep("let it scroll", 5);
            AddStep("click stable's button", () =>
            {
                InputManager.MoveMouseTo(button.ChildrenOfType<StableButton.ButtonBody>().Single());
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddUntilStep("its popover open", () => panel.ChildrenOfType<osu.Framework.Graphics.UserInterface.Popover>().Any(p => p.State.Value == Visibility.Visible));
        }

        [Test]
        public void TestDropdownPicksAnItem()
        {
            osu.Framework.Graphics.UserInterface.Dropdown<osu.Game.Overlays.Volume.StableVolumeStyle>? dropdown = null;
            osu.Game.Overlays.Volume.StableVolumeStyle? picked = null;

            AddUntilStep("the volume style dropdown loaded", () => (dropdown = panel.ChildrenOfType<osu.Framework.Graphics.UserInterface.Dropdown<osu.Game.Overlays.Volume.StableVolumeStyle>>()
                                                                             .FirstOrDefault(d => d.IsLoaded && d.Items.Count() > 1)) != null);
            AddStep("scroll to it", () => panel.ScrollTo(dropdown!));
            AddWaitStep("let it scroll", 5);
            AddStep("open it", () =>
            {
                InputManager.MoveMouseTo(dropdown!.ChildrenOfType<osu.Framework.Graphics.UserInterface.DropdownHeader>().Single());
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddUntilStep("its list open", () => dropdown!.ChildrenOfType<osu.Framework.Graphics.UserInterface.Menu>().First().State == osu.Framework.Graphics.UserInterface.MenuState.Open);
            AddWaitStep("let it open", 3);
            AddStep("click another item", () =>
            {
                var item = dropdown!.ChildrenOfType<osu.Framework.Graphics.UserInterface.Menu.DrawableMenuItem>()
                                    .First(i => i.Item is osu.Framework.Graphics.UserInterface.DropdownMenuItem<osu.Game.Overlays.Volume.StableVolumeStyle> d && d.Value != dropdown!.Current.Value);
                picked = ((osu.Framework.Graphics.UserInterface.DropdownMenuItem<osu.Game.Overlays.Volume.StableVolumeStyle>)item.Item).Value;
                InputManager.MoveMouseTo(item);
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddAssert("it's picked", () => dropdown!.Current.Value, () => Is.EqualTo(picked));
        }

        [Test]
        public void TestSkinDropdownPicksASkin()
        {
            osu.Framework.Graphics.UserInterface.Dropdown<osu.Game.Database.Live<SkinInfo>>? dropdown = null;
            osu.Game.Database.Live<SkinInfo>? picked = null;

            AddUntilStep("the skin dropdown loaded", () => (dropdown = panel.ChildrenOfType<osu.Framework.Graphics.UserInterface.Dropdown<osu.Game.Database.Live<SkinInfo>>>()
                                                                             .FirstOrDefault(d => d.IsLoaded && d.Items.Count() > 1)) != null);
            AddStep("scroll to it", () => panel.ScrollTo(dropdown!));
            AddWaitStep("let it scroll", 5);
            AddStep("open it", () =>
            {
                InputManager.MoveMouseTo(dropdown!.ChildrenOfType<osu.Framework.Graphics.UserInterface.DropdownHeader>().Single());
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddUntilStep("its list open", () => dropdown!.ChildrenOfType<osu.Framework.Graphics.UserInterface.Menu>().First().State == osu.Framework.Graphics.UserInterface.MenuState.Open);
            AddWaitStep("let it open", 3);
            AddStep("click another item", () =>
            {
                var item = dropdown!.ChildrenOfType<osu.Framework.Graphics.UserInterface.Menu.DrawableMenuItem>()
                                    .First(i => i.Item is osu.Framework.Graphics.UserInterface.DropdownMenuItem<osu.Game.Database.Live<SkinInfo>> d && !d.Value.ID.Equals(dropdown!.Current.Value.ID));
                picked = ((osu.Framework.Graphics.UserInterface.DropdownMenuItem<osu.Game.Database.Live<SkinInfo>>)item.Item).Value;
                InputManager.MoveMouseTo(item);
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddAssert("it's picked", () => dropdown!.Current.Value.ID, () => Is.EqualTo(picked!.ID));
        }

        [Test]
        public void TestCheckboxChangesSetting()
        {
            AddStep("turn off stable fonts", () => config.SetValue(OsuSetting.StableFonts, false));
            AddUntilStep("its checkbox loaded", () => fontsCheckbox() != null);
            AddStep("scroll to it", () => panel.ScrollTo(fontsCheckbox()!));
            AddWaitStep("let it scroll", 5);
            AddStep("click it", () =>
            {
                InputManager.MoveMouseTo(fontsCheckbox()!);
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddUntilStep("setting on", () => config.Get<bool>(OsuSetting.StableFonts));
            AddStep("turn off again", () => config.SetValue(OsuSetting.StableFonts, false));
        }

        [Test]
        public void TestGameLookWithoutStableSetting()
        {
            AddStep("stop using stable settings", () => config.SetValue(OsuSetting.StableSettings, false));
            AddStep("reopen", () =>
            {
                settings.Hide();
                settings.Show();
            });
            AddUntilStep("stable panel closed", () => !panel.IsOpen);
            AddUntilStep("game's sections loaded", () => settings.SectionsContainer.Any());
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("reset", () =>
            {
                config.SetValue(OsuSetting.StableSettings, false);
                config.SetValue(OsuSetting.StableFonts, false);
                skins.CurrentSkinInfo.SetDefault();
            });
        }

        // The "osu!stable fonts" checkbox (its hint names Aller).
        private StableCheckbox? fontsCheckbox() => panel.ChildrenOfType<StableCheckbox>().FirstOrDefault(c => c.FilterTerms.Any(t => t.ToString().Contains("Aller")));
    }
}
