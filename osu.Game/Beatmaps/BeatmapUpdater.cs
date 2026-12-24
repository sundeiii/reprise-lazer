// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Beatmaps
{
    public class BeatmapUpdater : IBeatmapUpdater
    {
        private readonly IWorkingBeatmapCache workingBeatmapCache;

        private readonly BeatmapDifficultyCache difficultyCache;

        private readonly BeatmapUpdaterMetadataLookup metadataLookup;

        /// <summary>
        /// Outcomes of <see cref="Prepare"/> waiting for their <see cref="Process"/>. Keyed by reference; gone with the set if it's never processed.
        /// </summary>
        private readonly ConditionalWeakTable<BeatmapSetInfo, PreparedSet> preparedSets = new ConditionalWeakTable<BeatmapSetInfo, PreparedSet>();

        private const int update_queue_request_concurrency = 4;

        private readonly ThreadedTaskScheduler updateScheduler = new ThreadedTaskScheduler(update_queue_request_concurrency, nameof(BeatmapUpdaterMetadataLookup));

        public BeatmapUpdater(IWorkingBeatmapCache workingBeatmapCache, BeatmapDifficultyCache difficultyCache, IAPIProvider api, LocalCachedBeatmapMetadataSource localMetadataCache)
        {
            this.workingBeatmapCache = workingBeatmapCache;
            this.difficultyCache = difficultyCache;

            metadataLookup = new BeatmapUpdaterMetadataLookup(api, localMetadataCache);
        }

        public void Queue(Live<BeatmapSetInfo> beatmapSet, MetadataLookupScope lookupScope = MetadataLookupScope.LocalCacheFirst)
        {
            Logger.Log($"Queueing change for local beatmap {beatmapSet}");
            Task.Factory.StartNew(() => beatmapSet.PerformRead(b => Process(b, lookupScope)), CancellationToken.None, TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously,
                updateScheduler);
        }

        public void Prepare(BeatmapSetInfo beatmapSet, IReadOnlyDictionary<string, IBeatmap> decodedBeatmaps, MetadataLookupScope lookupScope)
        {
            var prepared = new PreparedSet { Metadata = lookupMetadata(beatmapSet.Beatmaps.ToArray(), lookupScope) };

            foreach (BeatmapInfo beatmap in beatmapSet.Beatmaps)
            {
                if (decodedBeatmaps.TryGetValue(beatmap.Hash, out var decoded))
                    prepared.Beatmaps[beatmap.ID] = calculate(beatmap, new FlatWorkingBeatmap(decoded));
            }

            preparedSets.AddOrUpdate(beatmapSet, prepared);
        }

        public void Process(BeatmapSetInfo beatmapSet, MetadataLookupScope lookupScope = MetadataLookupScope.LocalCacheFirst)
        {
            if (preparedSets.TryGetValue(beatmapSet, out var prepared))
                preparedSets.Remove(beatmapSet);
            else if (!beatmapSet.Realm!.IsInTransaction)
            {
                // Reprise: everything slow happens before the transaction, as other writes (some on the update thread) wait for it.
                prepared = prepareManaged(beatmapSet, lookupScope);
            }

            beatmapSet.Realm!.Write(_ =>
            {
                // The set may have been deleted while it was being prepared.
                if (!beatmapSet.IsValid)
                    return;

                // Before we use below, we want to invalidate.
                workingBeatmapCache.Invalidate(beatmapSet);

                if (lookupScope != MetadataLookupScope.None)
                    metadataLookup.Update(beatmapSet, lookupScope == MetadataLookupScope.OnlineFirst, prepared?.Metadata);

                foreach (BeatmapInfo beatmap in beatmapSet.Beatmaps)
                {
                    difficultyCache.Invalidate(beatmap, beatmap.Detach());

                    // What was prepared is only good for the same content (it may have been edited in the meantime).
                    if (prepared == null || !prepared.Beatmaps.TryGetValue(beatmap.ID, out var calculated) || calculated.Hash != beatmap.Hash)
                        calculated = calculate(beatmap, workingBeatmapCache.GetWorkingBeatmap(beatmap));

                    beatmap.StarRating = calculated.StarRating;
                    beatmap.UpdateStatisticsFromBeatmap(calculated.Beatmap);
                }

                // And invalidate again afterwards as re-fetching the most up-to-date database metadata will be required.
                workingBeatmapCache.Invalidate(beatmapSet);
            });
        }

        private PreparedSet prepareManaged(BeatmapSetInfo beatmapSet, MetadataLookupScope lookupScope)
        {
            workingBeatmapCache.Invalidate(beatmapSet);

            // Detached, as the lookups and calculations may take a while and use other threads.
            // One by one: a detached set comes without its files, which a detached beatmap needs to be found and has.
            var detached = beatmapSet.Beatmaps.AsEnumerable().Select(b => b.Detach()).ToArray();
            var prepared = new PreparedSet { Metadata = lookupMetadata(detached, lookupScope) };

            foreach (BeatmapInfo beatmap in detached)
                prepared.Beatmaps[beatmap.ID] = calculate(beatmap, workingBeatmapCache.GetWorkingBeatmap(beatmap));

            return prepared;
        }

        private BeatmapUpdaterMetadataLookup.LookupResults? lookupMetadata(IReadOnlyList<BeatmapInfo> beatmaps, MetadataLookupScope lookupScope)
            => lookupScope == MetadataLookupScope.None ? null : metadataLookup.Lookup(beatmaps, lookupScope == MetadataLookupScope.OnlineFirst);

        private static CalculatedBeatmap calculate(BeatmapInfo beatmap, IWorkingBeatmap working)
        {
            var calculator = beatmap.Ruleset.CreateInstance().CreateDifficultyCalculator(working);
            return new CalculatedBeatmap(beatmap.Hash, calculator.Calculate().StarRating, working.Beatmap);
        }

        private class PreparedSet
        {
            public BeatmapUpdaterMetadataLookup.LookupResults? Metadata { get; init; }

            public readonly Dictionary<Guid, CalculatedBeatmap> Beatmaps = new Dictionary<Guid, CalculatedBeatmap>();
        }

        private record CalculatedBeatmap(string Hash, double StarRating, IBeatmap Beatmap);

        public void ProcessObjectCounts(BeatmapInfo beatmapInfo, MetadataLookupScope lookupScope = MetadataLookupScope.LocalCacheFirst)
        {
            beatmapInfo.Realm!.Write(_ =>
            {
                // Before we use below, we want to invalidate.
                workingBeatmapCache.Invalidate(beatmapInfo);

                var working = workingBeatmapCache.GetWorkingBeatmap(beatmapInfo);
                var beatmap = working.Beatmap;

                beatmapInfo.EndTimeObjectCount = beatmap.HitObjects.Count(h => h is IHasDuration);
                beatmapInfo.TotalObjectCount = beatmap.HitObjects.Count;

                // And invalidate again afterwards as re-fetching the most up-to-date database metadata will be required.
                workingBeatmapCache.Invalidate(beatmapInfo);
            });
        }

        #region Implementation of IDisposable

        public void Dispose()
        {
            if (metadataLookup.IsNotNull())
                metadataLookup.Dispose();

            if (updateScheduler.IsNotNull())
                updateScheduler.Dispose();
        }

        #endregion
    }
}
