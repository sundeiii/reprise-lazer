// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Input.Events;
using osuTK;

namespace osu.Game.IPC
{
    /// <summary>
    /// In front of everything: while the companion's window is up, swallows clicks, scrolling and key presses (the game still has
    /// the focus, so it receives what is meant for that window). Cursor movement and releases pass through.
    /// </summary>
    public partial class CompanionInputBlocker : Drawable
    {
        private readonly OverridesLink link;

        public CompanionInputBlocker(OverridesLink link)
        {
            this.link = link;
            RelativeSizeAxes = Axes.Both;
            Depth = float.MinValue;
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => true;

        protected override bool Handle(UIEvent e) =>
            link.CompanionOpen
            && e is MouseDownEvent or ClickEvent or DoubleClickEvent or DragStartEvent or ScrollEvent
                or KeyDownEvent or TouchDownEvent or JoystickPressEvent or TabletPenButtonPressEvent or TabletAuxiliaryButtonPressEvent;
    }
}
