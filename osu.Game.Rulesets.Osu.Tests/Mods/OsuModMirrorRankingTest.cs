// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    [TestFixture]
    public class OsuModMirrorRankingTest
    {
        [TestCase(OsuModMirror.MirrorType.Horizontal)]
        [TestCase(OsuModMirror.MirrorType.Vertical)]
        [TestCase(OsuModMirror.MirrorType.Both)]
        public void TestMirrorIsRanked(OsuModMirror.MirrorType type)
        {
            var mod = new OsuModMirror { Reflection = { Value = type } };
            Assert.That(mod.Ranked, Is.True);
            Assert.That(mod.ScoreMultiplier, Is.EqualTo(1));
        }
    }
}
