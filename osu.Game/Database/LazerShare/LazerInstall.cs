// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace osu.Game.Database.LazerShare
{
    /// <summary>
    /// TumThai: an osu!lazer data folder on this computer (its <c>client.realm</c> and <c>files/</c>). TumThai only ever reads it.
    /// </summary>
    public class LazerInstall
    {
        public const string DATABASE_FILENAME = @"client.realm";

        /// <summary>
        /// The folder osu!lazer was installed with (where its <c>storage.ini</c> is).
        /// </summary>
        public readonly string Root;

        /// <summary>
        /// Where osu!lazer actually keeps its data: <see cref="Root"/>, or the folder its <c>storage.ini</c> moved it to.
        /// </summary>
        public readonly string DataPath;

        public string DatabasePath => Path.Combine(DataPath, DATABASE_FILENAME);

        public string FilesPath => Path.Combine(DataPath, @"files");

        private LazerInstall(string root, string dataPath)
        {
            Root = root;
            DataPath = dataPath;
        }

        /// <summary>
        /// osu!lazer's default folders on this computer (<c>%AppData%\osu</c>, <c>~/.local/share/osu</c>, ...), given the host's user storage paths.
        /// On Linux this also includes the Flatpak and Snap locations, which a sandboxed osu!lazer keeps outside this process's user storage paths.
        /// </summary>
        public static IEnumerable<string> DefaultFolders(IEnumerable<string> userStoragePaths)
        {
            IEnumerable<string> folders = userStoragePaths.Select(p => Path.Combine(p, @"osu"));

            if (OperatingSystem.IsLinux())
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                if (!string.IsNullOrEmpty(home))
                {
                    folders = folders
                              .Append(Path.Combine(home, @".var", @"app", @"sh.ppy.osu", @"data", @"osu")) // Flatpak (sandbox XDG_DATA_HOME)
                              .Append(Path.Combine(home, @"snap", @"osu", @"current", @".local", @"share", @"osu")); // Snap
                }
            }

            return folders.Distinct();
        }

        /// <summary>
        /// The first osu!lazer install found in <paramref name="folders"/> that isn't <paramref name="ownDataPath"/> (TumThai's own folder).
        /// </summary>
        public static LazerInstall? Detect(IEnumerable<string> folders, string? ownDataPath)
        {
            foreach (string folder in folders)
            {
                var install = FromFolder(folder);

                if (install != null && !IsSameFolder(install.DataPath, ownDataPath) && !IsSameFolder(install.Root, ownDataPath))
                    return install;
            }

            return null;
        }

        /// <summary>
        /// The osu!lazer install in <paramref name="folder"/> (its install folder or its data folder), if there is one.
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
        /// Whether <paramref name="folder"/> is an osu!lazer folder (install or data). TumThai refuses to use one as its own.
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
