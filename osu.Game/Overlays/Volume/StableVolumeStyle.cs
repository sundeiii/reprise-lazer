// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Overlays.Volume
{
    /// <summary>Reprise: which osu!stable's volume control is used (<see cref="Configuration.OsuSetting.StableVolumeStyle"/>).</summary>
    public enum StableVolumeStyle
    {
        /// <summary>Today's: its circles in the bottom right, with glowing rings.</summary>
        [Description("Current")]
        Current,

        /// <summary>2015's (b20151228): its purple circles in a row at the bottom.</summary>
        [Description("2015")]
        Stable2015,
    }
}
