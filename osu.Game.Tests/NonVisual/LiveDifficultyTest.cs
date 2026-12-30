// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;

namespace osu.Game.Tests.NonVisual
{
    /// <summary>
    /// The difficulty a play's pp counters go by (<see cref="LiveDifficulty"/>): a map's notes, 10 seconds apart, each worked out only when let through.
    /// </summary>
    [TestFixture]
    public class LiveDifficultyTest
    {
        private SteppedRuleset ruleset = null!;
        private GameplayState state = null!;
        private LiveDifficulty difficulty = null!;

        [SetUp]
        public void SetUp()
        {
            var beatmap = new Beatmap { HitObjects = Enumerable.Range(1, 10).Select(i => new HitCircle { StartTime = i * 10000 }).ToList<HitObject>() };

            ruleset = new SteppedRuleset();
            state = new GameplayState(beatmap, ruleset);
            difficulty = LiveDifficulty.For(state, null);
        }

        [TearDown]
        public void TearDown()
        {
            difficulty.Release();
            ruleset.LetThrough.Release(1000);
        }

        [Test]
        public void TestFirstNotesUsableBeforeTheRestIsWorkedOut()
        {
            Assert.That(difficulty.Started, Is.False);
            Assert.That(difficulty.At(10000, out bool exact), Is.Null);
            Assert.That(exact, Is.False);

            ruleset.LetThrough.Release(2);

            waitFor(() => difficulty.At(20000, out bool e) != null && e);
            Assert.That(difficulty.At(10000, out _)!.MaxCombo, Is.EqualTo(1));
            Assert.That(difficulty.At(20000, out _)!.MaxCombo, Is.EqualTo(2));
        }

        [Test]
        public void TestDifficultyFarBehindTheJudgedNoteNotGiven()
        {
            ruleset.LetThrough.Release(2);
            waitFor(() => difficulty.At(20000, out bool e) != null && e);

            Assert.That(difficulty.At(50000, out bool exact), Is.Null);
            Assert.That(exact, Is.False);
        }

        [Test]
        public void TestNotesAlreadyPlayedSkippedThenFilledIn()
        {
            // Joined at the seventh note, with the first being worked out.
            difficulty.At(70000, out _);
            ruleset.LetThrough.Release(2);

            waitFor(() => difficulty.At(70000, out bool e) != null && e);
            Assert.That(difficulty.At(70000, out _)!.MaxCombo, Is.EqualTo(7));

            // Everything, for a replay taken back.
            ruleset.LetThrough.Release(1000);
            waitFor(() => difficulty.At(30000, out bool e)?.MaxCombo == 3 && e);
        }

        [Test]
        public void TestWorkedOutOnlySoFarAheadOfThePlay()
        {
            // A note a second, for 1000 seconds.
            var beatmap = new Beatmap { HitObjects = Enumerable.Range(1, 1000).Select(i => new HitCircle { StartTime = i * 1000 }).ToList<HitObject>() };
            var longDifficulty = LiveDifficulty.For(new GameplayState(beatmap, new SteppedRuleset { WholeMapOnly = true }), null);

            try
            {
                // 200 notes ahead at least.
                waitFor(() => workedOut(200000));
                Thread.Sleep(300);
                Assert.That(workedOut(210000), Is.False);

                // On with the play, never past what's worked out.
                longDifficulty.At(150000, out _);
                waitFor(() => workedOut(350000));
                longDifficulty.At(300000, out _);
                waitFor(() => longDifficulty.At(300000, out bool e) != null && e);
                waitFor(() => workedOut(500000));
                Thread.Sleep(300);
                Assert.That(workedOut(510000), Is.False);
            }
            finally
            {
                longDifficulty.Release();
            }

            bool workedOut(double time) => longDifficulty.WorkedOutUntil >= time;
        }

        [Test]
        public void TestSharedUntilTheLastIsDone()
        {
            var other = LiveDifficulty.For(state, null);
            Assert.That(other, Is.SameAs(difficulty));

            other.Release();
            ruleset.LetThrough.Release(1);
            waitFor(() => difficulty.At(10000, out _) != null);

            difficulty.Release();
            difficulty = LiveDifficulty.For(state, null);
            Assert.That(difficulty, Is.Not.SameAs(other));
        }

        [Test]
        public void TestWholeMapDoesNotWaitForTheNotes()
        {
            ruleset.LetThrough.Release(1);
            waitFor(() => difficulty.Started);
            ruleset.WholeMapOnly = true;

            Assert.That(difficulty.WholeMap.Wait(10000), Is.True);
            Assert.That(difficulty.WholeMap.GetResultSafely().MaxCombo, Is.EqualTo(10));
            Assert.That(difficulty.At(100000, out _), Is.Null);
        }

        private static void waitFor(Func<bool> condition) => Assert.That(SpinWait.SpinUntil(condition, 10000), Is.True);

        private class SteppedRuleset : OsuRuleset
        {
            public readonly SemaphoreSlim LetThrough = new SemaphoreSlim(0);

            /// <summary>Whether the next calculations aren't held up.</summary>
            public bool WholeMapOnly;

            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => new Calculator(this, beatmap, !WholeMapOnly);

            private class Calculator : DifficultyCalculator
            {
                private readonly SteppedRuleset ruleset;
                private readonly bool stepped;

                public Calculator(SteppedRuleset ruleset, IWorkingBeatmap beatmap, bool stepped)
                    : base(ruleset.RulesetInfo, beatmap)
                {
                    this.ruleset = ruleset;
                    this.stepped = stepped;
                }

                protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
                {
                    if (stepped)
                        ruleset.LetThrough.Wait(20000);

                    return new DifficultyAttributes { MaxCombo = beatmap.HitObjects.Count };
                }

                protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods) => Enumerable.Empty<DifficultyHitObject>();

                protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods) => Array.Empty<Skill>();
            }
        }
    }
}
