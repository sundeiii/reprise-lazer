// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Volume;
using osu.Game.Skinning;

namespace osu.Game.Tests.Visual.UserInterface
{
    /// <summary>
    /// Reprise: osu!stable's volume control (OsuSetting.StableVolumeControl, with a legacy skin).
    /// </summary>
    public partial class TestSceneStableVolumeControl : OsuManualInputManagerTestScene
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        private VolumeOverlay volume = null!;

        // The one in use (shown, or of the style picked).
        private CompositeDrawable control => style == StableVolumeStyle.Stable2015
            ? volume.ChildrenOfType<LegacyVolumeControl>().Single()
            : volume.ChildrenOfType<StableVolumeControl>().Single();

        private bool shown => ((IStableVolumeControl)control).IsShown;

        private StableVolumeStyle style;

        private void useStyle(StableVolumeStyle s) => AddStep($"{s} style", () => config.SetValue(OsuSetting.StableVolumeStyle, style = s));

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("use stable volume control", () => config.SetValue(OsuSetting.StableVolumeControl, true));
            AddStep("volumes at 50%", () =>
            {
                audio.Volume.Value = 0.5;
                audio.VolumeTrack.Value = 0.5;
                audio.VolumeSample.Value = 0.5;
            });
            AddStep("create volume overlay", () =>
            {
                volume?.Expire();
                Add(volume = new VolumeOverlay());
            });
        }

        [TestCase(StableVolumeStyle.Current)]
        [TestCase(StableVolumeStyle.Stable2015)]
        public void TestFirstPressShowsThenChangesMaster(StableVolumeStyle s)
        {
            useStyle(s);
            AddStep("volume up", () => volume.Adjust(GlobalAction.IncreaseVolume));
            AddUntilStep("shown", () => shown);
            AddAssert("master as it was (the first press only shows it)", () => audio.Volume.Value, () => Is.EqualTo(0.5).Within(0.001));

            AddStep("volume up again", () => volume.Adjust(GlobalAction.IncreaseVolume));
            AddAssert("master up 5%", () => audio.Volume.Value, () => Is.EqualTo(0.55).Within(0.001));

            AddStep("next meter", () => volume.Adjust(GlobalAction.NextVolumeMeter));
            AddStep("volume down", () => volume.Adjust(GlobalAction.DecreaseVolume));
            AddAssert("music down 5%", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.45).Within(0.001));
            AddAssert("master as it was", () => audio.Volume.Value, () => Is.EqualTo(0.55).Within(0.001));

            AddUntilStep("gone a moment after", () => !shown);
            AddUntilStep("overlay hidden", () => volume.State.Value == Visibility.Hidden);
        }

        [TestCase(StableVolumeStyle.Current)]
        [TestCase(StableVolumeStyle.Stable2015)]
        public void TestHoverPicksAndScrollChanges(StableVolumeStyle s)
        {
            useStyle(s);
            AddStep("show", () => volume.Adjust(GlobalAction.IncreaseVolume));
            AddUntilStep("shown", () => shown);
            AddStep("hover the effects circle (on the left)", () => InputManager.MoveMouseTo(control.ChildrenOfType<CompositeDrawable>().First(d => d.GetType().Name == "Meter")));
            AddAssert("effects circle hovered", () => control.ChildrenOfType<CompositeDrawable>().First(d => d.GetType().Name == "Meter").IsHovered);
            AddStep("scroll up", () => InputManager.ScrollVerticalBy(1));
            AddAssert("effects up 5%", () => audio.VolumeSample.Value, () => Is.EqualTo(0.55).Within(0.001));
            AddAssert("master as it was", () => audio.Volume.Value, () => Is.EqualTo(0.5).Within(0.001));
        }

        [TestCase(StableVolumeStyle.Current)]
        [TestCase(StableVolumeStyle.Stable2015)]
        public void TestScrollingDownAndSmoothly(StableVolumeStyle s)
        {
            useStyle(s);
            AddStep("mouse off the circles", () => InputManager.MoveMouseTo(Content.ScreenSpaceDrawQuad.TopLeft));

            // Scrolling comes as "volume up" by the scroll's amount, negative going down.
            AddStep("scroll (brings it up)", () => volume.Adjust(GlobalAction.IncreaseVolume, -1));
            AddStep("scroll down a notch", () => volume.Adjust(GlobalAction.IncreaseVolume, -1));
            AddAssert("master down 5%", () => audio.Volume.Value, () => Is.EqualTo(0.45).Within(0.001));
            AddStep("scroll up a notch", () => volume.Adjust(GlobalAction.IncreaseVolume, 1));
            AddAssert("master back up", () => audio.Volume.Value, () => Is.EqualTo(0.5).Within(0.001));

            // A smooth scroll (a touchpad): its small steps add up, a percent at a time.
            AddStep("smooth scroll up a notch in tenths", () =>
            {
                for (int i = 0; i < 10; i++)
                    volume.Adjust(GlobalAction.IncreaseVolume, 0.1f, true);
            });
            AddAssert("master up 5%", () => audio.Volume.Value, () => Is.EqualTo(0.55).Within(0.011));
            AddStep("smooth scroll down a notch in tenths", () =>
            {
                for (int i = 0; i < 10; i++)
                    volume.Adjust(GlobalAction.IncreaseVolume, -0.1f, true);
            });
            AddAssert("master back", () => audio.Volume.Value, () => Is.EqualTo(0.5).Within(0.011));
        }

        [Test]
        public void TestSlowDragStepsByOne()
        {
            Drawable master = null!;
            double before = 0;

            useStyle(StableVolumeStyle.Current);
            AddStep("show", () => volume.Adjust(GlobalAction.IncreaseVolume));
            AddUntilStep("shown", () => shown);
            AddStep("press on the master circle", () =>
            {
                master = control.ChildrenOfType<CompositeDrawable>().Where(d => d.GetType().Name == "Meter").ElementAt(1);
                InputManager.MoveMouseTo(master);
                InputManager.PressButton(osuTK.Input.MouseButton.Left);
            });
            AddStep("start dragging", () => InputManager.MoveMouseTo(master.ScreenSpaceDrawQuad.Centre - new osuTK.Vector2(0, 20)));
            AddStep("note master", () => before = audio.Volume.Value);

            // Half a pixel up at a time: each on its own under a step, two of them one.
            for (int i = 1; i <= 10; i++)
            {
                int moves = i;
                AddStep($"half a pixel up ({i})", () => InputManager.MoveMouseTo(master.ScreenSpaceDrawQuad.Centre - new osuTK.Vector2(0, 20 + moves * 0.5f)));
            }

            AddAssert("master up 5%", () => audio.Volume.Value - before, () => Is.EqualTo(0.05).Within(0.001));

            AddStep("3 pixels down", () => InputManager.MoveMouseTo(master.ScreenSpaceDrawQuad.Centre - new osuTK.Vector2(0, 22)));
            AddAssert("master up 2%", () => audio.Volume.Value - before, () => Is.EqualTo(0.02).Within(0.001));
            AddStep("let go", () => InputManager.ReleaseButton(osuTK.Input.MouseButton.Left));
        }

        [Test]
        public void TestGameMetersWithoutTheSetting()
        {
            AddStep("stop using stable volume control", () => config.SetValue(OsuSetting.StableVolumeControl, false));
            AddStep("volume up", () => volume.Adjust(GlobalAction.IncreaseVolume));
            AddAssert("stable's not shown", () => !shown);
            AddAssert("game's shown", () => volume.State.Value == Visibility.Visible);
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("reset", () =>
            {
                config.SetValue(OsuSetting.StableVolumeControl, false);
                config.SetValue(OsuSetting.StableVolumeStyle, StableVolumeStyle.Current);
                skins.CurrentSkinInfo.SetDefault();
            });
        }
    }
}
