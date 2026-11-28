// Copyright (c) Shikkesora. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Numerics;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Overlays.Settings.Entries;

namespace osu.Game.Overlays.Settings.Rendering
{
    /// <summary>
    /// Turns presentation-agnostic <see cref="SettingsEntry"/>s, and the chrome of a <see cref="SettingsPanel"/>, into drawables of one particular style.
    /// </summary>
    /// <remarks>
    /// Value items returned by a renderer implement <see cref="ISettingsItem"/> and <see cref="IConditionalFilterable"/>,
    /// so search and "classic defaults" keep working regardless of the style.
    /// A renderer is cached by <see cref="SettingsPanel"/>; subsections reach it through <see cref="SettingsSubsection.Renderer"/>.
    /// </remarks>
    public interface ISettingsRenderer
    {
        #region Entries

        Drawable CreateCheckbox(CheckboxEntry entry);

        Drawable CreateSlider<T>(SliderEntry<T> entry)
            where T : struct, INumber<T>, IMinMaxValue<T>;

        Drawable CreateDropdown<T>(DropdownEntry<T> entry)
            where T : notnull;

        Drawable CreateEnumDropdown<T>(EnumDropdownEntry<T> entry)
            where T : struct, Enum;

        Drawable CreateTextBox(TextBoxEntry entry);

        Drawable CreateButton(ButtonEntry entry);

        Drawable CreateNote(NoteEntry entry);

        #endregion

        #region Sections

        /// <summary>
        /// Creates the header shown at the top of a <see cref="SettingsSubsection"/>.
        /// </summary>
        Drawable CreateSubsectionHeader(LocalisableString header);

        /// <summary>
        /// Creates the frame around a <see cref="SettingsSection"/>'s <paramref name="content"/>. The frame must contain <paramref name="content"/>.
        /// </summary>
        ISettingsSectionFrame CreateSectionFrame(LocalisableString header, Drawable content);

        #endregion

    }
}
