// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Textures;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Skinning;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Reprise: a play's difficulty up to each of its notes, for its pp counters: worked out once for all of them, and there to use note by note as it's
    /// worked out. Every note takes longer than the one before, so the whole of a long map takes from seconds to minutes, which the counters waited for.
    /// </summary>
    public sealed class LiveDifficulty
    {
        /// <summary>
        /// How much older than the judged note the difficulty may be to still be shown, when working it out can't keep up with the play.
        /// </summary>
        private const double max_age = 1000;

        /// <summary>
        /// How far ahead of the play to work it out, and how many notes at least (over a break). All of an hours-long map at once took minutes of
        /// the processor and stopped the game for moments all through them, to free what it left behind.
        /// </summary>
        private const double max_time_ahead = 60000;

        private const int min_notes_ahead = 200;

        private static readonly ConditionalWeakTable<GameplayState, LiveDifficulty> current = new ConditionalWeakTable<GameplayState, LiveDifficulty>();

        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly Lazy<Task<DifficultyAttributes>> wholeMap;
        private readonly object attributesLock = new object();

        private List<TimedDifficultyAttributes> attributes = new List<TimedDifficultyAttributes>();
        private bool complete;
        private double playedUntil = double.NegativeInfinity;
        private double startedFrom = double.NaN;
        private int users;

        private LiveDifficulty(Func<DifficultyCalculator> createCalculator, Mod[] mods)
        {
            wholeMap = new Lazy<Task<DifficultyAttributes>>(() => run(() => createCalculator().Calculate(mods, cancellation.Token)));

            run(() =>
            {
                bool skipped = false;

                createCalculator().CalculateTimed(mods, attribute =>
                {
                    lock (attributesLock)
                        attributes.Add(attribute);

                    // Notes skipped are filled in only after the last, for which there's no waiting.
                    while (!skipped && farAhead(attribute.Time))
                        cancellation.Token.WaitHandle.WaitOne(50);
                }, time =>
                {
                    // Behind the play (a map joined midway, or too many notes a second): straight on to where it is.
                    bool skip = time < Volatile.Read(ref playedUntil);
                    skipped |= skip;
                    return skip;
                }, cancellation.Token);

                // The notes skipped, for a replay taken back to them.
                var all = skipped ? createCalculator().CalculateTimed(mods, cancellation.Token) : null;

                lock (attributesLock)
                {
                    attributes = all ?? attributes;
                    complete = true;
                }

                return true;
            });
        }

        /// <summary>
        /// The difficulty of the play, worked out from now on if no other counter has asked for it yet. To be <see cref="Release"/>d.
        /// </summary>
        public static LiveDifficulty For(GameplayState state, WorkingBeatmap? working)
        {
            lock (current)
            {
                if (!current.TryGetValue(state, out var difficulty) || difficulty.cancellation.IsCancellationRequested)
                {
                    // With the approach rate override on, the map being played isn't the one the pp is worked out from.
                    IWorkingBeatmap beatmap = GameplayOverrides.ApproachRateEnabled && working != null ? working : new GameplayWorkingBeatmap(state.Beatmap);

                    difficulty = new LiveDifficulty(() => state.Ruleset.CreateDifficultyCalculator(beatmap), state.Mods.Select(m => m.DeepClone()).ToArray());
                    current.AddOrUpdate(state, difficulty);
                }

                difficulty.users++;
                return difficulty;
            }
        }

        /// <summary>
        /// To be called once by every user when done with it: working it out stops with the last one.
        /// </summary>
        public void Release()
        {
            lock (current)
            {
                if (--users == 0)
                    cancellation.Cancel();
            }
        }

        /// <summary>
        /// The whole map's difficulty. Worked out on its own, long before the last note's is reached.
        /// </summary>
        public Task<DifficultyAttributes> WholeMap => wholeMap.Value;

        /// <summary>
        /// The difficulty up to a judged note.
        /// </summary>
        /// <param name="time">The note's end time.</param>
        /// <param name="exact">Whether this is the note's own, and not to be asked for again.</param>
        /// <returns>The difficulty, or null if it isn't worked out yet.</returns>
        public DifficultyAttributes? At(double time, out bool exact)
        {
            Volatile.Write(ref playedUntil, time);

            lock (attributesLock)
            {
                exact = complete || (attributes.Count > 0 && attributes[^1].Time >= time);

                if (attributes.Count == 0)
                    return null;

                int index = attributes.BinarySearch(new TimedDifficultyAttributes(time, null));
                if (index < 0)
                    index = ~index - 1;

                var found = attributes[Math.Clamp(index, 0, attributes.Count - 1)];
                return exact || found.Time >= time - max_age ? found.Attributes : null;
            }
        }

        /// <summary>
        /// The time of the last note it's worked out for.
        /// </summary>
        internal double WorkedOutUntil
        {
            get
            {
                lock (attributesLock)
                    return attributes.Count == 0 ? double.NegativeInfinity : attributes[^1].Time;
            }
        }

        private bool farAhead(double time)
        {
            if (cancellation.IsCancellationRequested)
                return false;

            lock (attributesLock)
            {
                if (attributes.Count <= min_notes_ahead)
                    return false;

                if (double.IsNaN(startedFrom))
                    startedFrom = attributes[0].Time;

                double played = Math.Max(startedFrom, Volatile.Read(ref playedUntil));
                return time > played + max_time_ahead && attributes[^(min_notes_ahead + 1)].Time > played;
            }
        }

        /// <summary>
        /// Whether any of it is worked out.
        /// </summary>
        public bool Started
        {
            get
            {
                lock (attributesLock)
                    return complete || attributes.Count > 0;
            }
        }

        // A thread of its own, not song select's one: it waited behind every star rating that one had queued.
        private Task<T> run<T>(Func<T> function) => Task.Factory.StartNew(function, cancellation.Token,
            TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously | TaskCreationOptions.LongRunning, TaskScheduler.Default);

        private class GameplayWorkingBeatmap : WorkingBeatmap
        {
            private readonly IBeatmap gameplayBeatmap;

            public GameplayWorkingBeatmap(IBeatmap gameplayBeatmap)
                : base(gameplayBeatmap.BeatmapInfo, null)
            {
                this.gameplayBeatmap = gameplayBeatmap;
            }

            public override IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod> mods, CancellationToken cancellationToken) => gameplayBeatmap;

            protected override IBeatmap GetBeatmap() => gameplayBeatmap;

            public override Texture GetBackground() => throw new NotImplementedException();

            protected override Track GetBeatmapTrack() => throw new NotImplementedException();

            protected internal override ISkin GetSkin() => throw new NotImplementedException();

            public override Stream GetStream(string storagePath) => throw new NotImplementedException();
        }
    }
}
