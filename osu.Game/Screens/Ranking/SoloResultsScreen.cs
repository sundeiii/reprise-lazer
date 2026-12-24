// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Game.Rulesets;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Game.Extensions;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.Leaderboards;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;

namespace osu.Game.Screens.Ranking
{
    public partial class SoloResultsScreen : ResultsScreen
    {
        private readonly IBindable<LeaderboardScores?> globalScores = new Bindable<LeaderboardScores?>();

        private TaskCompletionSource<LeaderboardScores>? requestTaskSource;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private LeaderboardManager leaderboardManager { get; set; } = null!;

        public SoloResultsScreen(ScoreInfo score)
            : base(score)
        {
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            globalScores.BindTo(leaderboardManager.Scores);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (requestTaskSource?.Task.IsCompleted == false)
                requestTaskSource.SetCanceled();
        }

        private async Task<int?> fetchCountryRank()
        {
            Debug.Assert(Score != null);

            // beatmaps unknown to the server have no online scores to look up (the request would throw).
            if (Score.BeatmapInfo!.OnlineID <= 0)
                return null;

            // Reprise: the server refuses country boards to non-supporters, and the other scores wait for this answer.
            if (!api.LocalUser.Value.IsSupporter)
                return null;

            // Reprise: the whole country board, whatever song select's mods filter is.
            var request = new GetScoresRequest(
                Score.BeatmapInfo!,
                Score.Ruleset,
                BeatmapLeaderboardScope.Country,
                null,
                Score.User.CountryCode.ToString()
            );

            await api.PerformAsync(request).ConfigureAwait(false);

            if (request.Response == null)
                return null;

            var userScore = request.Response.UserScore;

            if (userScore?.Score != null)
            {
                if (userScore.Score.MatchesOnlineID(Score)
                    || userScore.Score.UserID == Score.UserID
                    && userScore.Score.TotalScore == Score.TotalScore
                    && userScore.Score.MaxCombo == Score.MaxCombo)
                {
                    return userScore.Position;
                }
            }

            for (int i = 0; i < request.Response.Scores.Count; i++)
            {
                var score = request.Response.Scores[i];

                if (score.MatchesOnlineID(Score)
                    || (score.UserID == Score.UserID
                        && score.TotalScore == Score.TotalScore
                        && score.MaxCombo == Score.MaxCombo))
                {
                    return i + 1;
                }
            }

            return null;
        }

        // Reprise: the play's place on the beatmap's global board (the map's own, as bancho's, for Relax and Autopilot plays too): its own entry
        // there when the server has it, else where its score would place.
        private async Task<int?> fetchGlobalRank()
        {
            Debug.Assert(Score != null);

            if (!api.IsLoggedIn || Score.BeatmapInfo?.OnlineID is not int beatmapId || beatmapId <= 0)
                return null;

            var ruleset = Score.Ruleset;

            // A Relax or Autopilot play with osu!'s scores on: its place among those (and ours), from the mode's board, which has them mixed in.
            var modeRuleset = ruleset.ForMods(Score.Mods);

            if (!modeRuleset.Equals(ruleset))
            {
                var modeRequest = new GetScoresRequest(Score.BeatmapInfo, modeRuleset, BeatmapLeaderboardScope.Global);

                try
                {
                    await api.PerformAsync(modeRequest).ConfigureAwait(false);
                }
                catch
                {
                }

                if (modeRequest.Response is { } modeBoard && modeBoard.Scores.Any(s => s.IsBancho))
                {
                    if (modeBoard.UserScore?.Score is { } best && best.UserID == Score.UserID
                                                                && (best.MatchesOnlineID(Score) || best.TotalScore == Score.TotalScore && best.MaxCombo == Score.MaxCombo))
                        return modeBoard.UserScore.Position;

                    // Not in yet (or not the player's best): where it would place on osu!'s board.
                    var banchoPlace = new GetBanchoPlaceRequest(beatmapId, modeRuleset.ShortName, Score.TotalScore, Score.LegacyTotalScore, Score.Mods.Select(m => m.Acronym));

                    try
                    {
                        await api.PerformAsync(banchoPlace).ConfigureAwait(false);
                    }
                    catch
                    {
                    }

                    if (banchoPlace.Response is { Enabled: true, Place: int onOsu })
                        return onOsu;
                }
            }

            var request = new GetScoresRequest(Score.BeatmapInfo, ruleset, BeatmapLeaderboardScope.Global);

            try
            {
                await api.PerformAsync(request).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }

            if (request.Response is { } response)
            {
                if (response.UserScore?.Score is { } userScore && userScore.UserID == Score.UserID
                                                                && (userScore.MatchesOnlineID(Score) || userScore.TotalScore == Score.TotalScore && userScore.MaxCombo == Score.MaxCombo))
                    return response.UserScore.Position;

                for (int i = 0; i < response.Scores.Count; i++)
                {
                    var s = response.Scores[i];

                    if (s.MatchesOnlineID(Score) || (s.UserID == Score.UserID && s.TotalScore == Score.TotalScore && s.MaxCombo == Score.MaxCombo))
                        return i + 1;
                }
            }

            // Not on the board (not the player's best, someone else's, or not processed yet): where it would place.
            var place = new GetPlaceRequest(beatmapId, ruleset.ShortName, Score.TotalScore, Score.LegacyTotalScore);

            try
            {
                await api.PerformAsync(place).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }

            return place.Response?.Value;
        }

        protected override async Task<ScoreInfo[]> FetchScores()
        {
            Debug.Assert(Score != null);

            // sort mode intentionally omitted to default to score - results screen only supports sorting by score, so don't pass any other to avoid confusion
            var criteria = new LeaderboardCriteria(
                Score.BeatmapInfo!,
                Score.Ruleset,
                leaderboardManager.CurrentCriteria?.Scope ?? BeatmapLeaderboardScope.Global,
                leaderboardManager.CurrentCriteria?.ExactMods
            );

            Debug.Assert(requestTaskSource == null || requestTaskSource.Task.IsCompleted);

            requestTaskSource = new TaskCompletionSource<LeaderboardScores>();

            globalScores.BindValueChanged(_ =>
            {
                if (globalScores.Value != null && leaderboardManager.CurrentCriteria?.Equals(criteria) == true)
                    requestTaskSource.TrySetResult(globalScores.Value);
            });

            Schedule(() => leaderboardManager.FetchWithCriteria(criteria, forceRefresh: true));

            var result = await requestTaskSource.Task.ConfigureAwait(false);

            if (result.FailState != null)
            {
                Logger.Log($"Failed to fetch scores (beatmap: {Score.BeatmapInfo}, ruleset: {Score.Ruleset}): {result.FailState}");
                return [];
            }

            var clonedScores = result.AllScores.Select(s => s.DeepClone()).ToArray();

            List<ScoreInfo> sortedScores = [];

            foreach (var clonedScore in clonedScores)
            {
                // ensure that we do not double up on the score being presented here.
                // additionally, ensure that the reference that ends up in `sortedScores` is the `Score` reference specifically.
                // this simplifies handling later.
                if (clonedScore.Equals(Score) || clonedScore.MatchesOnlineID(Score))
                {
                    // this is a precautionary guard that prevents `Score` from appearing multiple times in the list.
                    // that can occur in rare cases wherein two local scores have the same online ID but different replay contents
                    // (this is possible e.g. in cases of client-side vs server-side recorded replays, see https://github.com/ppy/osu-server-spectator/issues/193)
                    if (sortedScores.Contains(Score))
                        continue;

                    Score.Position = clonedScore.Position;
                    sortedScores.Add(Score);
                }
                else
                {
                    bool isOnlineLeaderboard = criteria.Scope != BeatmapLeaderboardScope.Local;
                    bool presentingLocalUserScore = Score.UserID == api.LocalUser.Value.OnlineID;
                    bool presentedLocalUserScoreIsBetter = presentingLocalUserScore && clonedScore.UserID == api.LocalUser.Value.OnlineID && clonedScore.TotalScore < Score.TotalScore;

                    if (isOnlineLeaderboard && presentedLocalUserScoreIsBetter)
                        continue;

                    sortedScores.Add(clonedScore);
                }
            }

            // if we haven't encountered a match for the presented score, we still need to attach it.
            // note that the above block ensuring that the `Score` reference makes it in here makes this valid to write in this way.
            if (!sortedScores.Contains(Score))
                sortedScores.Add(Score);

            sortedScores = sortedScores.OrderByTotalScore().ToList();

            int delta = 0;
            bool isPartialLeaderboard = result.IsPartial;

            for (int i = 0; i < sortedScores.Count; i++)
            {
                var sortedScore = sortedScores[i];

                // see `SoloGameplayLeaderboardProvider.sort()` for another place that does the same thing with slight deviations
                // if this code is changed, that code should probably be changed as well

                if (!isPartialLeaderboard)
                    sortedScore.Position = i + 1;
                else
                {
                    if (ReferenceEquals(sortedScore, Score) && sortedScore.Position == null)
                    {
                        int? previousScorePosition = i > 0 ? sortedScores[i - 1].Position : 0;
                        int? nextScorePosition = i < result.TopScores.Count - 1 ? sortedScores[i + 1].Position : null;

                        if (previousScorePosition != null && nextScorePosition != null && previousScorePosition + 1 == nextScorePosition)
                        {
                            sortedScore.Position = previousScorePosition + 1;
                            delta += 1;
                        }
                        else
                            sortedScore.Position = null;
                    }
                    else
                        sortedScore.Position += delta;
                }
            }

            // there's a non-zero chance that the `Score.Position` was mutated above,
            // but that is not actually coupled to `ScorePosition` of the relevant score panel in any way,
            // so ensure that the drawable panel also receives the updated position.
            // note that this is valid to do precisely because we ensured `Score` was in `sortedScores` earlier.
            // Reprise: the play's place is always its global one: on a Local, Friends or Country board (or one filtered by mods) the place in
            // that board isn't the play's rank, so it's asked of the global board instead.
            // A Relax or Autopilot play too: the board here isn't the one its place is on.
            if (criteria.Scope != BeatmapLeaderboardScope.Global || criteria.ExactMods != null || !Score.Ruleset.ForMods(Score.Mods).Equals(Score.Ruleset))
                Score.Position = await fetchGlobalRank().ConfigureAwait(false);

            ScorePanelList.GetPanelForScore(Score).ScorePosition.Value = Score.Position;

            StableCountryMapRank = await fetchCountryRank().ConfigureAwait(false);

            sortedScores.Remove(Score);
            return sortedScores.ToArray();
        }
    }
}
