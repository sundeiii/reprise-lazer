// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Screens.Play.HUD.Counters
{
    /// <summary>
    /// Reprise: a pp counter in Mekami and cyperdark's re;owoTuna (FlyingTuna's) skin's look: near-black rounded panels with thick darker
    /// edges, black tags in white capitals, light blue, its key pills' colours and its cursor's yellow. The map, its stats, hits, pp, mods tab
    /// and graph as the BTMC counter has them.
    /// </summary>
    public partial class TunaPerformancePointsCounter : BtmcPerformancePointsCounter
    {
        protected override CounterLook Look => CounterLook.Tuna;
    }
}
