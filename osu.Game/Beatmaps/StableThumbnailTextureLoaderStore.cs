// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
// Optimisation concept credited to Morasooma (https://github.com/morasooma/mosu) / GooGuTeam.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// TumThai!Next: osu!stable's song select thumbnails. The whole background scaled into a 4:3 box (only the sides of a
    /// wide image are trimmed), unlike <see cref="BeatmapPanelBackgroundTextureLoaderStore"/>'s wide strip, which looks
    /// zoomed in when shown at 4:3. Kept small (stable's 160x120 thumbnail at 2x), so a listing doesn't hold full backgrounds.
    /// </summary>
    public class StableThumbnailTextureLoaderStore : IResourceStore<TextureUpload>
    {
        private const int width = 320;
        private const int height = 240;

        private readonly IResourceStore<TextureUpload>? textureStore;

        public StableThumbnailTextureLoaderStore(IResourceStore<TextureUpload>? textureStore)
        {
            this.textureStore = textureStore;
        }

        public void Dispose()
        {
            textureStore?.Dispose();
        }

        public TextureUpload Get(string name)
        {
            if (textureStore == null)
                return null!;

            PanelThumbnailDecodeLimiter.Gate.Wait();

            try
            {
                using (var stream = textureStore.GetStream(name))
                {
                    if (stream is { CanSeek: true })
                    {
                        var info = Image.Identify(stream);

                        if (info != null && info.Width > 0 && info.Height > 0)
                        {
                            stream.Position = 0;
                            var image = Image.Load<Rgba32>(createDecoderOptions(info.Size), stream);
                            return cropToThumbnail(image);
                        }
                    }
                }

                var textureUpload = textureStore.Get(name);
                if (textureUpload == null)
                    return null!;

                return makeThumbnail(textureUpload);
            }
            catch (ImageFormatException)
            {
                return null!;
            }
            finally
            {
                PanelThumbnailDecodeLimiter.Gate.Release();
            }
        }

        public async Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = new CancellationToken())
        {
            if (textureStore == null)
                return null!;

            await PanelThumbnailDecodeLimiter.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                using (var stream = textureStore.GetStream(name))
                {
                    if (stream is { CanSeek: true })
                    {
                        var info = await Image.IdentifyAsync(stream, cancellationToken).ConfigureAwait(false);

                        if (info != null && info.Width > 0 && info.Height > 0)
                        {
                            stream.Position = 0;
                            var image = await Image.LoadAsync<Rgba32>(createDecoderOptions(info.Size), stream, cancellationToken).ConfigureAwait(false);
                            return cropToThumbnail(image);
                        }
                    }
                }

                var textureUpload = await textureStore.GetAsync(name, cancellationToken).ConfigureAwait(false);
                if (textureUpload == null)
                    return null!;

                return await Task.Run(() => makeThumbnail(textureUpload), cancellationToken).ConfigureAwait(false);
            }
            catch (ImageFormatException)
            {
                return null!;
            }
            finally
            {
                PanelThumbnailDecodeLimiter.Gate.Release();
            }
        }

        private static DecoderOptions createDecoderOptions(Size sourceSize)
        {
            double scale = Math.Min(1.0, Math.Max((double)width / sourceSize.Width, (double)height / sourceSize.Height));

            if (scale >= 1.0)
                return new DecoderOptions { SkipMetadata = true };

            return new DecoderOptions
            {
                SkipMetadata = true,
                TargetSize = new Size(
                    Math.Max(1, (int)Math.Ceiling(sourceSize.Width * scale)),
                    Math.Max(1, (int)Math.Ceiling(sourceSize.Height * scale))),
            };
        }

        private static TextureUpload makeThumbnail(TextureUpload textureUpload)
        {
            var image = Image.LoadPixelData(textureUpload.Data, textureUpload.Width, textureUpload.Height);

            // The original texture upload will no longer be returned or used.
            textureUpload.Dispose();

            return cropToThumbnail(image);
        }

        private static TextureUpload cropToThumbnail(Image<Rgba32> image)
        {
            try
            {
                if (image.Width != width || image.Height != height)
                {
                    // ResizeMode.Crop: scale to cover the 4:3 box, then trim what's left over (centred), as osu!stable's thumbnails.
                    image.Mutate(i => i.Resize(new ResizeOptions
                    {
                        Size = new Size(width, height),
                        Mode = ResizeMode.Crop,
                    }));
                }

                return new TextureUpload(image);
            }
            catch
            {
                image.Dispose();
                throw;
            }
        }

        public Stream? GetStream(string name) => textureStore?.GetStream(name);

        public IEnumerable<string> GetAvailableResources() => textureStore?.GetAvailableResources() ?? Array.Empty<string>();
    }
}
