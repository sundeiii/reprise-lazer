// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osuTK.Graphics;

namespace osu.Game.Skinning.Settings
{
    /// <summary>
    /// Reprise: given (cached) by osu!stable's options panel to the settings in it, which then draw themselves as stable's
    /// (sections, subsections and items look for it). From stable b20151228's options (its sizes are in its 768-high layout).
    /// </summary>
    public class LegacySettingsStyle
    {
        /// <summary>The settings' area (stable's 274, after the 40 of its sidebar).</summary>
        public const float CONTENT_WIDTH = 274;

        /// <summary>A setting's width (stable's 244).</summary>
        public const float ITEM_WIDTH = 244;

        /// <summary>Between items (stable's 10).</summary>
        public const float ITEM_SPACING = 10;

        public const float SIDEBAR_WIDTH = 40;
        public const float SIDEBAR_EXPANDED_WIDTH = 160;

        /// <summary>Stable's pink (checkboxes, sliders, the sidebar's marker).</summary>
        public static readonly Color4 PINK = new Color4(236, 117, 140, 255);

        /// <summary>Stable's dark pink (a dropdown's hovered and chosen item).</summary>
        public static readonly Color4 DARK_PINK = new Color4(187, 17, 119, 255);

        /// <summary>Stable's blue (section titles, buttons).</summary>
        public static readonly Color4 BLUE = new Color4(34, 153, 187, 255);

        /// <summary>Stable's near-black panel colour.</summary>
        public static readonly Color4 BACKGROUND = new Color4(8, 8, 8, 255);

        /// <summary>
        /// A setting the cursor is over (stable moves a dark box behind it), or null when it left one.
        /// </summary>
        public event Action<Drawable?>? HoverChanged;

        public void Hover(Drawable item) => HoverChanged?.Invoke(item);

        public void Unhover() => HoverChanged?.Invoke(null);

        /// <summary>
        /// Stable's button colour: its colour, 20 darker in each channel.
        /// </summary>
        public static Color4 ButtonColour(Color4 colour) =>
            new Color4(Math.Max(0, colour.R - 20 / 255f), Math.Max(0, colour.G - 20 / 255f), Math.Max(0, colour.B - 20 / 255f), colour.A);
    }
}
