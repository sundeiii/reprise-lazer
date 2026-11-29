// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Game.Input.Bindings;

namespace osu.Game.Overlays.Volume
{
    /// <summary>
    /// Reprise: one of osu!stable's volume controls (<see cref="StableVolumeControl"/>, today's; <see cref="LegacyVolumeControl"/>, 2015's).
    /// </summary>
    public interface IStableVolumeControl : IDrawable
    {
        /// <summary>Whether it takes the mouse there (only over its circles, while it's up).</summary>
        bool ReceivePositionalInputAt(osuTK.Vector2 screenSpacePos);

        /// <summary>Whether it's on screen.</summary>
        bool IsShown { get; }

        /// <summary>Once it's gone again.</summary>
        event Action? Hidden;

        /// <summary>The game's volume keys and scrolling, as stable takes them.</summary>
        bool Adjust(GlobalAction action, float amount = 1, bool isPrecise = false);

        /// <summary>Shows it; whether it was already up.</summary>
        bool Touch();

        /// <summary>Hides it at once (another one's used now).</summary>
        void HideNow();
    }
}
