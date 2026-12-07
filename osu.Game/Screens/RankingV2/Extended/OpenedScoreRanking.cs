// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Screens.RankingV2.Extended
{
    /// <summary>
    /// Reprise: what Overall Ranking shows for a score opened later (not just set, so no change to the player's rank is coming):
    /// its place on the beatmap's leaderboard and its pp. Either is null when it has none.
    /// </summary>
    public record OpenedScoreRanking(int? Position, double? PP);
}
