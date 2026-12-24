// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Extensions;
using osu.Game.Online.API;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// A component which handles population of online IDs for beatmaps using a two part lookup procedure.
    /// </summary>
    public class BeatmapUpdaterMetadataLookup : IDisposable
    {
        private readonly IOnlineBeatmapMetadataSource apiMetadataSource;
        private readonly IOnlineBeatmapMetadataSource localCachedMetadataSource;

        public BeatmapUpdaterMetadataLookup(IAPIProvider api, LocalCachedBeatmapMetadataSource localMetadataCache)
            : this(new APIBeatmapMetadataSource(api), localMetadataCache)
        {
        }

        internal BeatmapUpdaterMetadataLookup(IOnlineBeatmapMetadataSource apiMetadataSource, IOnlineBeatmapMetadataSource localCachedMetadataSource)
        {
            this.apiMetadataSource = apiMetadataSource;
            this.localCachedMetadataSource = localCachedMetadataSource;
        }

        /// <summary>
        /// Queue an update for a beatmap set.
        /// </summary>
        /// <remarks>
        /// This may happen during initial import, or at a later stage in response to a user action or server event.
        /// </remarks>
        /// <param name="beatmapSet">The beatmap set to update. Updates will be applied directly (so a transaction should be started if this instance is managed).</param>
        /// <param name="preferOnlineFetch">Whether metadata from an online source should be preferred. If <c>true</c>, the local cache will be skipped to ensure the freshest data state possible.</param>
        /// <param name="lookups">What <see cref="Lookup"/> found for the set ahead of time, if it was used. Anything it doesn't cover is looked up now.</param>
        public void Update(BeatmapSetInfo beatmapSet, bool preferOnlineFetch, LookupResults? lookups = null)
        {
            lookups ??= Lookup(beatmapSet.Beatmaps.ToArray(), preferOnlineFetch);

            var lookupResults = new List<OnlineBeatmapMetadata?>();

            foreach (var beatmapInfo in beatmapSet.Beatmaps)
            {
                // note that these lookups DO NOT ACTUALLY FULLY GUARANTEE that the beatmap is what it claims it is,
                // i.e. the correctness of this lookup should be treated as APPROXIMATE AT WORST.
                // this is because the beatmap filename is used as a fallback in some scenarios where the MD5 of the beatmap may mismatch.
                // this is considered to be an acceptable casualty so that things can continue to work as expected for users in some rare scenarios
                // (stale beatmap files in beatmap packs, beatmap mirror desyncs).
                // however, all this means that other places such as score submission ARE EXPECTED TO VERIFY THE MD5 OF THE BEATMAP AGAINST THE ONLINE ONE EXPLICITLY AGAIN.
                //
                // additionally note that the online ID stored to the map is EXPLICITLY NOT USED because some users in a silly attempt to "fix" things for themselves on stable
                // would reuse online IDs of already submitted beatmaps, which means that information is pretty much expected to be bogus in a nonzero number of beatmapsets.
                if (!lookups.TryGet(beatmapInfo, out bool found, out var res))
                    found = tryLookup(beatmapInfo, preferOnlineFetch, out res);

                if (!found)
                {
                    Logger.Log(
                        $"g0v0 metadata lookup failed for {beatmapInfo.Metadata.Artist} - {beatmapInfo.Metadata.Title}; preserving existing online info.",
                        LoggingTarget.Runtime,
                        LogLevel.Verbose
                    );

                    // A lookup failure is not proof that the map does not exist.
                    // Preserve the existing online linkage so it can be retried later.
                    return;
                }

                if (res == null)
                {
                    Logger.Log(
                        $"g0v0 metadata returned no matching beatmap for {beatmapInfo.Metadata.Artist} - {beatmapInfo.Metadata.Title}; marking it as unknown while preserving its online ID.",
                        LoggingTarget.Runtime,
                        LogLevel.Verbose
                    );

                    // Keep the ID imported from the .osu file: the server may learn
                    // about this beatmap later, and a later lookup needs the ID.
                    beatmapInfo.ResetOnlineInfo(resetOnlineId: false);
                    lookupResults.Add(null);
                    continue;
                }

                lookupResults.Add(res);

                beatmapInfo.OnlineID = res.BeatmapID;
                beatmapInfo.OnlineMD5Hash = res.MD5Hash;
                beatmapInfo.LastOnlineUpdate = res.LastUpdated;

                Debug.Assert(beatmapInfo.BeatmapSet != null);
                beatmapInfo.BeatmapSet.OnlineID = res.BeatmapSetID;

                // Some metadata should only be applied if there's no local changes.
                if (beatmapInfo.MatchesOnlineVersion)
                {
                    beatmapInfo.Status = res.BeatmapStatus;
                    beatmapInfo.Metadata.Author.OnlineID = res.AuthorID;
                    beatmapInfo.Metadata.UserTags.Clear();
                    beatmapInfo.Metadata.UserTags.AddRange(res.UserTags);
                }
            }

            if (lookupResults.Any(r => r == null))
            {
                beatmapSet.Status = BeatmapOnlineStatus.None;
                beatmapSet.DateRanked = null;
                return;
            }

            if (beatmapSet.Beatmaps.All(b => b.MatchesOnlineVersion)
                && lookupResults.Select(r => r!.BeatmapSetID).Distinct().Count() == 1)
            {
                var representative = lookupResults.First()!;

                beatmapSet.Status = representative.BeatmapSetStatus ?? BeatmapOnlineStatus.None;
                beatmapSet.DateRanked = representative.DateRanked;
                beatmapSet.DateSubmitted = representative.DateSubmitted;

                if (beatmapSet.OnlineOffset != representative.OnlineOffset)
                {
                    beatmapSet.OnlineOffset = representative.OnlineOffset;

                    foreach (var beatmap in beatmapSet.Beatmaps)
                        beatmap.UserSettings.Offset = 0;
                }
            }
        }

        /// <summary>
        /// Reprise: look up the beatmaps of a set without changing them, for <see cref="Update"/> to apply (so that a transaction isn't held during web requests).
        /// One request covers the whole set where the online source can do that and has the same files.
        /// </summary>
        public LookupResults Lookup(IReadOnlyList<BeatmapInfo> beatmaps, bool preferOnlineFetch)
        {
            var results = new LookupResults();

            IReadOnlyDictionary<string, OnlineBeatmapMetadata>? batch = null;

            if (apiMetadataSource.Available && apiMetadataSource is IBatchOnlineBeatmapMetadataSource batchSource)
                batch = batchSource.LookupExactMatches(beatmaps);

            foreach (var beatmapInfo in beatmaps)
            {
                if (batch != null && batch.TryGetValue(beatmapInfo.MD5Hash, out var res))
                {
                    results.Add(beatmapInfo, true, res);
                    continue;
                }

                bool found = tryLookup(beatmapInfo, preferOnlineFetch, out res);
                results.Add(beatmapInfo, found, res);

                // Update() stops here too.
                if (!found)
                    break;
            }

            return results;
        }

        /// <summary>
        /// The outcome of <see cref="Lookup"/>.
        /// </summary>
        public class LookupResults
        {
            private readonly Dictionary<Guid, (int onlineID, string md5Hash, bool found, OnlineBeatmapMetadata? metadata)> results
                = new Dictionary<Guid, (int, string, bool, OnlineBeatmapMetadata?)>();

            internal void Add(BeatmapInfo beatmapInfo, bool found, OnlineBeatmapMetadata? metadata)
                => results[beatmapInfo.ID] = (beatmapInfo.OnlineID, beatmapInfo.MD5Hash, found, metadata);

            /// <returns>Whether the beatmap was looked up, as it is now (the import may have reset its online ID, or it may have been edited, since).</returns>
            internal bool TryGet(BeatmapInfo beatmapInfo, out bool found, out OnlineBeatmapMetadata? metadata)
            {
                found = false;
                metadata = null;

                if (!results.TryGetValue(beatmapInfo.ID, out var result) || result.md5Hash != beatmapInfo.MD5Hash)
                    return false;

                // A match by checksum doesn't depend on the online ID.
                if (result.onlineID != beatmapInfo.OnlineID && (result.metadata == null || result.metadata.MD5Hash != beatmapInfo.MD5Hash))
                    return false;

                found = result.found;
                metadata = result.metadata;
                return true;
            }
        }

        /// <summary>
        /// Attempts to retrieve the <see cref="OnlineBeatmapMetadata"/> for the given <paramref name="beatmapInfo"/>.
        /// </summary>
        /// <param name="beatmapInfo">The beatmap to perform the online lookup for.</param>
        /// <param name="preferOnlineFetch">Whether online sources should be preferred for the lookup.</param>
        /// <param name="result">The result of the lookup. Can be <see langword="null"/> if no matching beatmap was found (or the lookup failed).</param>
        /// <returns>
        /// <see langword="true"/> if any of the metadata sources were available and returned a valid <paramref name="result"/>.
        /// <see langword="false"/> if none of the metadata sources were available, or if there was insufficient data to return a valid <paramref name="result"/>.
        /// </returns>
        /// <remarks>
        /// There are two cases wherein this method will return <see langword="false"/>:
        /// <list type="bullet">
        /// <item>If neither the local cache or the API are available to query.</item>
        /// <item>If the API is not available to query, and a positive match was not made in the local cache.</item>
        /// </list>
        /// In either case, the online ID read from the .osu file will be preserved, which may not necessarily be what we want.
        /// TODO: reconsider this if/when a better flow for queueing online retrieval is implemented.
        /// </remarks>
        private bool tryLookup(BeatmapInfo beatmapInfo, bool preferOnlineFetch, out OnlineBeatmapMetadata? result)
        {
            // If the server API is available, it is authoritative.
            // Do not fall back to stale local osu! metadata when the server does not know the map.
            if (apiMetadataSource.Available)
            {
                if (apiMetadataSource.TryLookup(beatmapInfo, out result))
                    return true;

                result = null;
                return true;
            }

            if (localCachedMetadataSource.TryLookup(beatmapInfo, out result))
                return true;

            result = null;
            return false;
        }

        public void Dispose()
        {
            apiMetadataSource.Dispose();
            localCachedMetadataSource.Dispose();
        }
    }
}
