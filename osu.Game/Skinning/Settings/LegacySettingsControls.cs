// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.Settings.Entries;
using osu.Game.Overlays.Settings.Rendering;
using osu.Game.Overlays.Settings.Rendering.Stable;
using osuTK.Graphics;

namespace osu.Game.Skinning.Settings
{
    /// <summary>
    /// Reprise: osu!stable's options controls (Torii's, MIT: Shikkesora's <see cref="StableSettingsRenderer"/>) for the game's own
    /// controls: each becomes one of Torii's entries bound to the same setting, which the stable renderer draws. The game's control
    /// stays (unseen) as what it is everywhere else.
    /// </summary>
    public static class LegacySettingsControls
    {
        private static readonly ISettingsRenderer renderer = StableSettingsRenderer.DEFAULT;

        /// <summary>
        /// Stable's row for one of the game's controls (a checkbox, slider, dropdown or text box), with its entry; null for one it has
        /// none like.
        /// </summary>
        public static (SettingsEntry Entry, Drawable Row)? Create(IFormControl control)
        {
            switch (control)
            {
                case FormCheckBox checkBox:
                {
                    var entry = new CheckboxEntry { Caption = checkBox.Caption, HintText = checkBox.HintText };
                    entry.Current = checkBox.Current;
                    return (entry, entry.CreateDrawable(renderer));
                }

                case FormTextBox textBox:
                {
                    var entry = new TextBoxEntry { Caption = textBox.Caption, HintText = textBox.HintText, PlaceholderText = textBox.PlaceholderText };
                    entry.Current = textBox.Current;
                    return (entry, entry.CreateDrawable(renderer));
                }
            }

            // Generic ones: a slider (FormSliderBar<T>) or a dropdown (FormDropdown<T>).
            for (var type = control.GetType(); type != null; type = type.BaseType)
            {
                if (!type.IsGenericType)
                    continue;

                var definition = type.GetGenericTypeDefinition();

                if (definition == typeof(FormSliderBar<>))
                    return ((SettingsEntry, Drawable))typeof(LegacySettingsControls).GetMethod(nameof(slider), BindingFlags.NonPublic | BindingFlags.Static)!
                                                                                   .MakeGenericMethod(type.GetGenericArguments()).Invoke(null, new object[] { control })!;

                if (definition == typeof(FormDropdown<>))
                    return ((SettingsEntry, Drawable))typeof(LegacySettingsControls).GetMethod(nameof(dropdown), BindingFlags.NonPublic | BindingFlags.Static)!
                                                                                   .MakeGenericMethod(type.GetGenericArguments()).Invoke(null, new object[] { control })!;
            }

            return null;
        }

        private static (SettingsEntry, Drawable) slider<T>(FormSliderBar<T> source)
            where T : struct, INumber<T>, IMinMaxValue<T>
        {
            var entry = new SliderEntry<T>
            {
                Caption = source.Caption,
                HintText = source.HintText,
                DisplayAsPercentage = source.DisplayAsPercentage,
                LabelFormat = source.LabelFormat,
                TooltipFormat = source.TooltipFormat,
                TransferValueOnCommit = source.TransferValueOnCommit,
            };
            entry.Current = source.Current;
            return (entry, entry.CreateDrawable(renderer));
        }

        private static (SettingsEntry, Drawable) dropdown<T>(FormDropdown<T> source)
            where T : notnull
        {
            var generate = typeof(Dropdown<T>).GetMethod("GenerateItemText", BindingFlags.Instance | BindingFlags.NonPublic);

            var entry = new DropdownEntry<T>
            {
                Caption = source.Caption,
                HintText = source.HintText,
                ItemLabel = item =>
                {
                    // The game's own text for it (some only work once their dropdown has loaded: then its name).
                    try
                    {
                        if (generate?.Invoke(source, new object[] { item }) is LocalisableString text)
                            return text;
                    }
                    catch (TargetInvocationException)
                    {
                    }

                    return item.ToString() ?? string.Empty;
                },
            };
            entry.Items = source.Items;
            entry.Current = source.Current;

            // The game's dropdown can change its choices without a word (skins imported, audio devices): kept in step.
            var row = entry.CreateDrawable(renderer);
            row.OnUpdate += _ => syncItems(entry, source);
            return (entry, row);
        }

        private static void syncItems<T>(DropdownEntry<T> entry, Dropdown<T> source)
            where T : notnull
        {
            var items = source.Items as IList<T> ?? source.Items.ToList();

            if (items.Count != entry.ItemSource.Count || !items.SequenceEqual(entry.ItemSource))
                entry.SetItems(items);
        }

        /// <summary>
        /// Stable's button row for a game button.
        /// </summary>
        public static (ButtonEntry Entry, Drawable Row) Button(LocalisableString text, bool dangerous, Action action, BindableBool enabled)
        {
            var entry = new ButtonEntry { Caption = text, Dangerous = dangerous, Action = action };
            entry.Enabled.BindTo(enabled);
            return (entry, entry.CreateDrawable(renderer));
        }

        /// <summary>
        /// Stable's button alone, without its row (for buttons that share one row: <see cref="Row"/>).
        /// </summary>
        public static Drawable BareButton(LocalisableString text, bool dangerous, Action action, BindableBool enabled, Color4? colour = null)
        {
            var body = new StableButton.ButtonBody(colour ?? (dangerous ? StableSettingsColours.MAIN : StableSettingsColours.SECONDARY))
            {
                RelativeSizeAxes = Axes.X,
                Height = StableOptionsMetrics.BUTTON_HEIGHT,
                Action = action,
                Text = text,
            };
            body.Enabled.BindTo(enabled);
            return body;
        }

        /// <summary>
        /// A stable row (its section line, margins and hover) around <paramref name="content"/>, e.g. several bare buttons side by side.
        /// </summary>
        public static Drawable Row(Drawable content) => new ContentRow(content);

        private partial class ContentRow : StableSettingsItem
        {
            private readonly Drawable rowContent;

            public ContentRow(Drawable content)
                : base(new ButtonEntry())
            {
                rowContent = content;
            }

            protected override Drawable CreateContent() => rowContent;
        }
    }
}
