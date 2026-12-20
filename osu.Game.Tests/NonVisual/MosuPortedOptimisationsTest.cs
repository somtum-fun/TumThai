// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class MosuPortedOptimisationsTest
    {
        [Test]
        public void TestControlPointInfoHasKiaiModeCacheAndInvalidation()
        {
            var cpi = new ControlPointInfo();
            Assert.That(cpi.HasKiaiMode, Is.False);

            var effect = new EffectControlPoint { KiaiMode = false, ScrollSpeed = 1.5 };
            cpi.Add(100, effect);
            Assert.That(cpi.HasKiaiMode, Is.False);

            // Mutating KiaiMode in place bumps Version and invalidates cached HasKiaiMode.
            effect.KiaiMode = true;
            Assert.That(cpi.HasKiaiMode, Is.True);

            effect.KiaiMode = false;
            Assert.That(cpi.HasKiaiMode, Is.False);

            var kiaiPoint = new EffectControlPoint { KiaiMode = true };
            cpi.Add(500, kiaiPoint);
            Assert.That(cpi.HasKiaiMode, Is.True);

            cpi.Clear();
            Assert.That(cpi.HasKiaiMode, Is.False);
        }

        [Test]
        public void TestBoundedLruLargeTextureStoreRetentionAndEviction()
        {
            var countingLoader = new CountingUploadStore();

            using (var store = new BoundedLruLargeTextureStore(new DummyRenderer(), countingLoader, retentionCapacity: 2))
            {
                // Load "bg1" and release caller reference immediately (simulating a carousel panel scrolling off-screen).
                using (var tex1 = store.Get("bg1"))
                    Assert.That(tex1, Is.Not.Null);

                Assert.That(countingLoader.LoadCounts["bg1"], Is.EqualTo(1));
                Assert.That(store.RetainedCount, Is.EqualTo(1));

                // Re-acquiring "bg1" must hit the retained cache without re-decoding.
                using (var tex1Again = store.Get("bg1"))
                    Assert.That(tex1Again, Is.Not.Null);

                Assert.That(countingLoader.LoadCounts["bg1"], Is.EqualTo(1));

                // Load "bg2" (capacity 2: retains bg2, bg1).
                using (var tex2 = store.Get("bg2"))
                    Assert.That(tex2, Is.Not.Null);

                // Touch "bg1" so "bg2" becomes LRU tail.
                using (store.Get("bg1")) { }

                // Load "bg3" -> evicts "bg2" while keeping "bg1".
                using (var tex3 = store.Get("bg3"))
                    Assert.That(tex3, Is.Not.Null);

                Assert.That(store.RetainedCount, Is.EqualTo(2));

                using (store.Get("bg1")) { }
                Assert.That(countingLoader.LoadCounts["bg1"], Is.EqualTo(1));

                // "bg2" was evicted and disposed when its panel released it, so requesting it again re-loads from backing store.
                using (store.Get("bg2")) { }
                Assert.That(countingLoader.LoadCounts["bg2"], Is.EqualTo(2));
            }
        }

        [Test]
        public async Task TestDirectDownscaledThumbnailDecodes()
        {
            byte[] pngBytes;

            using (var img = new Image<Rgba32>(2560, 1440, new Rgba32(40, 120, 220, 255)))
            using (var ms = new MemoryStream())
            {
                await img.SaveAsPngAsync(ms);
                pngBytes = ms.ToArray();
            }

            var backing = new InMemoryStreamUploadStore("bg.png", pngBytes);

            using var panelStore = new BeatmapPanelBackgroundTextureLoaderStore(backing);
            using var panelUpload = await panelStore.GetAsync("bg.png");
            Assert.That(panelUpload, Is.Not.Null);
            Assert.That(panelUpload.Width, Is.LessThanOrEqualTo(1280));
            Assert.That(panelUpload.Height, Is.LessThan(panelUpload.Width));
            Assert.That(backing.FullGetCalls, Is.EqualTo(0));

            using var thumbStore = new StableThumbnailTextureLoaderStore(backing);
            using var thumbUpload = await thumbStore.GetAsync("bg.png");
            Assert.That(thumbUpload, Is.Not.Null);
            Assert.That(thumbUpload.Width, Is.EqualTo(320));
            Assert.That(thumbUpload.Height, Is.EqualTo(240));
            Assert.That(backing.FullGetCalls, Is.EqualTo(0));
        }

        private sealed class CountingUploadStore : IResourceStore<TextureUpload>
        {
            public readonly Dictionary<string, int> LoadCounts = new Dictionary<string, int>();

            public TextureUpload Get(string name)
            {
                LoadCounts[name] = LoadCounts.GetValueOrDefault(name) + 1;
                return new TextureUpload(new Image<Rgba32>(16, 16, new Rgba32(255, 255, 255, 255)));
            }

            public Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));
            public Stream? GetStream(string name) => null;
            public IEnumerable<string> GetAvailableResources() => LoadCounts.Keys;
            public void Dispose() { }
        }

        private sealed class InMemoryStreamUploadStore : IResourceStore<TextureUpload>
        {
            private readonly string expectedName;
            private readonly byte[] bytes;
            public int FullGetCalls { get; private set; }

            public InMemoryStreamUploadStore(string expectedName, byte[] bytes)
            {
                this.expectedName = expectedName;
                this.bytes = bytes;
            }

            public TextureUpload Get(string name)
            {
                FullGetCalls++;
                return null!;
            }

            public Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default)
            {
                FullGetCalls++;
                return Task.FromResult<TextureUpload>(null!);
            }

            public Stream? GetStream(string name) => name == expectedName ? new MemoryStream(bytes, writable: false) : null;
            public IEnumerable<string> GetAvailableResources() => new[] { expectedName };
            public void Dispose() { }
        }
    }
}
