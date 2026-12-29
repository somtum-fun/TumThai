// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.IO.Stores;

namespace osu.Game.Screens.Menu
{
    // Data only. Never load code from the other installation, import the map, or write a copy.
    internal sealed class LocalLazerMusic : IResourceStore<byte[]>
    {
        private const string resource = "osu.Game.Resources.Tracks.triangles.osz";
        private const string digest = "DD96F40747C30648BA6638D930FBE5C912C908462337DF5F524ABAD30C71D9D0";
        private const string exitResource = "osu.Game.Resources.Samples.Intro.seeya.mp3";
        private const string exitDigest = "0A8A4531DAF0C47CA24CB381BE4C4A36C006CD59CB71A8002C13D40C5E628D8A";
        private readonly byte[] music;
        internal LocalLazerMusic? ExitVoice { get; private init; }

        private LocalLazerMusic(byte[] music) => this.music = music;

        public static LocalLazerMusic? Find(string selection = "") => Find(selection, out _);

        internal static LocalLazerMusic? Find(string selection, out string status)
        {
            status = "Choose the official osu!lazer AppImage or select osu.Game.Resources.dll inside your installed game.";
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                return null;

            if (selection.Length > 0)
                return open(selection, out status);

            foreach (string directory in candidates())
            {
                var source = Open(directory);
                if (source != null)
                    return source;
            }

            return null;
        }

        private static IEnumerable<string> candidates()
        {
            if (Environment.GetEnvironmentVariable("TUMTHAI_LAZER_DIR") is { Length: > 0 } path && Path.IsPathFullyQualified(path))
                yield return path;

            if (OperatingSystem.IsWindows())
            {
                foreach (string directory in WindowsCandidates(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
                    yield return directory;
            }
            else if (OperatingSystem.IsMacOS())
            {
                yield return "/Applications/osu!.app/Contents/MacOS";
                yield return "/Applications/osu!.app/Contents/MonoBundle";
            }
            else
            {
                yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/osu/current");
                yield return "/opt/osu";
                yield return "/opt/osu-lazer";
                yield return "/usr/lib/osu";
                yield return "/usr/lib/osu-lazer";
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                foreach (string data in new[] { Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "/var/lib" })
                {
                    string files = Path.Combine(data, "flatpak/app/sh.ppy.osu/current/active/files");
                    foreach (string folder in new[] { "bin", "lib/osu", "osu", "opt/osu", "share/osu" })
                        yield return Path.Combine(files, folder);
                }

                foreach (string folder in new[] { "Applications", ".local/bin", "Downloads" })
                {
                    foreach (string name in new[] { "osu.AppImage", "osu!linux.AppImage", "osu-lazer.AppImage" })
                        yield return Path.Combine(home, folder, name);
                }
            }
        }

        internal static IEnumerable<string> WindowsCandidates(string localAppData)
        {
            if (!Path.IsPathFullyQualified(localAppData))
                yield break;

            foreach (string folder in new[] { "osulazer", "osu!" })
            {
                string root = Path.Combine(localAppData, folder);
                yield return Path.Combine(root, "current");
                yield return root;
            }
        }

        internal static LocalLazerMusic? Open(string directory) => open(directory, out _);

        private static LocalLazerMusic? open(string path, out string status)
        {
            status = "The selected lazer file is missing or unreadable. Select it again.";
            try
            {
                if (!Path.IsPathFullyQualified(path) || (!File.Exists(path) && !Directory.Exists(path)))
                    return null;

                LocalLazerMusic? source;
                if (OperatingSystem.IsLinux() && path.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase))
                {
                    status = "Could not read this AppImage. Choose the official osu!lazer AppImage or its installed resource DLL.";
                    using var image = LazerAppImage.Open(path);
                    if (image == null)
                        return null;

                    source = readAudio(image);
                }
                else
                {
                    string directory = path;
                    if (File.Exists(path))
                    {
                        status = "Select osu.Game.Resources.dll in your osu!lazer installation.";
                        if (Path.GetFileName(path) is not ("osu.Game.Resources.dll" or "osu!" or "osu" or "osu!.exe"))
                            return null;

                        directory = Path.GetDirectoryName(path)!;
                    }

                    status = OperatingSystem.IsLinux()
                        ? "This DLL needs the rest of the lazer installation. Select the original osu.AppImage or the DLL beside osu.Game.dll and the launcher."
                        : "Select the DLL inside your full osu!lazer installation, alongside osu.Game.dll and the launcher.";
                    if (!File.Exists(Path.Combine(directory, "osu.Game.dll"))
                        || (!File.Exists(Path.Combine(directory, "osu!.exe")) && !File.Exists(Path.Combine(directory, "osu!"))
                            && !File.Exists(Path.Combine(directory, "osu")) && !File.Exists(Path.Combine(directory, "../MacOS/osu!"))
                            && !File.Exists(Path.Combine(directory, "osu!.dll"))))
                        return null;

                    status = "Could not read osu.Game.Resources.dll from this installation.";
                    using var file = File.OpenRead(Path.Combine(directory, "osu.Game.Resources.dll"));
                    source = readAudio(file);
                }

                status = source == null ? "This installation has no compatible intro track. Select an official osu!lazer installation."
                    : source.ExitVoice == null ? "Intro available. This installation has no compatible exit voice."
                    : "Local osu!lazer intro and exit voice detected.";
                return source;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or BadImageFormatException
                                       or ArgumentException or OverflowException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }

        private static LocalLazerMusic? readAudio(Stream file)
        {
            if (file.Length > 512 * 1024 * 1024)
                return null;

            using var pe = new PEReader(file);
            var metadata = pe.GetMetadataReader();
            if (pe.PEHeaders.CorHeader is not { } header)
                return null;

            var resources = header.ResourcesDirectory;
            byte[]? readVerified(string name, string expected, int limit)
            {
                foreach (var handle in metadata.ManifestResources)
                {
                    var item = metadata.GetManifestResource(handle);
                    if (!item.Implementation.IsNil || !metadata.StringComparer.Equals(item.Name, name))
                        continue;

                    int address = checked(resources.RelativeVirtualAddress + (int)item.Offset);
                    if (!pe.PEHeaders.TryGetDirectoryOffset(new DirectoryEntry(address, 4), out int offset))
                        return null;

                    file.Position = offset;
                    using var reader = new BinaryReader(file, System.Text.Encoding.UTF8, leaveOpen: true);
                    int length = reader.ReadInt32();
                    if (length <= 0 || length > limit || item.Offset + 4 + length > resources.Size)
                        return null;

                    byte[] data = reader.ReadBytes(length);
                    return data.Length == length && Convert.ToHexString(SHA256.HashData(data)) == expected ? data : null;
                }

                return null;
            }

            var archive = readVerified(resource, digest, 8_000_000);
            if (archive == null)
                return null;

            using var zip = new ZipArchive(new MemoryStream(archive, false));
            if (zip.GetEntry("audio.mp3") is not { Length: > 0 and < 8_000_000 } song)
                return null;

            using var input = song.Open();
            byte[] audio = new byte[song.Length];
            input.ReadExactly(audio);
            var voice = readVerified(exitResource, exitDigest, 1_000_000);
            return new LocalLazerMusic(audio)
            {
                ExitVoice = voice == null ? null : new LocalLazerMusic(voice)
            };
        }

        public byte[] Get(string name) => music;
        public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(music);
        public Stream GetStream(string name) => new MemoryStream(music, false);
        public IEnumerable<string> GetAvailableResources() => new[] { "audio.mp3" };
        public void Dispose() { }
    }
}
