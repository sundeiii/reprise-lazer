// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;

namespace osu.Game.Screens.Play.HUD.Counters
{
    /// <summary>
    /// Reprise: what a play's pp counters show, live (as tosu gives its overlays): its pp so far, its pp if full combo'd (as tosu has it: its 100s and 50s
    /// so far kept, its misses and slider breaks and the rest of the map 300s), its 100s, 50s, misses and slider breaks, its grade, and how far into the map it is.
    /// </summary>
    public partial class LivePlayStats : Component
    {
        /// <summary>The play's pp so far (as the game's own pp counter has it).</summary>
        public readonly BindableInt PerformancePoints = new BindableInt();

        /// <summary>The play's pp if it were a full combo, as tosu has it: its 100s and 50s so far kept, its misses, slider breaks and the rest of the map 300s.</summary>
        public readonly BindableInt FullComboPerformancePoints = new BindableInt();

        /// <summary>The map's pp for a perfect play (every note a 300, a full combo) with the play's mods: what the play can reach at most.</summary>
        public readonly BindableInt MaxPerformancePoints = new BindableInt();

        /// <summary>The map's star rating with the play's mods, 0 until it's worked out (from what the pp is, not waiting for song select's star ratings).</summary>
        public readonly BindableDouble StarRating = new BindableDouble();

        public readonly BindableInt Oks = new BindableInt();
        public readonly BindableInt Mehs = new BindableInt();
        public readonly BindableInt Misses = new BindableInt();

        /// <summary>Combo breaks that weren't misses (a slider's tick, repeat or end let go of).</summary>
        public readonly BindableInt SliderBreaks = new BindableInt();

        public readonly Bindable<ScoreRank> Rank = new Bindable<ScoreRank>(ScoreRank.X);

        /// <summary>How far into the song the play is: its time over the song's whole length (tosu's <c>time.current / time.mp3</c>).</summary>
        public readonly BindableDouble SongProgress = new BindableDouble();

        /// <summary>How far into the map the play is: its time over its last note's end (tosu's <c>time.current / time.full</c>).</summary>
        public readonly BindableDouble MapProgress = new BindableDouble();

        /// <summary>Whether the first note's been reached.</summary>
        public readonly BindableBool Started = new BindableBool();

        [Resolved]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved]
        private GameplayState? gameplayState { get; set; }

        [Resolved]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved]
        private IFrameStableClock? frameStableClock { get; set; }

        [Resolved]
        private IBindable<WorkingBeatmap>? working { get; set; }

        private LiveDifficulty? difficulty;
        private DifficultyAttributes? wholeMap;

        // Whether the last judgement is to be looked at again, its difficulty not being worked out yet.
        private bool awaitingDifficulty;
        private DifficultyAttributes? shownAttributes;

        private PerformanceCalculator? performanceCalculator;
        private ScoreInfo? scoreInfo;
        private JudgementResult? lastJudgement;
        private double firstHitTime;
        private double lastHitTime;

        [BackgroundDependencyLoader]
        private void load()
        {
            if (gameplayState == null)
                return;

            var mods = gameplayState.Mods.Select(m => m.DeepClone()).ToArray();
            performanceCalculator = gameplayState.Ruleset.CreatePerformanceCalculator();
            scoreInfo = new ScoreInfo(gameplayState.Score.ScoreInfo.BeatmapInfo, gameplayState.Score.ScoreInfo.Ruleset) { Mods = mods };
            (firstHitTime, lastHitTime) = BeatmapExtensions.CalculatePlayableBounds(gameplayState.Beatmap.HitObjects);

            difficulty = LiveDifficulty.For(gameplayState, working?.Value);
            difficulty.WholeMap.ContinueWith(task => Schedule(() =>
            {
                wholeMap = task.GetResultSafely();
                StarRating.Value = double.IsFinite(wholeMap.StarRating) ? wholeMap.StarRating : 0;
                updateMaxPerformancePoints();
                updatePerformancePoints();
            }), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (scoreProcessor == null)
                return;

            scoreProcessor.Rank.BindValueChanged(rank => Rank.Value = rank.NewValue, true);
            scoreProcessor.NewJudgement += onJudgementChanged;
            scoreProcessor.JudgementReverted += onJudgementChanged;

            if (gameplayState?.LastJudgementResult.Value != null)
                onJudgementChanged(gameplayState.LastJudgementResult.Value);
        }

        protected override void Update()
        {
            base.Update();

            if (awaitingDifficulty && lastJudgement != null && difficulty != null)
            {
                // Only when there's something newer to show.
                var attributes = difficulty.At(lastJudgement.HitObject.GetEndTime(), out bool exact);
                if (exact || attributes != shownAttributes)
                    updatePerformancePoints();
            }

            IClock? clock = (IClock?)frameStableClock ?? gameplayClock;
            if (clock == null || lastHitTime <= 0)
                return;

            double time = clock.CurrentTime;
            double songLength = working?.Value?.Track.Length > 0 ? working.Value.Track.Length : lastHitTime;

            SongProgress.Value = Math.Clamp(time / songLength, 0, 1);
            MapProgress.Value = Math.Clamp(time / lastHitTime, 0, 1);
            Started.Value = time >= firstHitTime;
        }

        private void onJudgementChanged(JudgementResult judgement)
        {
            lastJudgement = judgement;

            if (scoreProcessor == null)
                return;

            var statistics = scoreProcessor.Statistics;
            Oks.Value = statistics.GetValueOrDefault(HitResult.Ok);
            Mehs.Value = statistics.GetValueOrDefault(HitResult.Meh);
            Misses.Value = statistics.GetValueOrDefault(HitResult.Miss);
            SliderBreaks.Value = statistics.Where(s => s.Key != HitResult.Miss && s.Key.BreaksCombo()).Sum(s => s.Value);

            updatePerformancePoints();
        }

        private void updatePerformancePoints()
        {
            if (lastJudgement == null || difficulty == null || performanceCalculator == null || scoreInfo == null || scoreProcessor == null)
                return;

            var attributes = difficulty.At(lastJudgement.HitObject.GetEndTime(), out bool exact);
            awaitingDifficulty = !exact;
            shownAttributes = attributes;

            scoreProcessor.PopulateScore(scoreInfo);
            // The pp isn't worked out from these, and the full combo's copy of the score would copy all of the play's every time.
            scoreInfo.HitEvents = new List<HitEvent>();

            if (attributes != null)
                PerformancePoints.Value = round(performanceCalculator.Calculate(scoreInfo, attributes).Total);

            if (wholeMap != null)
                FullComboPerformancePoints.Value = round(performanceCalculator.Calculate(fullCombo(scoreInfo, wholeMap), wholeMap).Total);
        }

        // The map played perfectly (known from the start: the maximum statistics are, before any note's hit).
        private void updateMaxPerformancePoints()
        {
            if (MaxPerformancePoints.Value > 0 || wholeMap == null || performanceCalculator == null || scoreInfo == null
                || scoreProcessor == null)
                return;

            var attributes = wholeMap;
            var perfect = scoreInfo.DeepClone();
            scoreProcessor.PopulateScore(perfect);

            var maximum = new Dictionary<HitResult, int>(perfect.MaximumStatistics);
            foreach (var miss in maximum.Keys.Where(k => k.IsMiss()).ToList())
                maximum[miss] = 0;

            perfect.Statistics = maximum;
            perfect.MaxCombo = attributes.MaxCombo;
            perfect.Accuracy = 1;

            MaxPerformancePoints.Value = round(performanceCalculator.Calculate(perfect, attributes).Total);
        }

        // The play as a full combo, as tosu works it out (its calculateFcScore): the 100s and 50s (and the like) played so far kept as they
        // are, every miss and slider break a 300, every note still to come a 300, and every slider tick and end hit.
        private ScoreInfo fullCombo(ScoreInfo score, DifficultyAttributes attributes)
        {
            var maximum = score.MaximumStatistics;
            var played = score.Statistics;
            var result = new Dictionary<HitResult, int>(maximum);

            var basic = maximum.Where(s => s.Key.IsBasic() && s.Value > 0).Select(s => s.Key).ToList();
            HitResult best = basic.DefaultIfEmpty(HitResult.Great).Max();
            int totalNotes = basic.Sum(r => maximum[r]);

            int lesser = 0;

            foreach (var (type, count) in played.Where(s => s.Key.IsBasic() && s.Key.IsHit() && s.Key != best && s.Value > 0))
            {
                result[type] = count;
                lesser += count;
            }

            result[best] = Math.Max(0, totalNotes - lesser);

            foreach (var miss in result.Keys.Where(k => k.IsMiss()).ToList())
                result[miss] = 0;

            // Small ticks (as droplets) don't break combo: those missed stay missed.
            int smallTickMisses = played.GetValueOrDefault(HitResult.SmallTickMiss);

            if (smallTickMisses > 0 && maximum.ContainsKey(HitResult.SmallTickHit))
            {
                result[HitResult.SmallTickHit] = Math.Max(0, maximum[HitResult.SmallTickHit] - smallTickMisses);
                result[HitResult.SmallTickMiss] = smallTickMisses;
            }

            var fc = score.DeepClone();
            fc.Statistics = result;
            fc.MaximumStatistics = maximum;
            fc.MaxCombo = attributes.MaxCombo;

            if (scoreProcessor != null)
                fc.Accuracy = StandardisedScoreMigrationTools.ComputeAccuracy(result, maximum, scoreProcessor);

            return fc;
        }

        private static int round(double pp) => (int)Math.Round(pp, MidpointRounding.AwayFromZero);

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement -= onJudgementChanged;
                scoreProcessor.JudgementReverted -= onJudgementChanged;
            }

            difficulty?.Release();
        }
    }
}
