// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
// Portions adapted from lazer-but-fast, Copyright (c) 2026 shavitush. See LICENCE.lazer-but-fast.

using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.Rulesets.UI;

namespace osu.Game.Screens.Play.HUD.ClicksPerSecond
{
    public partial class ClicksPerSecondController : Component
    {
        private readonly List<double> timestamps = new List<double>();
        private int windowStart;

        [Resolved]
        private IGameplayClock gameplayClock { get; set; } = null!;

        [Resolved]
        private IFrameStableClock? frameStableClock { get; set; }

        public int Value { get; private set; }

        private IGameplayClock clock => frameStableClock ?? gameplayClock;

        public ClicksPerSecondController()
        {
            RelativeSizeAxes = Axes.Both;
        }

        public void AddInputTimestamp()
        {
            double now = clock.CurrentTime;

            if (timestamps.Count > 0 && now < timestamps[^1])
            {
                int insertIndex = timestamps.BinarySearch(now);
                if (insertIndex < 0)
                    insertIndex = ~insertIndex;

                timestamps.Insert(insertIndex, now);

                if (insertIndex < windowStart)
                    windowStart = insertIndex;
            }
            else
            {
                timestamps.Add(now);
            }
        }

        protected override void Update()
        {
            base.Update();

            double latestValidTime = clock.CurrentTime;
            double earliestTimeValid = latestValidTime - 1000 * gameplayClock.GetTrueGameplayRate();

            // handle rewinding by removing future timestamps from the sorted tail
            while (timestamps.Count > 0 && timestamps[^1] > latestValidTime)
                timestamps.RemoveAt(timestamps.Count - 1);

            if (windowStart > timestamps.Count)
                windowStart = timestamps.Count;

            while (windowStart > 0 && timestamps[windowStart - 1] >= earliestTimeValid)
                windowStart--;

            while (windowStart < timestamps.Count && timestamps[windowStart] < earliestTimeValid)
                windowStart++;

            Value = timestamps.Count - windowStart;
        }
    }
}
