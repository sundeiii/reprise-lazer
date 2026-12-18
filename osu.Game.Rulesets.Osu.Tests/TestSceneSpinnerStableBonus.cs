// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Scoring;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Osu.Tests
{
    /// <summary>Reprise: the spinner's bonus counter in osu!stable's scorings goes up stable's 1000 a bonus spin, otherwise lazer's 50.</summary>
    public partial class TestSceneSpinnerStableBonus : OsuTestScene
    {
        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private DrawableSpinner spinner = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("a spinner", () =>
            {
                var s = new Spinner { StartTime = Time.Current + 1000, EndTime = Time.Current + 6000 };
                s.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());
                Child = spinner = new DrawableSpinner(s) { Anchor = Anchor.Centre };
            });
        }

        [TestCase(ScoringMode.ScoreV1, 1000)]
        [TestCase(ScoringMode.ScoreV2, 1000)]
        [TestCase(ScoringMode.Standardised, 50)]
        [TestCase(ScoringMode.Classic, 50)]
        public void TestBonusPerSpin(ScoringMode mode, int perSpin)
        {
            AddStep($"{mode}", () => config.SetValue(OsuSetting.ScoreDisplayMode, mode));
            AddAssert($"{perSpin} a bonus spin", () => spinner.MaximumBonusScore, () => Is.EqualTo(perSpin * spinner.HitObject.MaximumBonusSpins));
            AddStep("standardised again", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised));
        }
    }
}
