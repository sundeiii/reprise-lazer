// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens.Play.HUD.Counters;
using osuTK;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>Reprise: BTMC's stream overlay pp counter in a real (autoplayed) play.</summary>
    public partial class TestSceneBtmcSecondCounter : OsuPlayerTestScene
    {
        public static Action<string>? Screenshot;

        protected override bool Autoplay => true;

        protected override bool HasCustomSteps => true;

        [Test]
        public void TestInPlay()
        {
            CreateTest();

            AddStep("add the counter", () => Player.HUDOverlay.Add(new BtmcSecondPerformancePointsCounter
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Position = new Vector2(-10, 80),
                Scale = new Vector2(1.6f),
            }));

            AddUntilStep("max pp known", () => stats().MaxPerformancePoints.Value > 0);
            AddAssert("star rating is the map's", () => stats().StarRating.Value,
                () => Is.EqualTo(Player.GameplayState.Ruleset.CreateDifficultyCalculator(Beatmap.Value).Calculate(Player.GameplayState.Mods).StarRating).Within(0.0001));
            AddAssert("star rating shown", () => texts().Contains(stats().StarRating.Value.ToString(@"0.00", System.Globalization.CultureInfo.InvariantCulture)));
            AddUntilStep("into the map", () => Player.GameplayClockContainer.CurrentTime > Beatmap.Value.Beatmap.HitObjects[40].StartTime);
            AddUntilStep("pp going up", () => stats().PerformancePoints.Value > 0);
            AddAssert("no more than the most", () => stats().PerformancePoints.Value <= stats().MaxPerformancePoints.Value);
            AddAssert("max shown", () => texts().Any(t => t == $"/{stats().MaxPerformancePoints.Value:#,0} pp"));
            AddAssert("stats filled in", () => texts().Count(t => t.Length > 0 && char.IsDigit(t[0])) >= 8);
            AddWaitStep("settle", 5);
            AddStep("screenshot", () => Screenshot?.Invoke("btmc-second"));
            AddWaitStep("saved", 5);
        }

        private LivePlayStats stats() => Player.ChildrenOfType<BtmcSecondPerformancePointsCounter>().Single().ChildrenOfType<LivePlayStats>().Single();

        private string[] texts() => Player.ChildrenOfType<BtmcSecondPerformancePointsCounter>().Single().ChildrenOfType<OsuSpriteText>()
                                          .Select(t => t.Text.ToString()).ToArray();
    }
}
