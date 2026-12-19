// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Reflection;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;

namespace osu.Game.Tests.Visual
{
    public static class ShownTextExtensions
    {
        private static readonly FieldInfo localised_text = typeof(SpriteText).GetField("localisedText", BindingFlags.Instance | BindingFlags.NonPublic)!;

        /// <summary>
        /// The text as it is drawn, in the game's language: a translatable <see cref="SpriteText.Text"/> only names its key.
        /// </summary>
        public static string Shown(this SpriteText text)
            => (localised_text.GetValue(text) as ILocalisedBindableString)?.Value ?? text.Text.ToString();
    }
}
