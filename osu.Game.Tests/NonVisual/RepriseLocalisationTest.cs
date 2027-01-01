// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Resources;
using NUnit.Framework;
using osu.Game.Extensions;
using osu.Game.Localisation;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class RepriseLocalisationTest
    {
        [TestCase("ja", "グループ化なし")]
        [TestCase("zh-tw", "不分組")]
        [TestCase("en", null)]
        public void TestOwnStringsTranslated(string culture, string? expected)
            => Assert.That(new ResourceManagerLocalisationStore(culture).Get("osu.Game.Localisation.Reprise.Stable:no_grouping"), Is.EqualTo(expected));

        [TestCase("de", "welcome", "Willkommen bei osu!Bancho, {0}!")]
        [TestCase("ru", "view_profile", "Открыть профиль")]
        [TestCase("ja", "circle_size", "サークルサイズ")]
        public void TestString(string culture, string key, string expected)
            => Assert.That(new ResourceManagerLocalisationStore(culture).Get($"osu.Game.Localisation.Reprise.Stable:{key}"), Is.EqualTo(expected));

        /// <summary>
        /// Every language osu! offers has every one of our strings, so none falls back to English.
        /// </summary>
        [Test]
        public void TestEveryLanguageHasEveryString()
        {
            var resources = new ResourceManager("osu.Game.Localisation.Reprise.Stable", typeof(OsuGame).Assembly);
            string[] english = keysOf(resources, CultureInfo.InvariantCulture).ToArray();

            Assert.That(english, Has.Length.GreaterThan(150));

            foreach (var language in System.Enum.GetValues<Language>().Where(l => l != Language.en))
            {
#if DEBUG
                if (language == Language.debug)
                    continue;
#endif
                // A culture's own files and its parents' (zh-TW → zh-Hant), never the English fallback.
                var own = new HashSet<string>();
                for (var culture = new CultureInfo(language.ToCultureCode()); culture.Name.Length > 0; culture = culture.Parent)
                    own.UnionWith(keysOf(resources, culture));

                Assert.That(english.Except(own), Is.Empty, $"{language} is missing strings");
            }
        }

        private static IEnumerable<string> keysOf(ResourceManager resources, CultureInfo culture)
            => resources.GetResourceSet(culture, true, false)?.Cast<DictionaryEntry>().Select(e => (string)e.Key) ?? Enumerable.Empty<string>();
    }
}
