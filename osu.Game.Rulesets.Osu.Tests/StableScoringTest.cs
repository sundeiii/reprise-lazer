// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Difficulty;
using osu.Game.Rulesets.Osu.Judgements;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.Osu.Tests
{
    /// <summary>Reprise: osu!stable's ScoreV1 and ScoreV2 as the game keeps them (<see cref="OsuStableScoring"/>).</summary>
    [TestFixture]
    public class StableScoringTest
    {
        private static (OsuScoreProcessor Processor, IBeatmap Playable, IWorkingBeatmap Working) play(Func<HitObject, JudgementResult, HitResult>? judge = null, Mod[]? mods = null)
        {
            var ruleset = new OsuRuleset();
            var beatmap = new TestBeatmap(ruleset.RulesetInfo);
            // No spinners: stable's spinner bonus depends on how it's spun, which the simulator guesses.
            beatmap.HitObjects.RemoveAll(h => h is IHasDuration && h is not IHasPath);
            var working = new TestWorkingBeatmap(beatmap);
            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<Mod>());

            var processor = new OsuScoreProcessor();
            if (mods != null)
                processor.Mods.Value = mods;
            processor.ApplyBeatmap(playable);

            foreach (var obj in playable.HitObjects)
                apply(processor, obj, judge);

            return (processor, playable, working);
        }

        private static void apply(ScoreProcessor processor, HitObject obj, Func<HitObject, JudgementResult, HitResult>? judge)
        {
            foreach (var nested in obj.NestedHitObjects)
                apply(processor, nested, judge);

            var result = new OsuJudgementResult(obj, obj.CreateJudgement());
            result.Type = judge?.Invoke(obj, result) ?? result.Judgement.MaxResult;
            processor.ApplyResult(result);
        }

        // The player fills its score in after every judgement: the play keeps its ScoreV1 at the end, not its first hit's (300).
        [Test]
        public void ThePlayKeepsItsFinalScoreV1()
        {
            var ruleset = new OsuRuleset();
            var working = new TestWorkingBeatmap(new TestBeatmap(ruleset.RulesetInfo));
            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<Mod>());
            var processor = new OsuScoreProcessor();
            processor.ApplyBeatmap(playable);

            var score = new ScoreInfo { Ruleset = ruleset.RulesetInfo };

            foreach (var obj in playable.HitObjects)
            {
                apply(processor, obj, null);
                processor.PopulateScore(score);
            }

            Assert.That(score.LegacyTotalScore, Is.GreaterThan(300));
            Assert.That(score.LegacyTotalScore, Is.EqualTo(processor.GetStableScore(ScoringMode.ScoreV1)));
        }

        // The HUD's pp counters fill in scores of their own after every judgement too: the play's own still follows to its end.
        [Test]
        public void ThePlayKeepsItsFinalScoreV1WithCountersFillingTheirOwn()
        {
            var ruleset = new OsuRuleset();
            var working = new TestWorkingBeatmap(new TestBeatmap(ruleset.RulesetInfo));
            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<Mod>());
            var processor = new OsuScoreProcessor();
            processor.ApplyBeatmap(playable);

            var score = new ScoreInfo { Ruleset = ruleset.RulesetInfo };
            var counters = new ScoreInfo { Ruleset = ruleset.RulesetInfo };

            for (int i = 0; i < playable.HitObjects.Count; i++)
            {
                apply(processor, playable.HitObjects[i], null);
                processor.PopulateScore(score);

                // One starts once its attributes are in, a few hits along.
                if (i >= 3)
                    processor.PopulateScore(counters);
            }

            Assert.That(score.LegacyTotalScore, Is.EqualTo(processor.GetStableScore(ScoringMode.ScoreV1)));
            Assert.That(counters.LegacyTotalScore, Is.EqualTo(processor.GetStableScore(ScoringMode.ScoreV1)));
        }

        // A stable score from elsewhere (reprise.pw's, a stable play's) is left as it is.
        [Test]
        public void AStableScoreFromElsewhereStays()
        {
            var (processor, _, _) = play();
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo, LegacyTotalScore = 12345 };

            processor.PopulateScore(score);
            processor.PopulateScore(score);

            Assert.That(score.LegacyTotalScore, Is.EqualTo(12345));
        }

        [Test]
        public void AnSS_IsAMillionInScoreV2()
        {
            var (processor, _, _) = play();
            Assert.That(processor.GetDisplayScore(ScoringMode.ScoreV2), Is.EqualTo(1_000_000).Within(1));
        }

        [Test]
        public void AnSS_IsStablesScoreV1()
        {
            var (processor, playable, working) = play();
            var attributes = new OsuLegacyScoreSimulator().Simulate(working, playable);

            Assert.That((double)processor.GetDisplayScore(ScoringMode.ScoreV1), Is.EqualTo((double)(attributes.AccuracyScore + attributes.ComboScore)).Within(0.002).Percent);
        }

        [Test]
        public void AnSS_IsStablesScoreV1ToThePoint()
        {
            var (processor, playable, working) = play();
            var attributes = new OsuLegacyScoreSimulator().Simulate(working, playable);

            Assert.That(processor.GetDisplayScore(ScoringMode.ScoreV1), Is.EqualTo(attributes.AccuracyScore + attributes.ComboScore + attributes.BonusScore));
        }

        [Test]
        public void ASliderFollowedThrough_IsA300InScoreV1_HoweverEarlyItsHead()
        {
            // Stable judges a slider by how many of its parts were hit, not by its head's timing.
            var (perfect, _, _) = play();
            var (earlyHeads, _, _) = play((obj, r) => obj is SliderHeadCircle ? HitResult.Ok : r.Judgement.MaxResult);

            Assert.That(earlyHeads.GetDisplayScore(ScoringMode.ScoreV1), Is.EqualTo(perfect.GetDisplayScore(ScoringMode.ScoreV1)));
            Assert.That(earlyHeads.GetDisplayScore(ScoringMode.ScoreV2), Is.LessThan(perfect.GetDisplayScore(ScoringMode.ScoreV2)));
        }

        [Test]
        public void ASliderWithAPartMissed_IsLessThanA300InScoreV1()
        {
            var (perfect, _, _) = play();
            // Its end missed: no combo broken (lazer's tail doesn't break it, nor does stable's), only the slider's judgement.
            var (missedEnds, _, _) = play((obj, r) => obj is SliderTailCircle ? r.Judgement.MinResult : r.Judgement.MaxResult);

            Assert.That(missedEnds.GetDisplayScore(ScoringMode.ScoreV1), Is.LessThan(perfect.GetDisplayScore(ScoringMode.ScoreV1)));
        }

        [Test]
        public void Rewinding_TakesItAllBack()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new TestBeatmap(ruleset.RulesetInfo);
            beatmap.HitObjects.RemoveAll(h => h is IHasDuration && h is not IHasPath);
            var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<Mod>());

            var processor = new OsuScoreProcessor();
            processor.ApplyBeatmap(playable);

            var results = new List<JudgementResult>();

            foreach (var obj in playable.HitObjects.SelectMany(o => o.NestedHitObjects.Append(o)))
            {
                var result = new OsuJudgementResult(obj, obj.CreateJudgement());
                // Missed ticks and early heads: sliders that aren't 300s.
                result.Type = obj is SliderTick || obj is SliderHeadCircle ? result.Judgement.MinResult : result.Judgement.MaxResult;
                processor.ApplyResult(result);
                results.Add(result);
            }

            Assert.That(processor.GetDisplayScore(ScoringMode.ScoreV1), Is.GreaterThan(0));

            for (int i = results.Count - 1; i >= 0; i--)
                processor.RevertResult(results[i]);

            Assert.That(processor.GetDisplayScore(ScoringMode.ScoreV1), Is.Zero);
            Assert.That(processor.GetDisplayScore(ScoringMode.ScoreV2), Is.Zero);
        }

        [Test]
        public void AMiss_CostsMoreInTheMiddle()
        {
            var circles = play().Playable.HitObjects.OfType<HitCircle>().Select(c => c.StartTime).ToList();
            var (start, _, _) = play(missAt(circles[0]));
            var (middle, _, _) = play(missAt(circles[circles.Count / 2]));

            Assert.That(middle.GetDisplayScore(ScoringMode.ScoreV1), Is.LessThan(start.GetDisplayScore(ScoringMode.ScoreV1)));
            Assert.That(middle.GetDisplayScore(ScoringMode.ScoreV2), Is.LessThan(start.GetDisplayScore(ScoringMode.ScoreV2)));

            static Func<HitObject, JudgementResult, HitResult> missAt(double time) =>
                (obj, r) => obj is HitCircle && !(obj is SliderHeadCircle) && obj.StartTime == time ? HitResult.Miss : r.Judgement.MaxResult;
        }

        [Test]
        public void TheResultsScreen_GetsThePlaysOwnScores()
        {
            var (processor, _, _) = play();
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo };
            processor.PopulateScore(score);

            Assert.That(score.GetDisplayScore(ScoringMode.ScoreV2), Is.EqualTo(processor.GetDisplayScore(ScoringMode.ScoreV2)));
            Assert.That(score.GetDisplayScore(ScoringMode.ScoreV1), Is.EqualTo(processor.GetDisplayScore(ScoringMode.ScoreV1)));
        }

        // A local play, saved and read back (StableScoreV1 isn't stored): its ScoreV1 kept as its stable score, not Classic's number.
        [Test]
        public void ASavedPlay_KeepsItsScoreV1()
        {
            var (processor, _, _) = play((_, r) => r.Judgement.MaxResult == HitResult.Great ? HitResult.Ok : r.Judgement.MaxResult);
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo };
            processor.PopulateScore(score);
            long v1 = processor.GetDisplayScore(ScoringMode.ScoreV1);
            score.StableScoreV1 = null;

            Assert.That(score.LegacyTotalScore, Is.EqualTo(v1));
            Assert.That(score.GetDisplayScore(ScoringMode.ScoreV1), Is.EqualTo(v1));
            Assert.That(score.GetDisplayScore(ScoringMode.ScoreV1), Is.Not.EqualTo(score.GetDisplayScore(ScoringMode.Classic)));
        }

        // An old local play (its ScoreV1 not kept): estimated from its counts and max combo on the map.
        private static (long Real, long Estimate) estimateAgainstReal(Func<HitObject, JudgementResult, HitResult>? judge)
        {
            var (processor, _, working) = play(judge);
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo };
            processor.PopulateScore(score);
            long real = processor.GetDisplayScore(ScoringMode.ScoreV1);
            score.StableScoreV1 = null;
            score.LegacyTotalScore = null;

            return (real, new OsuRuleset().GetStableScoreV1Estimate(score, working) ?? 0);
        }

        [Test]
        public void AnOldFullCombo_IsEstimatedAsItsScoreV1()
        {
            var (real, estimate) = estimateAgainstReal(null);
            Assert.That(estimate, Is.EqualTo(real).Within(10).Percent);
        }

        [Test]
        public void AnOldPlayWithBreaks_IsEstimatedClose()
        {
            int circles = 0;
            // Every 15th circle missed, a few 100s.
            var (real, estimate) = estimateAgainstReal((h, r) => h.GetType() == typeof(HitCircle)
                ? ++circles % 15 == 0 ? HitResult.Miss : circles % 7 == 0 ? HitResult.Ok : HitResult.Great
                : r.Judgement.MaxResult);

            Assert.That(estimate, Is.EqualTo(real).Within(10).Percent);
            Assert.That(estimate, Is.LessThan(estimateAgainstReal(null).Estimate));
        }

        [Test]
        public void AnOldRelaxPlay_KeepsItsComboScore()
        {
            var (processor, _, working) = play(mods: new Mod[] { new OsuModRelax() });
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo, Mods = new Mod[] { new OsuModRelax() } };
            processor.PopulateScore(score);
            long real = processor.GetDisplayScore(ScoringMode.ScoreV1);
            score.StableScoreV1 = null;
            score.LegacyTotalScore = null;

            long? estimate = new OsuRuleset().GetStableScoreV1Estimate(score, working);
            long? first = new OsuRuleset().GetStableScoreV1Estimate(score, working, relaxWithoutCombo: true);

            Assert.That(estimate, Is.EqualTo(real).Within(10).Percent);
            Assert.That(first, Is.LessThan(real / 2));
        }

        [Test]
        public void AScoreV2Play_KeepsNoScoreV1()
        {
            var (processor, _, _) = play();
            processor.Mods.Value = new Mod[] { new ModScoreV2() };
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo, Mods = new Mod[] { new ModScoreV2() } };
            processor.PopulateScore(score);

            Assert.That(score.LegacyTotalScore, Is.Null);
        }

        [Test]
        public void AStoredSS_IsEstimatedAsAMillion()
        {
            var (processor, _, _) = play();
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo };
            processor.PopulateScore(score);
            score.StableScoreV2 = null;

            Assert.That(score.GetDisplayScore(ScoringMode.ScoreV2), Is.EqualTo(1_000_000).Within(1000));
        }

        [Test]
        public void ALazerPlayWithAStableScoreOfZero_IsEstimated()
        {
            var (processor, _, _) = play();
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo, LegacyTotalScore = 0 };
            processor.PopulateScore(score);
            score.StableScoreV1 = null;

            Assert.That(score.GetDisplayScore(ScoringMode.ScoreV1), Is.GreaterThan(0));
        }

        [Test]
        public void AStablePlay_ShowsItsOwnStableScore()
        {
            var score = new ScoreInfo { Ruleset = new OsuRuleset().RulesetInfo, LegacyTotalScore = 31_925_794, TotalScore = 900_000 };

            Assert.That(score.GetDisplayScore(ScoringMode.ScoreV1), Is.EqualTo(31_925_794));
        }

        [Test]
        public void AStablePlay_IsEstimatedLikeALazerOne()
        {
            // Suyung_'s stable play in the screenshot: 99.45%, 1,131x on a map of 932 objects and 1,240 combo.
            var stable = new Dictionary<HitResult, int> { [HitResult.Great] = 924, [HitResult.Ok] = 8 };
            var stableMaximum = new Dictionary<HitResult, int> { [HitResult.Great] = 932, [HitResult.LegacyComboIncrease] = 308 };
            long estimate = OsuStableScoring.EstimateScoreV2(stable, stableMaximum, 1131, Array.Empty<Mod>());

            var lazer = new Dictionary<HitResult, int> { [HitResult.Great] = 924, [HitResult.Ok] = 8, [HitResult.SliderTailHit] = 305, [HitResult.LargeTickHit] = 3 };
            var lazerMaximum = new Dictionary<HitResult, int> { [HitResult.Great] = 932, [HitResult.SliderTailHit] = 305, [HitResult.LargeTickHit] = 3 };

            Assert.That(estimate, Is.GreaterThan(850_000));
            Assert.That(estimate, Is.EqualTo(OsuStableScoring.EstimateScoreV2(lazer, lazerMaximum, 1131, Array.Empty<Mod>())).Within(1000));
        }

        [Test]
        public void ScoreV2Mods_AreStables()
        {
            Assert.That(OsuStableScoring.ModMultiplier(new Mod[] { new osu.Game.Rulesets.Osu.Mods.OsuModHardRock(), new osu.Game.Rulesets.Osu.Mods.OsuModDoubleTime() }, true), Is.EqualTo(1.32).Within(1e-9));
            Assert.That(OsuStableScoring.ModMultiplier(new Mod[] { new osu.Game.Rulesets.Osu.Mods.OsuModHardRock(), new osu.Game.Rulesets.Osu.Mods.OsuModDoubleTime() }, false), Is.EqualTo(1.06 * 1.12).Within(1e-9));
            Assert.That(OsuStableScoring.ModMultiplier(new Mod[] { new osu.Game.Rulesets.Osu.Mods.OsuModRelax() }, false), Is.EqualTo(1));
        }
    }
}
