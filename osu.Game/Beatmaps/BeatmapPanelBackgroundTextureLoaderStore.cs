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
using osu.Game.Performance;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Beatmaps
{
    // Implementation of this class is based off of `MaxDimensionLimitedTextureLoaderStore`.
    // If issues are found it's worth checking to make sure similar issues exist there.
    public class BeatmapPanelBackgroundTextureLoaderStore : IResourceStore<TextureUpload>
    {
        // The aspect ratio of SetPanelBackground at its maximum size (very tall window).
        private const float minimum_display_ratio = 512 / 80f;
        private static int maxPanelPixelWidth => PotatoMode.Active ? 768 : 1280;

        private readonly IResourceStore<TextureUpload>? textureStore;

        public BeatmapPanelBackgroundTextureLoaderStore(IResourceStore<TextureUpload>? textureStore)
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
                            return cropAndLimitImage(image);
                        }
                    }
                }

                var textureUpload = textureStore.Get(name);
                if (textureUpload == null)
                    return null!;

                return limitTextureUploadSize(textureUpload);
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
            // NRT not enabled on framework side classes (IResourceStore / TextureLoaderStore), welp.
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
                            return cropAndLimitImage(image);
                        }
                    }
                }

                var textureUpload = await textureStore.GetAsync(name, cancellationToken).ConfigureAwait(false);
                if (textureUpload == null)
                    return null!;

                return await Task.Run(() => limitTextureUploadSize(textureUpload), cancellationToken).ConfigureAwait(false);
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
            int maxWidth = maxPanelPixelWidth;

            if (sourceSize.Width <= maxWidth)
                return new DecoderOptions { SkipMetadata = true };

            double scale = maxWidth / (double)sourceSize.Width;
            return new DecoderOptions
            {
                SkipMetadata = true,
                TargetSize = new Size(maxWidth, Math.Max(1, (int)Math.Ceiling(sourceSize.Height * scale))),
            };
        }

        private TextureUpload limitTextureUploadSize(TextureUpload textureUpload)
        {
            var image = Image.LoadPixelData(textureUpload.Data, textureUpload.Width, textureUpload.Height);

            // The original texture upload will no longer be returned or used.
            textureUpload.Dispose();

            return cropAndLimitImage(image);
        }

        private static TextureUpload cropAndLimitImage(Image<Rgba32> image)
        {
            try
            {
                Size size = image.Size;
                int maxWidth = maxPanelPixelWidth;

                int usableHeight = (int)Math.Ceiling(size.Width * 1 / minimum_display_ratio);
                usableHeight = Math.Max(1, Math.Min(size.Height, usableHeight));

                Rectangle cropRectangle = new Rectangle(
                    0,
                    (size.Height - usableHeight) / 2,
                    size.Width,
                    usableHeight
                );

                image.Mutate(i =>
                {
                    if (cropRectangle.Height != size.Height)
                        i.Crop(cropRectangle);

                    if (size.Width > maxWidth)
                    {
                        int targetHeight = Math.Max(1, (int)Math.Round(usableHeight * (maxWidth / (double)size.Width)));
                        i.Resize(new Size(maxWidth, targetHeight));
                    }
                });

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
