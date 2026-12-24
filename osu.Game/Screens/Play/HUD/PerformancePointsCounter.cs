// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Screens.Play.HUD
{
    public abstract partial class PerformancePointsCounter : RollingCounter<int>
    {
        public bool UsesFixedAnchor { get; set; }

        [Resolved]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved]
        private GameplayState? gameplayState { get; set; }

        [Resolved]
        private IBindable<WorkingBeatmap>? workingBeatmap { get; set; }

        private LiveDifficulty? difficulty;

        // Reprise: whether the last judgement is to be looked at again, its difficulty not being worked out yet.
        private bool awaitingDifficulty = true;
        private DifficultyAttributes? shownAttributes;

        private JudgementResult? lastJudgement;
        private PerformanceCalculator? performanceCalculator;
        private ScoreInfo? scoreInfo;

        private Mod[]? clonedMods;

        [BackgroundDependencyLoader]
        private void load()
        {
            if (gameplayState != null)
            {
                performanceCalculator = gameplayState.Ruleset.CreatePerformanceCalculator();
                clonedMods = gameplayState.Mods.Select(m => m.DeepClone()).ToArray();

                scoreInfo = new ScoreInfo(gameplayState.Score.ScoreInfo.BeatmapInfo, gameplayState.Score.ScoreInfo.Ruleset) { Mods = clonedMods };

                difficulty = LiveDifficulty.For(gameplayState, workingBeatmap?.Value);
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement += onJudgementChanged;
                scoreProcessor.JudgementReverted += onJudgementChanged;
            }

            if (gameplayState?.LastJudgementResult.Value != null)
                onJudgementChanged(gameplayState.LastJudgementResult.Value);
        }

        protected override void Update()
        {
            base.Update();

            if (!awaitingDifficulty || difficulty?.Started != true)
                return;

            if (lastJudgement != null)
            {
                // Only when there's something newer to show.
                var attributes = difficulty.At(lastJudgement.HitObject.GetEndTime(), out bool exact);
                if (exact || attributes != shownAttributes)
                    onJudgementChanged(lastJudgement);
            }
            else
            {
                awaitingDifficulty = false;
                IsValid = true;
            }
        }

        public virtual bool IsValid { get; set; }

        private void onJudgementChanged(JudgementResult judgement)
        {
            lastJudgement = judgement;

            // Reprise: worked out note by note as the map's played, shared with the play's other counters.
            bool exact = true;
            var attrib = difficulty?.At(judgement.HitObject.GetEndTime(), out exact);
            awaitingDifficulty = !exact;
            shownAttributes = attrib;

            if (attrib == null && awaitingDifficulty && IsValid)
                return;

            if (gameplayState == null || attrib == null || scoreProcessor == null)
            {
                IsValid = false;
                return;
            }

            scoreProcessor.PopulateScore(scoreInfo!);
            Current.Value = (int)Math.Round(performanceCalculator?.Calculate(scoreInfo!, attrib).Total ?? 0, MidpointRounding.AwayFromZero);
            IsValid = true;
        }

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
