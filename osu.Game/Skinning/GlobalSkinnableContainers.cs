// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Localisation;

namespace osu.Game.Skinning
{
    /// <summary>
    /// Represents a particular area or part of a game screen whose layout can be customised using the skin editor.
    /// </summary>
    public enum GlobalSkinnableContainers
    {
        [LocalisableDescription(typeof(SkinEditorStrings), nameof(SkinEditorStrings.MainHUDComponents))]
        MainHUDComponents,

        [LocalisableDescription(typeof(SkinEditorStrings), nameof(SkinEditorStrings.SongSelect))]
        SongSelect,

        [LocalisableDescription(typeof(SkinEditorStrings), nameof(SkinEditorStrings.Playfield))]
        Playfield,

        [LocalisableDescription(typeof(SkinEditorStrings), nameof(SkinEditorStrings.Results))]
        Results,

        /// <summary>
        /// Reprise: our results screen's main page (<see cref="Screens.Ranking.Modern.ModernResultsScreen"/>). Its own layout, not
        /// osu!'s <see cref="Results"/>: a legacy skin's is stable's results screen, and ours keeps the same look whatever the skin.
        /// </summary>
        [LocalisableDescription(typeof(SkinEditorStrings), nameof(SkinEditorStrings.Results))]
        ModernResults,
    }
}
