// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Overlays.Volume;
using osu.Game.Skinning.Settings;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    /// <summary>
    /// Reprise: osu!stable's settings panel in the whole game (its overlays round it): a dropdown's list takes a click.
    /// </summary>
    public partial class TestSceneStableSettingsInGame : OsuGameTestScene
    {
        [Test]
        public void TestDropdownTakesAClick()
        {
            Dropdown<StableVolumeStyle>? dropdown = null;
            StableVolumeStyle? picked = null;

            AddStep("legacy skin, stable settings", () =>
            {
                var skins = (osu.Game.Skinning.SkinManager)Game.Dependencies.Get(typeof(osu.Game.Skinning.SkinManager));
                skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo;
                Game.LocalConfig.SetValue(OsuSetting.StableSettings, true);
            });
            AddStep("open settings", () => Game.Settings.Show());
            AddUntilStep("the dropdown loaded", () => (dropdown = Game.Settings.ChildrenOfType<LegacySettingsPanel>().SingleOrDefault()?
                                                                       .ChildrenOfType<Dropdown<StableVolumeStyle>>().FirstOrDefault(d => d.IsLoaded)) != null);
            AddStep("scroll to it", () => Game.Settings.ChildrenOfType<LegacySettingsPanel>().Single().ScrollTo(dropdown!));
            AddWaitStep("let it scroll", 10);
            AddStep("open it", () =>
            {
                InputManager.MoveMouseTo(dropdown!.ChildrenOfType<DropdownHeader>().Single());
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("its list open", () => dropdown!.ChildrenOfType<Menu>().First().State == MenuState.Open);
            AddWaitStep("let it open", 5);
            AddStep("click the other item", () =>
            {
                var item = dropdown!.ChildrenOfType<Menu.DrawableMenuItem>()
                                    .First(i => i.Item is DropdownMenuItem<StableVolumeStyle> d && d.Value != dropdown!.Current.Value);
                picked = ((DropdownMenuItem<StableVolumeStyle>)item.Item).Value;
                InputManager.MoveMouseTo(item);
            });
            AddStep("click it", () => InputManager.Click(MouseButton.Left));
            AddAssert("it's picked", () => dropdown!.Current.Value, () => Is.EqualTo(picked));
        }

        [Test]
        public void TestDraggedSliderShowsOneTooltip()
        {
            osu.Framework.Graphics.Drawable? slider = null;

            AddStep("legacy skin, stable settings", () =>
            {
                var skins = (osu.Game.Skinning.SkinManager)Game.Dependencies.Get(typeof(osu.Game.Skinning.SkinManager));
                skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo;
                Game.LocalConfig.SetValue(OsuSetting.StableSettings, true);
            });
            AddStep("open settings", () => Game.Settings.Show());
            AddUntilStep("a slider loaded", () => (slider = Game.Settings.ChildrenOfType<LegacySettingsPanel>().SingleOrDefault()?
                                                               .ChildrenOfType<osu.Framework.Graphics.Drawable>()
                                                               .FirstOrDefault(d => d.IsLoaded && d.GetType().Name.StartsWith("StableSliderBar", System.StringComparison.Ordinal))) != null);
            AddStep("scroll to it", () => Game.Settings.ChildrenOfType<LegacySettingsPanel>().Single().ScrollTo(slider!));
            AddWaitStep("let it scroll", 10);
            AddStep("press on it", () =>
            {
                InputManager.MoveMouseTo(slider!);
                InputManager.PressButton(MouseButton.Left);
            });
            AddStep("drag it", () => InputManager.MoveMouseTo(slider!.ScreenSpaceDrawQuad.Centre + new osuTK.Vector2(slider.ScreenSpaceDrawQuad.Width / 4, 0)));
            AddWaitStep("let its tooltip show", 5);
            AddAssert("one tooltip", () => Game.ChildrenOfType<osu.Game.Overlays.Settings.Rendering.Stable.StableTooltip>()
                                               .Count(t => t.State.Value == osu.Framework.Graphics.Containers.Visibility.Visible), () => Is.EqualTo(1));
            AddStep("let go", () => InputManager.ReleaseButton(MouseButton.Left));
        }
    }
}
