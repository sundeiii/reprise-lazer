// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Bindables;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Configuration
{
    public static class GameplayOverrides
    {
        public static bool Relax { get; set; }

        /// <summary>
        /// How far from a hit object's start time Relax clicks, in milliseconds. Negative is early.
        /// </summary>
        public static double RelaxOffset { get; set; }

        /// <summary>
        /// A random amount, up to this many milliseconds either way, added to <see cref="RelaxOffset"/> for each hit object.
        /// </summary>
        public static double RelaxJitter { get; set; }

        /// <summary>
        /// The name of the tapping profile Relax plays with (a player's name the Osu ruleset has a profile of), or empty for Relax's
        /// own perfect tapping. Kept as a plain string here, since the profile data lives in the Osu ruleset.
        /// </summary>
        public static string RelaxTappingProfileName { get; set; } = string.Empty;

        /// <summary>With a tapping profile, whether to also copy how early or late that player hits, not just which keys.</summary>
        public static bool RelaxCopyTiming { get; set; }

        public static bool RemoveHidden { get; set; }

        private static readonly BindableBool timewarp_enabled = new BindableBool();

        public static bool TimewarpEnabled
        {
            get => timewarp_enabled.Value;
            set => timewarp_enabled.Value = value;
        }

        /// <summary>
        /// Allows displays which show speed dependent values (like length and BPM) to update when Timewarp is toggled.
        /// </summary>
        public static IBindable<bool> TimewarpEnabledBindable => timewarp_enabled;

        public static BindableDouble TimewarpRate { get; } =
            new BindableDouble(1.0)
            {
                MinValue = 0.5,
                MaxValue = 3.0,
                Precision = 0.01,
            };

        public static bool ApproachRateEnabled { get; set; }

        private static readonly System.Threading.AsyncLocal<bool> building_for_gameplay = new System.Threading.AsyncLocal<bool>();

        /// <summary>
        /// Whether the approach rate override applies to the map being built now: only the one being played
        /// (<see cref="BuildingForGameplay"/>). Stars and pp everywhere else (song select, the results screen, the pp counter)
        /// are worked out from the map's own approach rate, as the server works the play's pp out.
        /// </summary>
        public static bool ApproachRateAppliesHere => ApproachRateEnabled && building_for_gameplay.Value;

        /// <summary>Until disposed, maps built on this flow are the one being played (the approach rate override applies).</summary>
        public static System.IDisposable BuildingForGameplay()
        {
            bool previous = building_for_gameplay.Value;
            building_for_gameplay.Value = true;
            return new osu.Framework.Allocation.InvokeOnDisposal(() => building_for_gameplay.Value = previous);
        }

        public static double ApproachRate { get; set; } = 9.0;

        public static bool AimAssist { get; set; }

        public static BindableInt AimCorrectionStrength { get; } =
            new BindableInt(30)
            {
                MinValue = 0,
                MaxValue = 60,
            };

        public static bool AimCorrectionRelative { get; set; }

        public static bool AnyActive => Relax || AimAssist || RemoveHidden || TimewarpEnabled || ApproachRateEnabled;

        /// <summary>
        /// Whether plays with overrides can be submitted online.
        /// </summary>
        public static bool MaySubmit(string? username) => true;

        private static int playHolds;

        /// <summary>
        /// Whether a play is holding the setup steady. Changes from the companion wait until no play holds it,
        /// so each play runs (and is submitted or not) with one setup from start to end.
        /// </summary>
        public static bool Held => Volatile.Read(ref playHolds) > 0;

        public static void Hold() => Interlocked.Increment(ref playHolds);

        public static void Release() => Interlocked.Decrement(ref playHolds);

        /// <summary>
        /// The speed gameplay actually runs at, given the selected <paramref name="mods"/>.
        /// While Timewarp is on it replaces Double Time and Half Time (they are ignored during gameplay),
        /// but any other mod which changes the speed still applies on top of it.
        /// </summary>
        public static double GetEffectiveRate(IEnumerable<Mod> mods)
        {
            if (!TimewarpEnabled)
                return ModUtils.CalculateRateWithMods(mods);

            return ModUtils.CalculateRateWithMods(mods.Where(m => m is not (ModDoubleTime or ModHalfTime))) * TimewarpRate.Value;
        }
    }
}
