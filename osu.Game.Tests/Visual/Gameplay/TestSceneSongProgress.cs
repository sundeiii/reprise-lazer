// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Tests.Visual.Gameplay
{
    [TestFixture]
    public partial class TestSceneSongProgress : SkinnableHUDComponentTestScene
    {
        private GameplayClockContainer gameplayClockContainer = null!;

        private Box background = null!;

        private const double skip_target_time = -2000;

        [BackgroundDependencyLoader]
        private void load()
        {
            Beatmap.Value = CreateWorkingBeatmap(new OsuRuleset().RulesetInfo);

            FrameStabilityContainer frameStabilityContainer;

            AddRange(new Drawable[]
            {
                background = new Box
                {
                    Colour = Color4.Black,
                    RelativeSizeAxes = Axes.Both,
                    Depth = float.MaxValue
                },
                gameplayClockContainer = new MasterGameplayClockContainer(Beatmap.Value, skip_target_time)
                {
                    Child = frameStabilityContainer = new FrameStabilityContainer
                    {
                        Child = new FakeLoad()
                    }
                }
            });

            Dependencies.CacheAs<IGameplayClock>(gameplayClockContainer);
            Dependencies.CacheAs<IFrameStableClock>(frameStabilityContainer);
        }

        private partial class FakeLoad : Drawable
        {
            protected override void Update()
            {
                base.Update();
                Thread.Sleep(1);
            }
        }

        [SetUpSteps]
        public void SetupSteps()
        {
            AddStep("reset clock", () => gameplayClockContainer.Reset());
            AddStep("set hit objects", () => this.ChildrenOfType<SongProgress>().ForEach(progress => progress.Objects = Beatmap.Value.Beatmap.HitObjects));
            AddStep("hook seeking", () =>
            {
                applyToDefaultProgress(d => d.ChildrenOfType<DefaultSongProgressBar>().Single().OnSeek += t => gameplayClockContainer.Seek(t));
                applyToArgonProgress(d => d.ChildrenOfType<ArgonSongProgressBar>().Single().OnSeek += t => gameplayClockContainer.Seek(t));
                applyToLegacyProgress(d => d.ChildrenOfType<LegacySongProgress>().Single().OnSeek += t => gameplayClockContainer.Seek(t));
            });
            AddStep("seek to intro", () => gameplayClockContainer.Seek(skip_target_time));
            AddStep("start", () => gameplayClockContainer.Start());
        }

        [Test]
        public void TestBasic()
        {
            AddToggleStep("toggle seeking", b =>
            {
                applyToDefaultProgress(s => s.Interactive.Value = b);
                applyToArgonProgress(s => s.Interactive.Value = b);
                applyToLegacyProgress(s => s.Interactive.Value = b);
            });

            AddToggleStep("toggle graph", b =>
            {
                applyToDefaultProgress(s => s.ShowGraph.Value = b);
                applyToArgonProgress(s => s.ShowGraph.Value = b);
            });

            AddStep("set white background", () => background.FadeColour(Color4.White, 200, Easing.OutQuint));
            AddStep("randomise background colour", () => background.FadeColour(new Colour4(RNG.NextSingle(), RNG.NextSingle(), RNG.NextSingle(), 1), 200, Easing.OutQuint));

            AddStep("stop", gameplayClockContainer.Stop);
        }

        [Test]
        public void TestSeekToKnownTime()
        {
            AddStep("seek to known time", () => gameplayClockContainer.Seek(60000));
            AddWaitStep("wait some for seek", 15);
            AddStep("stop", () => gameplayClockContainer.Stop());
        }

        [Resolved]
        private osu.Game.Configuration.OsuConfigManager config { get; set; } = null!;

        // Reprise: stable's bars, where stable draws them (in its 640x480 units, 3 high).
        [TestCase(LegacyProgressDisplay.TopRight, 170f)]
        [TestCase(LegacyProgressDisplay.BottomRight, 118f)]
        [TestCase(LegacyProgressDisplay.Bottom, -1f)]
        public void TestStableBars(LegacyProgressDisplay display, float stableWidth)
        {
            AddStep($"show {display}", () => config.SetValue(osu.Game.Configuration.OsuSetting.StableProgressDisplay, display));
            AddStep("seek to known time", () => gameplayClockContainer.Seek(60000));
            AddUntilStep("bar filling", () => legacy().BarFill, () => Is.GreaterThan(0).And.LessThan(1));

            AddAssert("bar where stable has it", () =>
            {
                var p = legacy();
                var hud = p.Parent!;
                var quad = hud.ToLocalSpace(p.Bar.ScreenSpaceDrawQuad);
                float unit = hud.DrawHeight / 480;
                float width = stableWidth < 0 ? hud.DrawWidth : stableWidth * unit;

                bool rightPlace = display switch
                {
                    LegacyProgressDisplay.TopRight => Precision.AlmostEquals(quad.TopRight.X, hud.DrawWidth - 8 * unit, 0.5f),
                    LegacyProgressDisplay.BottomRight => Precision.AlmostEquals(quad.TopRight.X, hud.DrawWidth, 0.5f) && Precision.AlmostEquals(quad.TopLeft.Y, 460 * unit, 0.5f),
                    _ => Precision.AlmostEquals(quad.BottomLeft.Y, hud.DrawHeight, 0.5f) && Precision.AlmostEquals(quad.TopLeft.X, 0, 0.5f),
                };

                return rightPlace && Precision.AlmostEquals(quad.Width, width, 0.5f) && Precision.AlmostEquals(quad.Height, 3 * unit, 0.5f);
            });

            AddAssert("pie hidden", () => legacy().ChildrenOfType<osu.Framework.Graphics.UserInterface.CircularProgress>().Single().Parent!.Alpha == 0);
            AddStep("back to the pie", () => config.SetValue(osu.Game.Configuration.OsuSetting.StableProgressDisplay, LegacyProgressDisplay.Pie));
            AddAssert("bar hidden", () => legacy().Bar.Alpha == 0);
        }

        private LegacySongProgress legacy() => this.ChildrenOfType<LegacySongProgress>().First();

        private void applyToArgonProgress(Action<ArgonSongProgress> action) =>
            this.ChildrenOfType<ArgonSongProgress>().ForEach(action);

        private void applyToDefaultProgress(Action<DefaultSongProgress> action) =>
            this.ChildrenOfType<DefaultSongProgress>().ForEach(action);

        private void applyToLegacyProgress(Action<LegacySongProgress> action) =>
            this.ChildrenOfType<LegacySongProgress>().ForEach(action);

        protected override Drawable CreateDefaultImplementation() => new DefaultSongProgress();

        protected override Drawable CreateArgonImplementation() => new ArgonSongProgress();

        protected override Drawable CreateLegacyImplementation() => new LegacySongProgress();
    }
}
