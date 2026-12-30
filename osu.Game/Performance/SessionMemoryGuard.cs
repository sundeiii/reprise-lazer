// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using osu.Framework.Logging;

namespace osu.Game.Performance
{
    /// <summary>
    /// Reprise: frees memory in the background during a high performance session once a lot of it has built up. Sessions use
    /// <see cref="System.Runtime.GCLatencyMode.LowLatency"/>, which frees nothing long-lived or large until the whole computer is short of memory:
    /// fine for a few minutes, but plays of hours-long maps ran out of it and closed the game.
    /// </summary>
    public sealed class SessionMemoryGuard : IDisposable
    {
        private const long default_limit = 512L * 1024 * 1024;
        private const int check_interval = 5000;

        private readonly long limit;
        private readonly Timer timer;
        private readonly object checkLock = new object();

        private long baseline;
        private int lastCollections;

        /// <param name="limit">How many bytes may build up before they're freed.</param>
        /// <param name="interval">How often to check, in milliseconds.</param>
        public SessionMemoryGuard(long limit = default_limit, int interval = check_interval)
        {
            this.limit = limit;

            baseline = GC.GetTotalMemory(false);
            lastCollections = GC.CollectionCount(2);
            timer = new Timer(_ => check(), null, interval, interval);
        }

        private void check()
        {
            lock (checkLock)
            {
                long memory = GC.GetTotalMemory(false);
                int collections = GC.CollectionCount(2);

                if (collections != lastCollections)
                {
                    // What's left after a collection is in use.
                    lastCollections = collections;
                    baseline = memory;
                    return;
                }

                if (memory - baseline < limit)
                    return;

                Logger.Log($"Freeing memory during a high performance session ({memory / 1024 / 1024:N0} MB in use, {baseline / 1024 / 1024:N0} MB before)");

                // Not blocking: done beside the game, which only stops for moments.
                GC.Collect(2, GCCollectionMode.Forced, false);
            }
        }

        public void Dispose() => timer.Dispose();
    }
}
