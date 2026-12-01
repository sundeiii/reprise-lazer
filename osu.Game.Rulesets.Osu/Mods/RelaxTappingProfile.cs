// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Reprise: how a real player taps, measured from their replays (Tools/relax-tapping/analyse.py), for <see cref="OsuModRelax"/>
    /// to press keys the way they do: which key a note gets (alternating or not, by the gap before it), how long it's held, how early
    /// or late it's hit, and how long after a slider's end the key is let go. Every measure is in real milliseconds, by its percentiles (the ends trimmed to the 0.5th and 99.5th).
    /// </summary>
    public class RelaxTappingProfile
    {
        /// <summary>A note this long or more after the one before starts afresh (the first key the player tends to use).</summary>
        public const double BREAK_GAP = 1000;

        private const string resource_prefix = "osu.Game.Rulesets.Osu.Resources.RelaxTapping.";

        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>Their osu! account (for their avatar).</summary>
        [JsonProperty("userId")]
        public int? UserId { get; set; }

        /// <summary>Their country (two letters, for their flag).</summary>
        [JsonProperty("country")]
        public string? Country { get; set; }

        [JsonProperty("replays")]
        public int Replays { get; set; }

        [JsonProperty("notes")]
        public int Notes { get; set; }

        /// <summary>
        /// How they tap, in a few words, from how often they alternate overall and on jumps (notes over 140ms apart): "full alternate",
        /// "alternates", "mixed", "single-taps jumps" or "single-tapper".
        /// </summary>
        public string Style
        {
            get
            {
                double overall = Summary?.Alternate ?? 0.5;
                var jumps = Buckets.Where(b => b.MaxGap == null || b.MaxGap > 140).ToArray();
                int jumpNotes = jumps.Sum(b => b.Notes);
                double onJumps = jumpNotes > 0 ? jumps.Sum(b => b.Alternate * b.Notes) / jumpNotes : overall;

                if (overall >= 0.9)
                    return "full alternate";
                if (onJumps < 0.2)
                    return overall < 0.6 ? "single-tapper" : "single-taps jumps";
                if (onJumps >= 0.4 && overall >= 0.7)
                    return "alternates";

                return "mixed";
            }
        }

        [JsonProperty("firstKeyLeft")]
        public double FirstKeyLeft { get; set; } = 0.5;

        [JsonProperty("buckets")]
        public Bucket[] Buckets { get; set; } = Array.Empty<Bucket>();

        [JsonProperty("summary")]
        public ProfileSummary? Summary { get; set; }

        public class ProfileSummary
        {
            [JsonProperty("unstableRate")]
            public double UnstableRate { get; set; }

            [JsonProperty("alternate")]
            public double Alternate { get; set; }
        }

        [JsonProperty("sliderRelease")]
        public double[]? SliderRelease { get; set; }

        /// <summary>
        /// Reprise: how this player's cursor moves onto a circle, measured from their replays (Tools/relax-tapping/analyse_aim.py),
        /// for the companion's aim correction to glide like them instead of a maths ease that dead-stops on every note. Null for a
        /// profile measured before aim was added.
        /// </summary>
        [JsonProperty("aim")]
        public AimMovement? Aim { get; set; }

        public class AimMovement
        {
            /// <summary>
            /// Their normalized closing curve: the fraction of the start distance covered at each point through the approach
            /// (evenly spaced in time, 0 at the start, 1 at the hit). This is the velocity-profile shape, and it is rate-invariant.
            /// </summary>
            [JsonProperty("curve")]
            public double[]? Curve { get; set; }

            /// <summary>How long their approach takes (real milliseconds), by how far out it started.</summary>
            [JsonProperty("approach")]
            public ApproachBucket[] Approach { get; set; } = Array.Empty<ApproachBucket>();

            public class ApproachBucket
            {
                /// <summary>The farthest start distance (osu! px) this covers; null for any farther.</summary>
                [JsonProperty("maxDist")]
                public double? MaxDist { get; set; }

                [JsonProperty("ms")]
                public double? Ms { get; set; }
            }

            /// <summary>Their closing fraction at normalized progress <paramref name="progress"/> (0..1); a smoothstep without a measured curve.</summary>
            public double Closing(double progress)
            {
                progress = Math.Clamp(progress, 0, 1);

                if (Curve == null || Curve.Length < 2)
                    return progress * progress * (3 - 2 * progress);

                double position = progress * (Curve.Length - 1);
                int lower = (int)Math.Floor(position);
                int upper = Math.Min(lower + 1, Curve.Length - 1);
                return Curve[lower] + (Curve[upper] - Curve[lower]) * (position - lower);
            }

            /// <summary>Their approach duration (real milliseconds) for a pull starting <paramref name="distance"/> osu! px out; null without a measure.</summary>
            public double? ApproachMs(double distance)
            {
                foreach (var bucket in Approach)
                {
                    if (bucket.MaxDist == null || distance < bucket.MaxDist)
                        return bucket.Ms;
                }

                return Approach.Length > 0 ? Approach[^1].Ms : null;
            }
        }

        public class Bucket
        {
            /// <summary>The longest gap before a note (real ms) this covers; null for any longer.</summary>
            [JsonProperty("maxGap")]
            public double? MaxGap { get; set; }

            /// <summary>How many of their notes it's measured from.</summary>
            [JsonProperty("notes")]
            public int Notes { get; set; }

            /// <summary>How often a note is hit with the other key than the note before.</summary>
            [JsonProperty("alternate")]
            public double Alternate { get; set; } = 0.5;

            /// <summary>
            /// How often a note is hit with the other key, by the key before (left / right): a player favouring one key leaves it less
            /// often than the other. Null where not measured, when <see cref="Alternate"/> stands for both.
            /// </summary>
            [JsonProperty("switchFromLeft")]
            public double? SwitchFromLeft { get; set; }

            /// <inheritdoc cref="SwitchFromLeft"/>
            [JsonProperty("switchFromRight")]
            public double? SwitchFromRight { get; set; }

            /// <summary>How often the note after one hit with <paramref name="leftBefore"/>'s key is hit with the other.</summary>
            public double SwitchFrom(bool leftBefore) => (leftBefore ? SwitchFromLeft : SwitchFromRight) ?? Alternate;

            [JsonProperty("hold")]
            public double[]? Hold { get; set; }

            [JsonProperty("offset")]
            public double[]? Offset { get; set; }
        }

        /// <summary>The measures for a note <paramref name="gap"/> real milliseconds after the one before.</summary>
        public Bucket For(double gap) => Buckets.FirstOrDefault(b => b.MaxGap == null || gap < b.MaxGap) ?? Buckets.Last();

        /// <summary>A value drawn from <paramref name="deciles"/> (points evenly through the values; evenly between neighbours), or <paramref name="fallback"/> without any.</summary>
        public static double Sample(double[]? deciles, Random random, double fallback)
        {
            if (deciles == null || deciles.Length < 2)
                return fallback;

            double position = random.NextDouble() * (deciles.Length - 1);
            int lower = (int)Math.Floor(position);
            int upper = Math.Min(lower + 1, deciles.Length - 1);
            return deciles[lower] + (deciles[upper] - deciles[lower]) * (position - lower);
        }

        /// <summary>The players there are profiles of, by name.</summary>
        public static IReadOnlyList<string> Available { get; } = typeof(RelaxTappingProfile).Assembly.GetManifestResourceNames()
                                                                                               .Where(n => n.StartsWith(resource_prefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
                                                                                               .Select(n => n[resource_prefix.Length..^".json".Length])
                                                                                               .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                                                                                               .ToArray();

        /// <summary>The profile of <paramref name="name"/>; null for none (Relax's own perfect tapping) or one there isn't.</summary>
        public static RelaxTappingProfile? Load(string? name)
        {
            if (string.IsNullOrEmpty(name) || !Available.Contains(name))
                return null;

            using var stream = typeof(RelaxTappingProfile).Assembly.GetManifestResourceStream(resource_prefix + name + ".json");
            if (stream == null)
                return null;

            using var reader = new StreamReader(stream);
            var profile = JsonConvert.DeserializeObject<RelaxTappingProfile>(reader.ReadToEnd());
            return profile?.Buckets.Length > 0 ? profile : null;
        }
    }
}
