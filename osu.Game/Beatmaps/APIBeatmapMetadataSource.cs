// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Logging;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// Performs online metadata lookups using the osu-web API.
    /// </summary>
    public class APIBeatmapMetadataSource : IBatchOnlineBeatmapMetadataSource
    {
        private readonly IAPIProvider api;

        public APIBeatmapMetadataSource(IAPIProvider api)
        {
            this.api = api;
        }

        public bool Available => api.State.Value == APIState.Online;

        public bool TryLookup(BeatmapInfo beatmapInfo, out OnlineBeatmapMetadata? onlineMetadata)
        {
            if (!Available)
            {
                onlineMetadata = null;
                return false;
            }

            Debug.Assert(beatmapInfo.BeatmapSet != null);

            var req = new GetBeatmapRequest(
                onlineId: beatmapInfo.OnlineID,
                md5Hash: beatmapInfo.MD5Hash,
                filename: beatmapInfo.Path
            );

            try
            {
                // intentionally blocking to limit web request concurrency
                api.Perform(req);

                if (req.CompletionState == APIRequestCompletionState.Failed)
                {
                    logForModel(beatmapInfo.BeatmapSet, $@"Online retrieval failed for {beatmapInfo}");
                    onlineMetadata = null;
                    return true;
                }

                var res = req.Response;

                if (res != null)
                {
                    logForModel(beatmapInfo.BeatmapSet, $@"Online retrieval mapped {beatmapInfo} to {res.OnlineBeatmapSetID} / {res.OnlineID}.");

                    onlineMetadata = createMetadata(res);
                    return true;
                }
            }
            catch (Exception e)
            {
                logForModel(beatmapInfo.BeatmapSet, $@"Online retrieval failed for {beatmapInfo} ({e.Message})");
                onlineMetadata = null;
                return false;
            }

            onlineMetadata = null;
            return false;
        }

        public IReadOnlyDictionary<string, OnlineBeatmapMetadata> LookupExactMatches(IReadOnlyList<BeatmapInfo> beatmaps)
        {
            var matches = new Dictionary<string, OnlineBeatmapMetadata>();
            var hashes = beatmaps.Select(b => b.MD5Hash).Where(h => !string.IsNullOrEmpty(h)).ToHashSet();

            foreach (int[] ids in beatmaps.Select(b => b.OnlineID).Where(id => id > 0).Distinct().Chunk(GetBeatmapsRequest.MAX_IDS_PER_REQUEST))
            {
                // A single beatmap is one request either way, and TryLookup() finds it by checksum or filename too.
                if (!Available || ids.Length < 2)
                    break;

                var req = new GetBeatmapsRequest(ids);

                try
                {
                    // intentionally blocking to limit web request concurrency
                    api.Perform(req);
                }
                catch (Exception e)
                {
                    Logger.Log($@"[{nameof(APIBeatmapMetadataSource)}] Batch retrieval failed ({e.Message})", LoggingTarget.Database);
                    break;
                }

                if (req.CompletionState == APIRequestCompletionState.Failed || req.Response?.Beatmaps == null)
                    break;

                foreach (var res in req.Response.Beatmaps)
                {
                    if (hashes.Contains(res.MD5Hash))
                        matches[res.MD5Hash] = createMetadata(res);
                }
            }

            if (matches.Count > 0)
                Logger.Log($@"[{nameof(APIBeatmapMetadataSource)}] Batch retrieval matched {matches.Count} of {beatmaps.Count} beatmaps.", LoggingTarget.Database);

            return matches;
        }

        private static OnlineBeatmapMetadata createMetadata(APIBeatmap res) => new OnlineBeatmapMetadata
        {
            BeatmapID = res.OnlineID,
            BeatmapSetID = res.OnlineBeatmapSetID,
            AuthorID = res.AuthorID,
            BeatmapStatus = res.Status,
            BeatmapSetStatus = res.BeatmapSet?.Status,
            DateRanked = res.BeatmapSet?.Ranked,
            DateSubmitted = res.BeatmapSet?.Submitted,
            MD5Hash = res.MD5Hash,
            LastUpdated = res.LastUpdated,
            OnlineOffset = res.BeatmapSet?.OnlineOffset ?? 0,
            // Tags are not populated because the response does not contain tag data.
            // TODO: consider web change to include the tag data? or a second web request for the set to retrieve tags?
        };

        private void logForModel(BeatmapSetInfo set, string message) =>
            RealmArchiveModelImporter<BeatmapSetInfo>.LogForModel(set, $@"[{nameof(APIBeatmapMetadataSource)}] {message}");

        public void Dispose()
        {
        }
    }
}
