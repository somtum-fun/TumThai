// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Online;
using osu.Game.Overlays.FirstRunSetup;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class TestFirstRunRulesetResources
    {
        [Test]
        public void TestEmbeddedGameplayAndPosters()
        {
            var assembly = typeof(SetupRulesetCatalogue).Assembly;
            var slugs = SetupRulesetCatalogue.All.Select(entry => entry.Slug).ToArray();
            Assert.That(slugs, Is.EquivalentTo(new[]
            {
                "sentakki", "tau", "rush", "hishigata", "soyokaze", "osufps", "fpsosu",
                "swing", "sandbox", "bosu", "touhosu", "keybosu", "osuspace",
            }));

            foreach (string slug in slugs)
            {
                using var clip = assembly.GetManifestResourceStream($"osu.Game.Resources.Videos.FirstRun.{slug}.mp4");
                using var poster = assembly.GetManifestResourceStream($"osu.Game.Resources.Textures.FirstRun.Rulesets.{slug}.jpg");
                Assert.That(clip?.Length ?? 0, Is.Positive, $"Missing gameplay for {slug}");
                Assert.That(poster?.Length ?? 0, Is.Positive, $"Missing poster for {slug}");
            }
        }

        [Test]
        public async Task TestDownloadProgress()
        {
            byte[] data = new byte[2 * 65536 + 31];
            new Random(42).NextBytes(data);
            using var input = new MemoryStream(data);
            using var output = new MemoryStream();
            var progress = new RecordedProgress();

            await SomtumCustomRulesets.CopyDownloadAsync(input, output, data.Length, progress, CancellationToken.None);

            Assert.That(output.ToArray(), Is.EqualTo(data));
            Assert.That(progress.Values, Is.Ordered.Ascending);
            Assert.That(progress.Values.All(v => v >= 0 && v <= 1), Is.True);
            Assert.That(progress.Values.Any(v => v > 0 && v < 1), Is.True);
            Assert.That(progress.Values.Last(), Is.EqualTo(1d));
        }

        [TestCase(0)]
        [TestCase(-1)]
        public async Task TestUnknownDownloadLength(long size)
        {
            using var input = new MemoryStream(new byte[] { 1, 2, 3 });
            using var output = new MemoryStream();
            var progress = new RecordedProgress();

            await SomtumCustomRulesets.CopyDownloadAsync(input, output, size, progress, CancellationToken.None);

            Assert.That(output.ToArray(), Is.EqualTo(input.ToArray()));
            Assert.That(progress.Values, Is.Empty);
        }

        [Test]
        public void TestCancelledDownload()
        {
            using var input = new MemoryStream(new byte[] { 1, 2, 3 });
            using var output = new MemoryStream();
            var progress = new RecordedProgress();

            Assert.CatchAsync<OperationCanceledException>(() =>
                SomtumCustomRulesets.CopyDownloadAsync(input, output, input.Length, progress, new CancellationToken(true)));

            Assert.That(output.Length, Is.Zero);
            Assert.That(progress.Values, Is.Empty);
        }

        // Progress<T> dispatches asynchronously, so record reports inline for deterministic assertions.
        private sealed class RecordedProgress : IProgress<double>
        {
            public readonly List<double> Values = new List<double>();

            public void Report(double value) => Values.Add(value);
        }
    }
}
