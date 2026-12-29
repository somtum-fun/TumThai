// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Screens.Menu;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class LocalLazerMusicTest
    {
        [Test]
        public void WindowsInstallLayout()
        {
            string local = Path.GetFullPath("LocalAppData");
            var candidates = LocalLazerMusic.WindowsCandidates(local).ToArray();
            Assert.That(candidates.First(), Is.EqualTo(Path.Combine(local, "osulazer", "current")));
            Assert.That(candidates, Does.Contain(Path.Combine(local, "osu!", "current")));
            Assert.That(LocalLazerMusic.WindowsCandidates(""), Is.Empty);
        }

        [Test]
        public void MissingOrBrokenInstallation()
        {
            var root = Directory.CreateTempSubdirectory();
            try
            {
                Assert.That(LocalLazerMusic.Open(root.FullName), Is.Null);
                foreach (string name in new[] { "osu!.exe", "osu.Game.dll", "osu.Game.Resources.dll" })
                    File.WriteAllText(Path.Combine(root.FullName, name), "broken");

                Assert.That(LocalLazerMusic.Open(root.FullName), Is.Null);
            }
            finally
            {
                root.Delete(true);
            }
        }

        [Test]
        public void SelectedFile()
        {
            string? folder = Environment.GetEnvironmentVariable("TUMTHAI_TEST_LAZER_DIR");
            if (string.IsNullOrEmpty(folder))
                Assert.Ignore("Requires a local desktop install.");

            string path = Path.Combine(folder!, "osu.Game.Resources.dll");
            using var source = LocalLazerMusic.Find(path);
            Assert.That(source?.ExitVoice, Is.Not.Null);
            Assert.That(LocalLazerMusic.Find(path + ".missing"), Is.Null);
            Assert.That(LocalLazerMusic.Find("osu.Game.Resources.dll"), Is.Null);
        }

        [Test]
        public void LinuxAppImage()
        {
            string? path = Environment.GetEnvironmentVariable("TUMTHAI_TEST_LAZER_APPIMAGE");
            if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(path))
                Assert.Ignore("Requires a Linux AppImage fixture.");

            using var image = LazerAppImage.Open(path!, allowExternalTool: false);
            Assert.That(image, Is.Not.Null, "Official AppImage must load without squashfs-tools");
            using var source = LocalLazerMusic.Find(path!);
            Assert.That(source?.ExitVoice, Is.Not.Null);
            Assert.That(source!.Get("audio.mp3").Length, Is.Positive);
        }

        [Test]
        public void SeparateDllExplainsMissingInstallation()
        {
            var root = Directory.CreateTempSubdirectory();
            try
            {
                string path = Path.Combine(root.FullName, "osu.Game.Resources.dll");
                File.WriteAllText(path, "unaccompanied");
                Assert.That(LocalLazerMusic.Find(path, out string status), Is.Null);
                Assert.That(status, Does.Contain("osu.Game.dll"));
                Assert.That(status, Does.Not.Contain("squashfs"));
            }
            finally
            {
                root.Delete(true);
            }
        }

        [Test]
        public void BrokenImageMetadata()
        {
            var root = Directory.CreateTempSubdirectory();
            try
            {
                string path = Path.Combine(root.FullName, "unsupported.AppImage");
                byte[] data = new byte[256];
                "\u007fELF"u8.CopyTo(data);
                "AI\u0002"u8.CopyTo(data.AsSpan(8));
                "hsqs"u8.CopyTo(data.AsSpan(96));
                data[96 + 28] = 4;
                data[96 + 20] = 1;
                data[96 + 14] = 2;
                File.WriteAllBytes(path, data);
                Assert.That(LazerAppImage.Open(path, allowExternalTool: false), Is.Null);
            }
            finally
            {
                root.Delete(true);
            }
        }

        [Test]
        public void InvalidImage()
        {
            var root = Directory.CreateTempSubdirectory();
            try
            {
                string path = Path.Combine(root.FullName, "fake.AppImage");
                File.WriteAllText(path, "not an AppImage");
                Assert.That(LocalLazerMusic.Find(path), Is.Null);
            }
            finally
            {
                root.Delete(true);
            }
        }

        [Test]
        public void LocalResourceIsReadOnly()
        {
            if (Environment.GetEnvironmentVariable("TUMTHAI_TEST_LAZER_DIR") is not { } folder)
                return;

            using var source = LocalLazerMusic.Open(folder);
            Assert.That(source, Is.Not.Null);
            using var stream = source!.GetStream("audio.mp3");
            Assert.That(stream.CanWrite, Is.False);
            Assert.That(stream.Length, Is.Positive);
            Assert.That(source.ExitVoice, Is.Not.Null);
            using var voice = source.ExitVoice!.GetStream("seeya.mp3");
            Assert.That(voice.CanWrite, Is.False);
            Assert.That(voice.Length, Is.InRange(1, 1_000_000));
        }
    }
}
