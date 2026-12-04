// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Screens.Play.HUD.Counters
{
    /// <summary>
    /// Reprise: a pp counter in cyperdark's WhiteCat skin's look: warm taupe fading into a starry night, thick cream outlines, the pp in cream
    /// tabs (the skin's name tab), in a round bold face. The map, its stats, hits, pp, mods tab and graph as the BTMC counter has them.
    /// </summary>
    public partial class WhiteCatPerformancePointsCounter : BtmcPerformancePointsCounter
    {
        protected override CounterLook Look => CounterLook.WhiteCat;
    }
}
