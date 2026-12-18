// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Skinning.Select;

namespace osu.Game.Tests.NonVisual
{
    /// <summary>
    /// Reprise: the stable leaderboard's Personal Best in ScoreV1 is placed by ScoreV1, not by the server's (lazer score) place.
    /// </summary>
    [TestFixture]
    public class StableLeaderboardPlaceTest
    {
        private static ScoreInfo play(int userId, long scoreV1, long lazerScore = 1_000_000) => new ScoreInfo
        {
            Ruleset = new OsuRuleset().RulesetInfo,
            User = new APIUser { Id = userId },
            LegacyTotalScore = scoreV1,
            TotalScore = lazerScore,
        };

        private static ScoreInfo[] board(params long[] scoreV1s) => scoreV1s.Select((v, i) => play(100 + i, v)).ToArray();

        [Test]
        public void AmongTheTop_ByItsScoreV1()
        {
            // The best lazer score, but third by ScoreV1.
            var best = play(1, 9_200_000, lazerScore: 2_000_000);
            Assert.That(LegacySongSelectLeaderboard.PlaceByScoreV1(board(9_400_000, 9_300_000, 9_100_000), best, 7705), Is.EqualTo(3));
        }

        [Test]
        public void ItsOwnRowInTheTop_NotCountedAgainstIt()
        {
            var best = play(1, 9_350_000);
            var top = board(9_400_000, 9_300_000).Append(play(1, 9_350_000)).ToArray();
            Assert.That(LegacySongSelectLeaderboard.PlaceByScoreV1(top, best, 7705), Is.EqualTo(2));
        }

        [Test]
        public void BelowTheTop_IsTheServers()
        {
            var best = play(1, 7_948_148);
            Assert.That(LegacySongSelectLeaderboard.PlaceByScoreV1(board(9_491_984, 9_225_100, 9_172_791), best, 7705), Is.Null);
        }

        [Test]
        public void BelowEveryone_WhenTheyAreAll()
        {
            var best = play(1, 7_948_148);
            Assert.That(LegacySongSelectLeaderboard.PlaceByScoreV1(board(9_491_984, 9_225_100, 9_172_791), best, 4), Is.EqualTo(4));
        }
    }
}
