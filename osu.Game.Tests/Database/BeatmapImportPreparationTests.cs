// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Database
{
    /// <summary>
    /// Reprise: an import's online lookups and star ratings happen before its transaction, with one request for the whole set.
    /// </summary>
    [TestFixture]
    public class BeatmapImportPreparationTests : RealmTest
    {
        private int batchRequests;
        private int singleRequests;

        [SetUp]
        public void SetUp()
        {
            batchRequests = 0;
            singleRequests = 0;
        }

        [Test]
        public void TestDatabaseNotLockedDuringLookup()
        {
            RunTestWithRealmAsync(async (realm, storage) =>
            {
                using var rulesets = new RealmRulesetStore(realm, storage);

                bool couldWrite = true;
                var importer = createImporter(realm, storage, prepare: true, _ => couldWrite &= Task.Run(() => realm.Write(_ => { })).Wait(TimeSpan.FromSeconds(5)));

                var set = await import(importer);

                Assert.That(couldWrite, Is.True, "another write had to wait for a web request");
                Assert.That(batchRequests, Is.EqualTo(1));
                Assert.That(singleRequests, Is.Zero);

                set.PerformRead(s =>
                {
                    Assert.That(s.Status, Is.EqualTo(BeatmapOnlineStatus.Ranked));
                    Assert.That(s.OnlineID, Is.EqualTo(241526));
                    Assert.That(s.Beatmaps.Select(b => b.Status), Is.All.EqualTo(BeatmapOnlineStatus.Ranked));
                    Assert.That(s.Beatmaps.Select(b => b.StarRating), Is.All.GreaterThan(0));
                });
            });
        }

        [Test]
        public void TestSameOutcomeAsWithoutPreparation()
        {
            List<string> prepared = null!;
            List<string> unprepared = null!;

            RunTestWithRealmAsync(async (realm, storage) =>
            {
                using var rulesets = new RealmRulesetStore(realm, storage);
                prepared = describe(await import(createImporter(realm, storage, prepare: true)));
            });
            RunTestWithRealmAsync(async (realm, storage) =>
            {
                using var rulesets = new RealmRulesetStore(realm, storage);
                unprepared = describe(await import(createImporter(realm, storage, prepare: false)));
            });

            Assert.That(prepared, Has.Count.GreaterThan(1));
            Assert.That(prepared, Is.EqualTo(unprepared));
        }

        [Test]
        public void TestBeatmapsMissingFromBatchLookedUpAlone()
        {
            RunTestWithRealmAsync(async (realm, storage) =>
            {
                using var rulesets = new RealmRulesetStore(realm, storage);

                var set = await import(createImporter(realm, storage, prepare: true, changeBatch: beatmaps =>
                {
                    beatmaps.RemoveAt(0);
                    beatmaps[0].Checksum = "outdated";
                }));

                Assert.That(batchRequests, Is.EqualTo(1));
                Assert.That(singleRequests, Is.EqualTo(2));
                set.PerformRead(s => Assert.That(s.Beatmaps.Select(b => b.Status), Is.All.EqualTo(BeatmapOnlineStatus.Ranked)));
            });
        }

        [Test]
        public void TestExistingSetNotLookedUpAgain()
        {
            RunTestWithRealmAsync(async (realm, storage) =>
            {
                using var rulesets = new RealmRulesetStore(realm, storage);
                var importer = createImporter(realm, storage, prepare: true);

                var first = await import(importer);
                var second = await import(importer);

                Assert.That(second.ID, Is.EqualTo(first.ID));
                Assert.That(batchRequests, Is.EqualTo(1));
                Assert.That(singleRequests, Is.Zero);
            });
        }

        [Test]
        public void TestProcessingImportedSetDoesNotLockDatabase()
        {
            RunTestWithRealmAsync(async (realm, storage) =>
            {
                using var rulesets = new RealmRulesetStore(realm, storage);

                bool couldWrite = true;
                BeatmapUpdater updater = null!;
                var importer = createImporter(realm, storage, prepare: true, _ => couldWrite &= Task.Run(() => realm.Write(_ => { })).Wait(TimeSpan.FromSeconds(5)), created: u => updater = u);

                var set = await import(importer);
                var before = describe(set);

                await Task.Run(() => set.PerformRead(s => updater.Process(s, MetadataLookupScope.OnlineFirst)));

                Assert.That(couldWrite, Is.True);
                Assert.That(batchRequests, Is.EqualTo(2));
                realm.Run(r => r.Refresh());
                Assert.That(describe(set), Is.EqualTo(before));
            });
        }

        private static async Task<Live<BeatmapSetInfo>> import(BeatmapImporter importer)
        {
            var set = await Task.Run(() => importer.Import(new ImportTask(TestResources.GetTestBeatmapStream(), "renatus.osz")));
            Assert.That(set, Is.Not.Null);
            return set!;
        }

        private static List<string> describe(Live<BeatmapSetInfo> set) => set.PerformRead(s => s.Beatmaps.AsEnumerable().Select(b =>
            $"{b.DifficultyName} {b.OnlineID} {b.MD5Hash} {b.OnlineMD5Hash} {b.StarRating:R} {b.Length:R} {b.BPM:R} {b.TotalObjectCount} {b.EndTimeObjectCount} {b.Status} "
            + $"{b.Metadata.Author.OnlineID} {b.LastOnlineUpdate} {s.OnlineID} {s.Status} {s.DateRanked} {s.DateSubmitted}").Order().ToList());

        private BeatmapImporter createImporter(RealmAccess realm, Storage storage, bool prepare, Action<APIRequest>? onRequest = null, Action<List<APIBeatmap>>? changeBatch = null,
                                               Action<BeatmapUpdater>? created = null)
        {
            var online = getOnlineBeatmaps();

            var api = new DummyAPIAccess
            {
                HandleRequest = request =>
                {
                    onRequest?.Invoke(request);

                    switch (request)
                    {
                        case GetBeatmapsRequest batch:
                            Interlocked.Increment(ref batchRequests);
                            var beatmaps = online.Where(b => batch.BeatmapIds.Contains(b.OnlineID)).Select(clone).ToList();
                            changeBatch?.Invoke(beatmaps);
                            batch.TriggerSuccess(new GetBeatmapsResponse { Beatmaps = beatmaps });
                            return true;

                        case GetBeatmapRequest single:
                            Interlocked.Increment(ref singleRequests);
                            single.TriggerSuccess(clone(online.Single(b => b.MD5Hash == single.MD5Hash)));
                            return true;
                    }

                    return false;
                }
            };

            var cache = new WorkingBeatmapCache(null!, null!, null!, new RealmFileStore(realm, storage).Store, new FlatWorkingBeatmap(new Beatmap()), null, realm);
            var updater = new BeatmapUpdater(cache, new BeatmapDifficultyCache(), api, new LocalCachedBeatmapMetadataSource(storage));
            created?.Invoke(updater);

            return new BeatmapImporter(storage, realm)
            {
                PrepareBeatmap = prepare ? updater.Prepare : null,
                ProcessBeatmap = updater.Process,
            };
        }

        private static APIBeatmap clone(APIBeatmap b) => new APIBeatmap
        {
            OnlineID = b.OnlineID,
            OnlineBeatmapSetID = b.OnlineBeatmapSetID,
            Checksum = b.Checksum,
            AuthorID = b.AuthorID,
            Status = b.Status,
            LastUpdated = b.LastUpdated,
            BeatmapSet = b.BeatmapSet,
        };

        /// <summary>
        /// The test set as the server would have it.
        /// </summary>
        private static List<APIBeatmap> getOnlineBeatmaps()
        {
            using var reader = new osu.Game.IO.Archives.ZipArchiveReader(TestResources.GetTestBeatmapStream());

            var date = new DateTimeOffset(2015, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var set = new APIBeatmapSet { OnlineID = 241526, Status = BeatmapOnlineStatus.Ranked, Ranked = date, Submitted = date };

            var beatmaps = new List<APIBeatmap>();

            foreach (string file in reader.Filenames.Where(f => f.EndsWith(".osu", StringComparison.Ordinal)))
            {
                using var stream = new System.IO.MemoryStream();
                using (var source = reader.GetStream(file))
                    source.CopyTo(stream);

                string text = System.Text.Encoding.UTF8.GetString(stream.ToArray());
                string id = text.Split('\n').Single(l => l.StartsWith("BeatmapID:", StringComparison.Ordinal)).Split(':')[1].Trim();

                beatmaps.Add(new APIBeatmap
                {
                    OnlineID = int.Parse(id),
                    OnlineBeatmapSetID = set.OnlineID,
                    Checksum = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(stream.ToArray())),
                    AuthorID = 1541390,
                    Status = BeatmapOnlineStatus.Ranked,
                    LastUpdated = date,
                    BeatmapSet = set,
                });
            }

            Debug.Assert(beatmaps.Count > 1);
            return beatmaps;
        }
    }
}
