// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Caching;
using osu.Framework.Graphics;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Screens.Play.Leaderboards
{
    public partial class SoloGameplayLeaderboardProvider : Component, IGameplayLeaderboardProvider
    {
        public IBindableList<GameplayLeaderboardScore> Scores => scores;
        private readonly BindableList<GameplayLeaderboardScore> scores = new BindableList<GameplayLeaderboardScore>();

        [Resolved]
        private LeaderboardManager? leaderboardManager { get; set; }

        [Resolved]
        private GameplayState? gameplayState { get; set; }

        private readonly Cached sorting = new Cached();
        private bool isPartial;

        // Reprise: the board's scores as they come (song select may still be loading them when the play or replay starts, often
        // refetching as a replay begins: read once, they were sometimes there and sometimes not).
        private readonly IBindable<LeaderboardScores?> globalScores = new Bindable<LeaderboardScores?>();

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (gameplayState != null)
            {
                var localScore = new GameplayLeaderboardScore(gameplayState, tracked: true, GameplayLeaderboardScore.ComboDisplayMode.Highest)
                {
                    // Local score should always show lower than any existing scores in cases of ties.
                    TotalScoreTiebreaker = long.MaxValue
                };
                localScore.TotalScore.BindValueChanged(_ =>
                {
                    sorting.Invalidate();
                    // Reprise: at once, as osu!stable's scoreboard does (the once-a-second sort left a pass up to a second late).
                    Scheduler.AddOnce(sort);
                });
                scores.Add(localScore);
            }

            isPartial = true;

            if (leaderboardManager != null)
            {
                globalScores.BindTo(leaderboardManager.Scores);
                globalScores.BindValueChanged(s => Scheduler.AddOnce(showBoard, s.NewValue), true);
            }

            scoringMode = config?.GetBindable<ScoringMode>(Configuration.OsuSetting.ScoreDisplayMode);
            scoringMode?.BindValueChanged(_ =>
            {
                sorting.Invalidate();
                sort();
            });

            sort();
            Scheduler.AddDelayed(sort, 1000, true);
        }

        private bool boardShown;

        [Resolved]
        private Configuration.OsuConfigManager? config { get; set; }

        private Bindable<ScoringMode>? scoringMode;

        // The board's scores once they're there (kept after: a later refetch's, gone for a moment, doesn't empty the board mid-play).
        private void showBoard(LeaderboardScores? board)
        {
            if (board == null || boardShown)
                return;

            boardShown = true;
            isPartial = board.IsPartial;

            var watched = gameplayState?.Score.ScoreInfo;

            // Reprise: the watched score's place on the board, left empty by taking it off: the scores below it move up one
            // (as in stable, where watching #1's replay has #2 at the top as #1 and the replay climbing to its place).
            watchedPosition = watched == null ? null : board.AllScores.FirstOrDefault(s => isSameScore(s, watched))?.Position;

            // All at once: each add made the boards showing them rebuild (100 scores, a two-second freeze as the map started).
            scores.AddRange(board.AllScores.OrderByTotalScore()
                                 // Watching a replay of a score on the board: it's shown once, as the one being played (as stable does).
                                 .Where(topScore => watched == null || !isSameScore(topScore, watched))
                                 .Select(topScore => new GameplayLeaderboardScore(topScore, false, GameplayLeaderboardScore.ComboDisplayMode.Highest)));

            sorting.Invalidate();
            sort();
        }

        private int? watchedPosition;

        /// <summary>A board score's place as the board had it, less one below the watched score (it's off the board).</summary>
        private int? initialPosition(GameplayLeaderboardScore score)
        {
            // Reprise: in stable's scorings, its place among the board's by the score shown (the server's places are by lazer's score:
            // shown in ScoreV1's order they jumped about, 74, 49, 75, 77, and the player's own had none between them).
            if (stablePositions != null)
                return stablePositions.TryGetValue(score, out int stablePosition) ? stablePosition : null;

            return score.InitialPosition is int position && watchedPosition is int watched && position > watched ? position - 1 : score.InitialPosition;
        }

        private Dictionary<GameplayLeaderboardScore, int>? stablePositions;

        private int? initialPositionOnBoard(GameplayLeaderboardScore score)
            => score.InitialPosition is int position && watchedPosition is int watched && position > watched ? position - 1 : score.InitialPosition;

        private static bool isSameScore(ScoreInfo a, ScoreInfo b)
            => (a.OnlineID > 0 && a.OnlineID == b.OnlineID) || (a.LegacyOnlineID > 0 && a.LegacyOnlineID == b.LegacyOnlineID);

        // logic shared with PlaylistsGameplayLeaderboardProvider
        private void sort()
        {
            if (sorting.IsValid)
                return;

            // Reprise: in stable's scorings, by the score shown (the board's order the server's, by lazer's score, otherwise disagreed).
            var mode = scoringMode?.Value ?? ScoringMode.Standardised;

            if (mode is ScoringMode.ScoreV1 or ScoringMode.ScoreV2)
            {
                // The board's own (not the ones being played), by the score shown, numbered from the first of them the board had.
                var board = scores.Where(i => !i.Tracked).ToList();
                int first = board.Select(i => initialPositionOnBoard(i)).Where(p => p != null).Select(p => p!.Value).DefaultIfEmpty(1).Min();

                stablePositions = board.OrderByDescending(i => i.GetDisplayScore(mode))
                                       .ThenBy(i => i.TotalScoreTiebreaker)
                                       .Select((i, index) => (i, index))
                                       .ToDictionary(x => x.i, x => first + x.index);
            }
            else
                stablePositions = null;

            var orderedByScore = (mode is ScoringMode.ScoreV1 or ScoringMode.ScoreV2
                                     ? scores.OrderByDescending(i => i.GetDisplayScore(mode))
                                     : scores.OrderByDescending(i => i.TotalScore.Value))
                                 .ThenBy(i => i.TotalScoreTiebreaker)
                                 .ToList();

            int delta = 0;

            for (int i = 0; i < orderedByScore.Count; i++)
            {
                var score = orderedByScore[i];

                // see `SoloResultsScreen.FetchScores()` for another place that does the same thing with slight deviations
                // if this code is changed, that code should probably be changed as well

                score.DisplayOrder.Value = i + 1;

                // if we know we have all scores there can ever be, we can do the simple and obvious thing.
                if (!isPartial)
                    score.Position.Value = i + 1;
                else
                {
                    // we have a partial leaderboard, with potential gaps.
                    // we have initial score positions which were valid at the point of starting play.
                    // the assumption here is that non-tracked scores here cannot move around, only tracked ones can.
                    if (score.Tracked)
                    {
                        int? previousScorePosition = i > 0 ? initialPosition(orderedByScore[i - 1]) : 0;
                        int? nextScorePosition = i < orderedByScore.Count - 1 ? initialPosition(orderedByScore[i + 1]) : null;

                        // if the tracked score is perfectly between two scores which have known neighbouring initial positions,
                        // we can assign it the position of the previous score plus one...
                        if (previousScorePosition != null && nextScorePosition != null && previousScorePosition + 1 == nextScorePosition)
                        {
                            score.Position.Value = previousScorePosition + 1;
                            // but we also need to ensure all subsequent scores get shifted down one position, too.
                            delta++;
                        }
                        // conversely, if the tracked score is not between neighbouring two scores and the leaderboard is partial,
                        // we can't really assign a valid position at all. it could be any number between the two neighbours.
                        else
                            score.Position.Value = null;
                    }
                    // for non-tracked scores, we just need to apply any delta that might have come from the tracked scores
                    // which might have been encountered and assigned a position earlier.
                    else
                        score.Position.Value = initialPosition(score) + delta;
                }
            }

            sorting.Validate();
        }
    }
}
