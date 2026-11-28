// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Skinning.Settings;

namespace osu.Game.Overlays.Settings
{
    /// <summary>
    /// Reprise: settings buttons side by side (each given its share of the width). In osu!stable's options panel they're one stable row
    /// with stable's buttons in it, instead of a whole row (section line, margins) squeezed into each share.
    /// </summary>
    public partial class SettingsButtonRow : CompositeDrawable
    {
        private readonly FillFlowContainer flow;

        public SettingsButtonRow(params SettingsButtonV2[] buttons)
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Horizontal,
                Children = buttons,
            };
        }

        [BackgroundDependencyLoader]
        private void load(LegacySettingsStyle? stableStyle)
        {
            if (stableStyle == null)
            {
                flow.Padding = SettingsPanel.CONTENT_PADDING;
                InternalChild = flow;
            }
            else
                InternalChild = LegacySettingsControls.Row(flow);
        }
    }
}
