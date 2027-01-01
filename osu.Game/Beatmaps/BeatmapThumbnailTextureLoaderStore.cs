// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Beatmaps
{
    /// <summary>Small, uncropped backgrounds for stable song select's thumbnails.</summary>
    public class BeatmapThumbnailTextureLoaderStore : IResourceStore<TextureUpload>
    {
        private const int max_dimension = 256;
        private readonly IResourceStore<TextureUpload>? source;

        public BeatmapThumbnailTextureLoaderStore(IResourceStore<TextureUpload>? source) => this.source = source;

        public TextureUpload Get(string name) => resize(source?.Get(name))!;

        public async Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default)
        {
            if (source == null)
                return null!;

            var upload = await source.GetAsync(name, cancellationToken).ConfigureAwait(false);
            // Once decoded, always consume or dispose the upload, even if cancellation arrives during the resize.
            return await Task.Run(() => resize(upload)).ConfigureAwait(false);
        }

        private static TextureUpload? resize(TextureUpload? upload)
        {
            if (upload == null || (upload.Width <= max_dimension && upload.Height <= max_dimension))
                return upload;

            using (upload)
            {
                var image = Image.LoadPixelData(upload.Data, upload.Width, upload.Height);
                try
                {
                    image.Mutate(i => i.Resize(new ResizeOptions { Size = new Size(max_dimension), Mode = ResizeMode.Max }));
                    return new TextureUpload(image);
                }
                catch
                {
                    image.Dispose();
                    throw;
                }
            }
        }

        public Stream? GetStream(string name) => source?.GetStream(name);
        public IEnumerable<string> GetAvailableResources() => source?.GetAvailableResources() ?? Array.Empty<string>();
        public void Dispose() => source?.Dispose();
    }
}
