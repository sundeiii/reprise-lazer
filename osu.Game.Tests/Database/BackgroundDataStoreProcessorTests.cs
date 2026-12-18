// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.IO;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Mods;
using osu.Game.IO.Archives;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Screens.Play;
using osu.Game.Tests.Beatmaps.IO;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Database
{
    [HeadlessTest]
    public partial class BackgroundDataStoreProcessorTests : OsuTestScene, ILocalUserPlayInfo
    {
        public IBindable<LocalUserPlayingState> PlayingState => isPlaying;

        private readonly Bindable<LocalUserPlayingState> isPlaying = new Bindable<LocalUserPlayingState>();

        private BeatmapSetInfo importedSet = null!;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase osu)
        {
            importedSet = BeatmapImportHelper.LoadQuickOszIntoOsu(osu).GetResultSafely();
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("Set not playing", () => isPlaying.Value = LocalUserPlayingState.NotPlaying);
        }

        [Test]
        public void TestDifficultyProcessing()
        {
            AddAssert("Difficulty is initially set", () =>
            {
                return Realm.Run(r =>
                {
                    var beatmapSetInfo = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                    return beatmapSetInfo.Beatmaps.All(b => b.StarRating > 0);
                });
            });

            AddStep("Reset difficulty", () =>
            {
                Realm.Write(r =>
                {
                    var beatmapSetInfo = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                    foreach (var b in beatmapSetInfo.Beatmaps)
                        b.StarRating = -1;
                });
            });

            TestBackgroundDataStoreProcessor processor = null!;
            AddStep("Run background processor", () => Add(processor = new TestBackgroundDataStoreProcessor()));
            AddUntilStep("Wait for completion", () => processor.Completed);

            AddAssert("Difficulties repopulated", () =>
            {
                return Realm.Run(r =>
                {
                    var beatmapSetInfo = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                    return beatmapSetInfo.Beatmaps.All(b => b.StarRating > 0);
                });
            });
        }

        [Test]
        public void TestDifficultyProcessingWhilePlaying()
        {
            AddAssert("Difficulty is initially set", () =>
            {
                return Realm.Run(r =>
                {
                    var beatmapSetInfo = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                    return beatmapSetInfo.Beatmaps.All(b => b.StarRating > 0);
                });
            });

            AddStep("Set playing", () => isPlaying.Value = LocalUserPlayingState.Playing);

            AddStep("Reset difficulty", () =>
            {
                Realm.Write(r =>
                {
                    var beatmapSetInfo = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                    foreach (var b in beatmapSetInfo.Beatmaps)
                        b.StarRating = -1;
                });
            });

            TestBackgroundDataStoreProcessor processor = null!;
            AddStep("Run background processor", () => Add(processor = new TestBackgroundDataStoreProcessor()));

            AddWaitStep("wait some", 500);
            AddAssert("Difficulty still not populated", () =>
            {
                return Realm.Run(r =>
                {
                    var beatmapSetInfo = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                    return beatmapSetInfo.Beatmaps.All(b => b.StarRating == -1);
                });
            });

            AddStep("Set not playing", () => isPlaying.Value = LocalUserPlayingState.NotPlaying);
            AddUntilStep("Wait for completion", () => processor.Completed);

            AddAssert("Difficulties repopulated", () =>
            {
                return Realm.Run(r =>
                {
                    var beatmapSetInfo = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                    return beatmapSetInfo.Beatmaps.All(b => b.StarRating > 0);
                });
            });
        }

        [TestCase(30000001)]
        [TestCase(30000002)]
        [TestCase(30000003)]
        [TestCase(30000004)]
        [TestCase(30000005)]
        public void TestScoreUpgradeSuccess(int scoreVersion)
        {
            ScoreInfo scoreInfo = null!;

            AddStep("Add score which requires upgrade (and has beatmap)", () =>
            {
                Realm.Write(r =>
                {
                    r.Add(scoreInfo = new ScoreInfo(ruleset: r.All<RulesetInfo>().First(), beatmap: r.All<BeatmapInfo>().First())
                    {
                        TotalScoreVersion = scoreVersion,
                        LegacyTotalScore = 123456,
                        IsLegacyScore = true,
                    });
                });
            });

            TestBackgroundDataStoreProcessor processor = null!;
            AddStep("Run background processor", () => Add(processor = new TestBackgroundDataStoreProcessor()));
            AddUntilStep("Wait for completion", () => processor.Completed);

            AddAssert("Score version upgraded", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.TotalScoreVersion), () => Is.EqualTo(LegacyScoreEncoder.LATEST_VERSION));
            AddAssert("Score not marked as failed", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.BackgroundReprocessingFailed), () => Is.False);
        }

        [TestCase(30000002)]
        [TestCase(30000013)]
        public void TestScoreUpgradeFailed(int scoreVersion)
        {
            ScoreInfo scoreInfo = null!;

            AddStep("Add score which requires upgrade (but has no beatmap)", () =>
            {
                Realm.Write(r =>
                {
                    r.Add(scoreInfo = new ScoreInfo(ruleset: r.All<RulesetInfo>().First(), beatmap: new BeatmapInfo
                    {
                        BeatmapSet = new BeatmapSetInfo(),
                        Ruleset = r.All<RulesetInfo>().First(),
                    })
                    {
                        TotalScoreVersion = scoreVersion,
                        IsLegacyScore = true,
                    });
                });
            });

            TestBackgroundDataStoreProcessor processor = null!;
            AddStep("Run background processor", () => Add(processor = new TestBackgroundDataStoreProcessor()));
            AddUntilStep("Wait for completion", () => processor.Completed);

            AddAssert("Score marked as failed", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.BackgroundReprocessingFailed), () => Is.True);
            AddAssert("Score version not upgraded", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.TotalScoreVersion), () => Is.EqualTo(scoreVersion));
        }

        [Test]
        [FlakyTest]
        public void TestCustomRulesetScoreNotSubjectToUpgrades([Values] bool available)
        {
            RulesetInfo rulesetInfo = null!;
            ScoreInfo scoreInfo = null!;
            TestBackgroundDataStoreProcessor processor = null!;

            AddStep("Add unavailable ruleset", () => Realm.Write(r => r.Add(rulesetInfo = new RulesetInfo
            {
                ShortName = Guid.NewGuid().ToString(),
                Available = available
            })));

            AddStep("Add score for unavailable ruleset", () => Realm.Write(r => r.Add(scoreInfo = new ScoreInfo(
                ruleset: rulesetInfo,
                beatmap: r.All<BeatmapInfo>().First())
            {
                TotalScoreVersion = 30000001
            })));

            AddStep("Run background processor", () => Add(processor = new TestBackgroundDataStoreProcessor()));
            AddUntilStep("Wait for completion", () => processor.Completed);

            AddAssert("Score not marked as failed", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.BackgroundReprocessingFailed), () => Is.False);
            AddAssert("Score version not upgraded", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.TotalScoreVersion), () => Is.EqualTo(30000001));
        }

        [Test]
        public void TestModMultiplierUpgrade()
        {
            ScoreInfo scoreInfo = null!;

            AddStep("Add score which requires upgrade (and has beatmap)", () =>
            {
                Realm.Write(r =>
                {
                    r.Add(scoreInfo = new ScoreInfo(ruleset: r.All<RulesetInfo>().First(), beatmap: r.All<BeatmapInfo>().First())
                    {
                        TotalScoreVersion = 30000016,
                        TotalScore = 1_040_000,
                        TotalScoreWithoutMods = 1_000_000,
                        Mods = [new OsuModDoubleTime { SpeedChange = { Value = 1.25 } }]
                    });
                });
            });

            TestBackgroundDataStoreProcessor processor = null!;
            AddStep("Run background processor", () => Add(processor = new TestBackgroundDataStoreProcessor()));
            AddUntilStep("Wait for completion", () => processor.Completed);

            AddAssert("Score version upgraded", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.TotalScoreVersion), () => Is.EqualTo(LegacyScoreEncoder.LATEST_VERSION));
            AddAssert("Total score corrected", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.TotalScore), () => Is.EqualTo(1_082_000));
            AddAssert("Score not marked as failed", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.BackgroundReprocessingFailed), () => Is.False);
        }

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        // Reprise: an old local lazer play (its ScoreV1 not kept) gets an estimated one, but only while ScoreV1 is the scoring shown.
        [Test]
        public void TestOldLocalPlaysGetAScoreV1InScoreV1Only()
        {
            ScoreInfo scoreInfo = null!;
            TestStableScoreV1Backfill backfill = null!;

            AddStep("standardised", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised));
            AddStep("an old lazer play", () => Realm.Write(r =>
            {
                var beatmap = r.All<BeatmapInfo>().AsEnumerable().First(b => b.Ruleset.OnlineID == 0 && b.BeatmapSet!.ID == importedSet.ID);
                r.Add(scoreInfo = new ScoreInfo(ruleset: beatmap.Ruleset, beatmap: beatmap)
                {
                    Accuracy = 0.98,
                    MaxCombo = 100,
                    // As a stored play keeps them.
                    StatisticsJson = JsonConvert.SerializeObject(new Dictionary<HitResult, int> { [HitResult.Great] = 90, [HitResult.Ok] = 5, [HitResult.Miss] = 1 }),
                    MaximumStatisticsJson = JsonConvert.SerializeObject(new Dictionary<HitResult, int> { [HitResult.Great] = 96 }),
                });
            }));

            AddStep("the backfill", () => Add(backfill = new TestStableScoreV1Backfill()));
            AddWaitStep("a while", 5);
            AddAssert("not in standardised", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.LegacyTotalScore == null));

            AddStep("ScoreV1", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.ScoreV1));
            AddUntilStep("estimated", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.LegacyTotalScore > 0));
            AddAssert("still a lazer play", () => Realm.Run(r => r.Find<ScoreInfo>(scoreInfo.ID)!.IsLegacyScore), () => Is.False);
            AddStep("standardised again", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised));
            AddStep("remove the backfill", () => Remove(backfill, true));
        }

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        // Reprise: v2026.1218.2's estimates gave Relax plays no combo score; those are redone once, a Relax play's own ScoreV1 stays.
        [Test]
        public void TestFirstRelaxEstimatesAreRedone()
        {
            ScoreInfo wrong = null!, own = null!;
            long first = 0;

            AddStep("standardised, not redone yet", () =>
            {
                config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised);
                config.SetValue(OsuSetting.StableScoreV1RelaxRedone, false);
            });
            AddStep("two old Relax plays", () => Realm.Write(r =>
            {
                var beatmap = r.All<BeatmapInfo>().AsEnumerable().First(b => b.Ruleset.OnlineID == 0 && b.BeatmapSet!.ID == importedSet.ID);

                ScoreInfo relaxPlay() => new ScoreInfo(ruleset: beatmap.Ruleset, beatmap: beatmap)
                {
                    Accuracy = 0.98,
                    MaxCombo = 100,
                    ModsJson = JsonConvert.SerializeObject(new[] { new APIMod(new OsuModRelax()) }),
                    StatisticsJson = JsonConvert.SerializeObject(new Dictionary<HitResult, int> { [HitResult.Great] = 90, [HitResult.Ok] = 5, [HitResult.Miss] = 1 }),
                    MaximumStatisticsJson = JsonConvert.SerializeObject(new Dictionary<HitResult, int> { [HitResult.Great] = 96 }),
                };

                wrong = relaxPlay();
                first = wrong.Ruleset.CreateInstance().GetStableScoreV1Estimate(wrong, beatmapManager.GetWorkingBeatmap(beatmap.Detach()), relaxWithoutCombo: true)!.Value;
                wrong.LegacyTotalScore = first;
                r.Add(wrong);

                own = relaxPlay();
                own.LegacyTotalScore = 4_321_000;
                r.Add(own);
            }));

            AddStep("ScoreV1", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.ScoreV1));
            AddStep("the backfill", () => Add(new TestStableScoreV1Backfill()));
            AddUntilStep("redone", () => config.Get<bool>(OsuSetting.StableScoreV1RelaxRedone));
            AddAssert("the first estimate is replaced, higher", () => Realm.Run(r => r.Find<ScoreInfo>(wrong.ID)!.LegacyTotalScore > first));
            AddAssert("its own stays", () => Realm.Run(r => r.Find<ScoreInfo>(own.ID)!.LegacyTotalScore == 4_321_000));
            AddStep("standardised again", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised));
        }

        [Resolved]
        private ScoreManager scoreManager { get; set; } = null!;

        // Reprise: the settings' replay scan gives a stored play its ScoreV1 from its replay file.
        [Test]
        public void TestReplayScanKeepsTheReplaysScoreV1()
        {
            Guid id = Guid.Empty;
            StableScoreV1ReplayScan scan = null!;
            Task scanned = null!;

            AddStep("a stored play with a replay", () =>
            {
                var beatmap = Realm.Run(r => r.All<BeatmapInfo>().AsEnumerable().First(b => b.Ruleset.OnlineID == 0 && b.BeatmapSet!.ID == importedSet.ID).Detach());
                var working = beatmapManager.GetWorkingBeatmap(beatmap);
                var playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, Array.Empty<Mod>());

                var score = new OsuRuleset().GetAutoplayMod().CreateScoreFromReplayData(playable, Array.Empty<Mod>());
                score.ScoreInfo.Mods = Array.Empty<Mod>();
                score.ScoreInfo.BeatmapInfo = beatmap;
                score.ScoreInfo.BeatmapHash = beatmap.Hash;
                score.ScoreInfo.Ruleset = new OsuRuleset().RulesetInfo;
                score.ScoreInfo.LegacyTotalScore = 1234;

                using (var stream = new MemoryStream())
                {
                    new LegacyScoreEncoder(score, playable).Encode(stream);
                    id = scoreManager.Import(score.ScoreInfo.DeepClone(), new ByteArrayArchiveReader(stream.ToArray(), "replay.osr"))!.ID;
                }
            });

            AddStep("scan", () =>
            {
                Add(scan = new StableScoreV1ReplayScan());
                scanned = scan.Start();
            });
            AddUntilStep("scanned", () => scanned.IsCompleted);
            AddAssert("its replay's ScoreV1", () => Realm.Run(r => r.Find<ScoreInfo>(id)!.LegacyTotalScore > 1234));
            AddStep("remove the scan", () => Remove(scan, true));
        }

        public partial class TestStableScoreV1Backfill : StableScoreV1Backfill
        {
            protected override bool SkipProcessing => false;
        }

        public partial class TestBackgroundDataStoreProcessor : BackgroundDataStoreProcessor
        {
            protected override int TimeToSleepDuringGameplay => 10;

            protected override bool SkipProcessing => false;

            public bool Completed => ProcessingTask.IsCompleted;
        }
    }
}
