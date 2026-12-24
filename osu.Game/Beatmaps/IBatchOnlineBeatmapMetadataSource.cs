// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// Reprise: a source of <see cref="OnlineBeatmapMetadata"/> which can look up several beatmaps at once.
    /// </summary>
    public interface IBatchOnlineBeatmapMetadataSource : IOnlineBeatmapMetadataSource
    {
        /// <summary>
        /// Looks up beatmaps by their online IDs, returning only those whose online version is the very same file.
        /// The rest (outdated, without an ID, or because the request failed) are left for <see cref="IOnlineBeatmapMetadataSource.TryLookup"/>.
        /// </summary>
        /// <returns>The matches by <see cref="BeatmapInfo.MD5Hash"/>.</returns>
        IReadOnlyDictionary<string, OnlineBeatmapMetadata> LookupExactMatches(IReadOnlyList<BeatmapInfo> beatmaps);
    }
}
