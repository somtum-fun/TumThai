// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace osu.Game.Database.LazerShare
{
    /// <summary>
    /// TumThai: an osu!lazer (or lazer-based fork) data folder on this computer (its <c>client.realm</c> and <c>files/</c>). TumThai only ever reads it.
    /// </summary>
    public class LazerInstall
    {
        public const string DATABASE_FILENAME = @"client.realm";

        private static readonly string[] known_client_folder_names =
        {
            @"osu",
            @"osu-lazer",
            @"osu-tachyon",
            @"tachyon",
            @"torii",
            @"torii-osu",
            @"osu-torii",
            @"g0v0",
            @"osu-g0v0",
            @"morasooma",
            @"Morasooma",
            @"mosu",
            @"osu-morasooma",
            @"nekosu",
            @"osu-nekosu",
            @"osu-relazer",
            @"relazer",
        };

        private static readonly string[] own_folder_names =
        {
            @"TumThai",
            @"TumThaiDev",
            @"TumThaiFreedomdive",
            @"tumthai",
            @"tumthai-dev",
            @"tumthai-fd",
        };

        /// <summary>
        /// The folder the client was installed with (where its <c>storage.ini</c> is).
        /// </summary>
        public readonly string Root;

        /// <summary>
        /// Where the client actually keeps its data: <see cref="Root"/>, or the folder its <c>storage.ini</c> moved it to.
        /// </summary>
        public readonly string DataPath;

        /// <summary>
        /// Human-friendly name inferred from the install/data folder (<c>osu!lazer</c>, <c>osu!(tachyon)</c>, <c>Torii</c>, <c>g0v0</c>, or folder basename).
        /// </summary>
        public string DisplayName { get; }

        public string DatabasePath => Path.Combine(DataPath, DATABASE_FILENAME);

        public string FilesPath => Path.Combine(DataPath, @"files");

        private LazerInstall(string root, string dataPath)
        {
            Root = root;
            DataPath = dataPath;
            DisplayName = inferDisplayName(root, dataPath);
        }

        /// <summary>
        /// Default folders for osu!lazer and common lazer-based forks (<c>osu</c>, <c>osu-tachyon</c>, <c>torii</c>, <c>g0v0</c>, ...),
        /// keeping stock <c>osu!lazer</c> first, given the host's user storage paths.
        /// </summary>
        public static IEnumerable<string> DefaultFolders(IEnumerable<string> userStoragePaths)
        {
            var roots = expandStorageRoots(userStoragePaths);
            var seen = new List<string>();

            IEnumerable<string> yieldUnique(IEnumerable<string> candidates)
            {
                foreach (string candidate in candidates)
                {
                    if (string.IsNullOrWhiteSpace(candidate))
                        continue;

                    if (seen.Any(s => IsSamePathString(s, candidate)))
                        continue;

                    seen.Add(candidate);
                    yield return candidate;
                }
            }

            return yieldUnique(enumerateCandidates(roots)).ToList();
        }

        private static IEnumerable<string> enumerateCandidates(IReadOnlyList<string> roots)
        {
            // Stock osu!lazer first (including Linux Flatpak & Snap packages when a standard XDG .local/share root is present).
            foreach (string root in roots)
            {
                yield return Path.Combine(root, @"osu");

                string? linuxHome = tryGetLinuxHomeFromLocalShare(root);

                if (linuxHome != null)
                {
                    yield return Path.Combine(linuxHome, @".var", @"app", @"sh.ppy.osu", @"data", @"osu");
                    yield return Path.Combine(linuxHome, @"snap", @"osu", @"current", @".local", @"share", @"osu");
                }
            }

            // Known lazer-based forks next.
            foreach (string folderName in known_client_folder_names.Skip(1))
            {
                foreach (string root in roots)
                    yield return Path.Combine(root, folderName);
            }

            // Generic 1-level sibling discovery: automatically finds any other lazer-based fork in %AppData%, %LocalAppData%, or ~/.local/share
            // that contains client.realm + files/ (or a storage.ini pointing to one), excluding TumThai's own folders.
            foreach (string root in roots)
            {
                if (!Directory.Exists(root))
                    continue;

                string[] subdirs;

                try
                {
                    subdirs = Directory.GetDirectories(root);
                }
                catch
                {
                    continue;
                }

                foreach (string subdir in subdirs)
                {
                    string leaf = getFolderLeafName(subdir);
                    if (string.IsNullOrEmpty(leaf) || own_folder_names.Any(own => leaf.Equals(own, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    if (File.Exists(Path.Combine(subdir, DATABASE_FILENAME)) || File.Exists(Path.Combine(subdir, @"storage.ini")))
                        yield return subdir;
                }
            }
        }

        private static List<string> expandStorageRoots(IEnumerable<string> userStoragePaths)
        {
            var roots = new List<string>();

            void addRoot(string? path)
            {
                if (string.IsNullOrWhiteSpace(path))
                    return;

                if (!roots.Any(r => IsSamePathString(r, path)))
                    roots.Add(path);
            }

            string? winRoaming = OperatingSystem.IsWindows()
                ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
                : null;
            string? winLocal = OperatingSystem.IsWindows()
                ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                : null;

            foreach (string path in userStoragePaths)
            {
                addRoot(path);

                // Velopack-installed forks on Windows sometimes store or point storage.ini under %LocalAppData% while WindowsGameHost yields %AppData% (Roaming).
                if (OperatingSystem.IsWindows() && !string.IsNullOrEmpty(winRoaming) && !string.IsNullOrEmpty(winLocal) && IsSameFolder(path, winRoaming))
                    addRoot(winLocal);

                string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                if (string.Equals(Path.GetFileName(trimmed), @"Roaming", StringComparison.OrdinalIgnoreCase))
                {
                    string? parent = Path.GetDirectoryName(trimmed);
                    if (!string.IsNullOrEmpty(parent))
                        addRoot(Path.Combine(parent, @"Local"));
                }
            }

            return roots;
        }

        private static string? tryGetLinuxHomeFromLocalShare(string storageRoot)
        {
            string trimmed = storageRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (!string.Equals(Path.GetFileName(trimmed), @"share", StringComparison.Ordinal))
                return null;

            string? dotLocal = Path.GetDirectoryName(trimmed);

            if (string.IsNullOrEmpty(dotLocal) || !string.Equals(Path.GetFileName(dotLocal), @".local", StringComparison.Ordinal))
                return null;

            string? home = Path.GetDirectoryName(dotLocal);
            return string.IsNullOrEmpty(home) ? null : home;
        }

        /// <summary>
        /// All lazer / lazer-fork installs found in <paramref name="folders"/> that aren't <paramref name="ownDataPath"/> (TumThai's own folder),
        /// deduplicated by <see cref="DataPath"/>.
        /// </summary>
        public static IReadOnlyList<LazerInstall> DetectAll(IEnumerable<string> folders, string? ownDataPath)
        {
            var found = new List<LazerInstall>();

            foreach (string folder in folders)
            {
                var install = FromFolder(folder);

                if (install == null || IsSameFolder(install.DataPath, ownDataPath) || IsSameFolder(install.Root, ownDataPath))
                    continue;

                if (found.Any(existing => IsSameFolder(existing.DataPath, install.DataPath)))
                    continue;

                found.Add(install);
            }

            return found;
        }

        /// <summary>
        /// The first osu!lazer or fork install found in <paramref name="folders"/> that isn't <paramref name="ownDataPath"/> (TumThai's own folder).
        /// </summary>
        public static LazerInstall? Detect(IEnumerable<string> folders, string? ownDataPath) =>
            DetectAll(folders, ownDataPath).FirstOrDefault();

        /// <summary>
        /// The osu!lazer or fork install in <paramref name="folder"/> (its install folder or its data folder), if there is one.
        /// </summary>
        public static LazerInstall? FromFolder(string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return null;

            string dataPath = readCustomDataPath(folder) ?? folder;

            if (!File.Exists(Path.Combine(dataPath, DATABASE_FILENAME)) || !Directory.Exists(Path.Combine(dataPath, @"files")))
                return null;

            return new LazerInstall(folder, dataPath);
        }

        /// <summary>
        /// Whether <paramref name="folder"/> is a known lazer/fork folder (install or data). TumThai refuses to use one as its own.
        /// </summary>
        public static bool IsLazerFolder(string folder, IEnumerable<string> knownLazerFolders)
        {
            foreach (string known in knownLazerFolders)
            {
                var install = FromFolder(known);

                if (install != null && (IsSameFolder(folder, install.Root) || IsSameFolder(folder, install.DataPath)))
                    return true;
            }

            return false;
        }

        public static bool IsSameFolder(string? a, string? b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
                return false;

            try
            {
                return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsSamePathString(string a, string b)
        {
            if (IsSameFolder(a, b))
                return true;

            return string.Equals(a.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                b.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }

        private static string inferDisplayName(string root, string dataPath)
        {
            string? matched = matchKnownClientName(root) ?? matchKnownClientName(dataPath);
            if (matched != null)
                return matched;

            string rootName = getFolderLeafName(root);
            if (!string.IsNullOrEmpty(rootName))
                return rootName;

            string dataName = getFolderLeafName(dataPath);
            return !string.IsNullOrEmpty(dataName) ? dataName : @"osu!lazer";
        }

        private static string? matchKnownClientName(string path)
        {
            string leaf = getFolderLeafName(path);

            if (string.IsNullOrEmpty(leaf))
                return null;

            if (leaf.Equals(@"osu", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals(@"osu-lazer", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals(@"osu!lazer", StringComparison.OrdinalIgnoreCase))
                return @"osu!lazer";

            if (leaf.Contains(@"tachyon", StringComparison.OrdinalIgnoreCase))
                return @"osu!(tachyon)";

            if (leaf.Contains(@"torii", StringComparison.OrdinalIgnoreCase))
                return @"Torii";

            if (leaf.Contains(@"g0v0", StringComparison.OrdinalIgnoreCase))
                return @"g0v0";

            if (leaf.Contains(@"morasooma", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals(@"mosu", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals(@"osu-mosu", StringComparison.OrdinalIgnoreCase))
                return @"Morasooma";

            if (leaf.Contains(@"nekosu", StringComparison.OrdinalIgnoreCase))
                return @"Nekosu";

            if (leaf.Contains(@"relazer", StringComparison.OrdinalIgnoreCase))
                return @"osu!relazer";

            return null;
        }

        private static string getFolderLeafName(string path) =>
            Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        // osu!lazer's storage.ini ("FullPath = <folder>") when its data was moved elsewhere.
        private static string? readCustomDataPath(string folder)
        {
            try
            {
                string ini = Path.Combine(folder, @"storage.ini");

                if (!File.Exists(ini))
                    return null;

                foreach (string line in File.ReadLines(ini))
                {
                    int equals = line.IndexOf('=');

                    if (equals < 0 || !line[..equals].Trim().Equals(@"FullPath", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string path = line[(equals + 1)..].Trim();
                    return Directory.Exists(path) ? path : null;
                }
            }
            catch
            {
            }

            return null;
        }

        public override string ToString() => DataPath;
    }
}
