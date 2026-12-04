// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Skinning
{
    /// <summary>
    /// Reprise: osu!stable's "Progress display" choices (its ProgressBarTypes), shown by <see cref="LegacySongProgress"/>.
    /// </summary>
    public enum LegacyProgressDisplay
    {
        [Description("Pie")]
        Pie,

        [Description("Top right bar")]
        TopRight,

        [Description("Bottom right bar")]
        BottomRight,

        [Description("Bottom bar")]
        Bottom,
    }
}
