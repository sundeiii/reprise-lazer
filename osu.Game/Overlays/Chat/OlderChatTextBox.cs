// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.Color4Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osuTK.Graphics;

namespace osu.Game.Overlays.Chat
{
    /// <summary>Reprise: the older chats' box to type in, as lazer's text boxes looked then: see-through black, a little lighter while typing.</summary>
    public partial class OlderChatTextBox : FocusedTextBox
    {
        protected override void LoadComplete()
        {
            base.LoadComplete();
            BackgroundUnfocused = Color4.Black.Opacity(0.5f);
            BackgroundFocused = OsuColour.Gray(0.3f).Opacity(0.8f);
        }
    }
}
