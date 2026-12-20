// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Osu.Scoring
{
    public partial class OsuScoreProcessor : ScoreProcessor
    {
        public OsuScoreProcessor()
            : base(new OsuRuleset())
        {
        }

        // Reprise: osu!stable's ScoreV1 and ScoreV2 of the play, hit by hit (ScoringMode.ScoreV1 / ScoreV2).
        private readonly OsuStableScoring stable = new OsuStableScoring();

        public override void ApplyBeatmap(IBeatmap beatmap)
        {
            stable.ApplyBeatmap(beatmap);
            base.ApplyBeatmap(beatmap);
        }

        protected override void ApplyScoreChange(JudgementResult result)
        {
            base.ApplyScoreChange(result);
            if (!result.FailedAtJudgement || ApplyNewJudgementsWhenFailed)
                stable.Apply(result, Mods.Value);
        }

        protected override void RemoveScoreChange(JudgementResult result)
        {
            base.RemoveScoreChange(result);
            stable.Revert(result, Mods.Value);
        }

        protected override void Reset(bool storeResults)
        {
            base.Reset(storeResults);
            stable.Reset(storeResults);
        }

        public override long? GetStableScore(ScoringMode mode) => mode switch
        {
            ScoringMode.ScoreV1 => stable.ScoreV1(),
            ScoringMode.ScoreV2 => stable.ScoreV2(Mods.Value),
            _ => null,
        };

        public override void PopulateScore(ScoreInfo score)
        {
            base.PopulateScore(score);
            score.StableScoreV1 = stable.ScoreV1();
            score.StableScoreV2 = stable.ScoreV2(Mods.Value);

            // Kept with the play as its stable score (StableScoreV1 isn't stored): local leaderboards and the results of plays watched
            // again showed Classic's number in ScoreV1. As reprise.pw keeps (and sends back) a lazer play's ScoreV1; not a ScoreV2 play's
            // (stable's score there is the ScoreV2), and never over a stable play's own or one from elsewhere. Kept up to date: the player
            // fills its score in after every judgement, and only setting it while empty kept the first hit's (300) for the whole play.
            if (score.IsLegacyScore || score.Mods.Any(m => m is ModScoreV2))
                return;

            // Per score filled in: the HUD's pp counters fill in scores of their own after every judgement too, and remembering only the
            // last one made the play's own stop following after its first hit (or whenever a counter's attributes came in).
            if (score.LegacyTotalScore == null || (kept.TryGetValue(score, out var box) && box.Value == score.LegacyTotalScore))
            {
                score.LegacyTotalScore = score.StableScoreV1 > 0 ? score.StableScoreV1 : null;
                kept.AddOrUpdate(score, new StrongBox<long?>(score.LegacyTotalScore));
            }
        }

        // Each score this filled in, and the stable score it last kept on it (to tell it from one set from elsewhere).
        private readonly ConditionalWeakTable<ScoreInfo, StrongBox<long?>> kept = new ConditionalWeakTable<ScoreInfo, StrongBox<long?>>();

        public override ScoreRank RankFromScore(double accuracy, IReadOnlyDictionary<HitResult, int> results)
        {
            ScoreRank rank = base.RankFromScore(accuracy, results);

            switch (rank)
            {
                case ScoreRank.S:
                case ScoreRank.X:
                    if (results.GetValueOrDefault(HitResult.Miss) > 0)
                        rank = ScoreRank.A;
                    break;
            }

            return rank;
        }

        protected override HitEvent CreateHitEvent(JudgementResult result)
            => base.CreateHitEvent(result).With((result as OsuHitCircleJudgementResult)?.CursorPositionAtHit);
    }
}
