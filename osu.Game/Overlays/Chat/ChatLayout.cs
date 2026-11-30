// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Framework.Graphics;
using osuTK;

namespace osu.Game.Overlays.Chat
{
    /// <summary>Reprise: which of lazer's chats the chat overlay shows (osu!stable's, with a legacy skin, comes first).</summary>
    public enum ChatLayout
    {
        [Description("Current")]
        Current,

        [Description("Lazer 2018–2022")]
        Lazer2018,

        [Description("Lazer 2017–2018")]
        Lazer2017,
    }

    /// <summary>Reprise: one of lazer's older chats, shown in the chat overlay's place (it lays itself out over the whole screen).</summary>
    public interface IOlderLazerChat : IDrawable
    {
        /// <summary>Whether the mouse is on it there (the rest of the screen left to what's under it).</summary>
        bool TakesMouseAt(Vector2 screenSpacePos);

        void FocusTextBox();

        /// <summary>As the chat goes away.</summary>
        void OnHidden();

        /// <summary>Its channel list (the game's "new tab" key).</summary>
        void SelectChannelSelectorTab();
    }
}
