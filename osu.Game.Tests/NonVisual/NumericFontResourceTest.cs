// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.IO.Stores;
using osu.Game.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class NumericFontResourceTest
    {
        [Test]
        public async Task TestResultsNumericFontIsPackaged()
        {
            using var resources = new ResourceStore<byte[]>(new DllResourceStore(OsuResources.ResourceAssembly));
            using var glyphs = new TimedExpiryGlyphStore(resources, "Fonts/Torus/Torus-Light-Numeric");
            await glyphs.LoadFontAsync();

            Assert.That(glyphs.Baseline, Is.Not.Null);
            foreach (char digit in "0123456789")
                Assert.That(glyphs.Get(digit), Is.Not.Null, $"Missing digit {digit}");
        }
    }
}
