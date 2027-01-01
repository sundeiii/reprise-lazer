// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class BeatmapThumbnailTextureLoaderStoreTest
    {
        [TestCase(1920, 1080, 256, 144)]
        [TestCase(1080, 1920, 144, 256)]
        [TestCase(128, 96, 128, 96)]
        public async Task TestThumbnailPreservesWholeImage(int width, int height, int expectedWidth, int expectedHeight)
        {
            var source = new Mock<IResourceStore<TextureUpload>>();
            source.Setup(s => s.Get("background")).Returns(() => new TextureUpload(new Image<Rgba32>(width, height)));
            source.Setup(s => s.GetAsync("background", It.IsAny<CancellationToken>()))
                  .ReturnsAsync(() => new TextureUpload(new Image<Rgba32>(width, height)));

            using var store = new BeatmapThumbnailTextureLoaderStore(source.Object);
            using var synchronous = store.Get("background");
            using var asynchronous = await store.GetAsync("background");
            Assert.That((synchronous.Width, synchronous.Height), Is.EqualTo((expectedWidth, expectedHeight)));
            Assert.That((asynchronous.Width, asynchronous.Height), Is.EqualTo((expectedWidth, expectedHeight)));
        }
    }
}
