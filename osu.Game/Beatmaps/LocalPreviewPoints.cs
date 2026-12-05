// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Framework.Platform;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// Reprise: song previews started where the player chose, on this computer only. The maps' own preview points, their files and
    /// everything online are untouched (kept in a file of their own, per beatmap set).
    /// </summary>
    public class LocalPreviewPoints
    {
        private const string filename = @"preview-points.json";

        /// <summary>The game's (set when it starts), for <see cref="WorkingBeatmap.PrepareTrackForPreview"/>.</summary>
        public static LocalPreviewPoints? Current { get; set; }

        private readonly Storage storage;
        private readonly Dictionary<string, int> points;
        private readonly object sync = new object();

        public LocalPreviewPoints(Storage storage)
        {
            this.storage = storage;
            points = load();
        }

        /// <summary>The set's own preview point, in milliseconds of its song, if one is set here.</summary>
        public int? Get(IBeatmapSetInfo? set)
        {
            if (key(set) is not string k)
                return null;

            lock (sync)
                return points.TryGetValue(k, out int time) ? time : null;
        }

        public bool Has(IBeatmapSetInfo? set) => Get(set) != null;

        /// <summary>Previews of the set start at <paramref name="time"/> (milliseconds of its song).</summary>
        public void Set(IBeatmapSetInfo set, int time)
        {
            if (key(set) is not string k)
                return;

            lock (sync)
            {
                points[k] = Math.Max(0, time);
                save();
            }
        }

        /// <summary>Previews of the set start at the map's own preview point again.</summary>
        public void Reset(IBeatmapSetInfo set)
        {
            if (key(set) is not string k)
                return;

            lock (sync)
            {
                if (points.Remove(k))
                    save();
            }
        }

        // By the set's online id (it outlives updates and re-imports), else by this install's id of it.
        private static string? key(IBeatmapSetInfo? set)
        {
            if (set == null)
                return null;

            if (set.OnlineID > 0)
                return $@"online:{set.OnlineID}";

            return set is BeatmapSetInfo local && local.ID != Guid.Empty ? $@"local:{local.ID}" : null;
        }

        private Dictionary<string, int> load()
        {
            try
            {
                if (!storage.Exists(filename))
                    return new Dictionary<string, int>();

                using var stream = storage.GetStream(filename);
                using var reader = new StreamReader(stream);
                return JsonConvert.DeserializeObject<Dictionary<string, int>>(reader.ReadToEnd()) ?? new Dictionary<string, int>();
            }
            catch (Exception e)
            {
                Logger.Error(e, @"Couldn't read the custom preview points");
                return new Dictionary<string, int>();
            }
        }

        private void save()
        {
            try
            {
                using var stream = storage.CreateFileSafely(filename);
                using var writer = new StreamWriter(stream);
                writer.Write(JsonConvert.SerializeObject(points, Formatting.Indented));
            }
            catch (Exception e)
            {
                Logger.Error(e, @"Couldn't save the custom preview points");
            }
        }
    }
}
