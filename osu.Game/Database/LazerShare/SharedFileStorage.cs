// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.Platform;

namespace osu.Game.Database.LazerShare
{
    /// <summary>
    /// TumThai: wraps TumThai's own <c>files/</c> <see cref="Storage"/> with strictly read-only fallback lookups into
    /// shared osu!lazer / fork <c>files/</c> folders when hard links cannot cross drives (e.g. <c>D:\</c> → <c>C:\</c>).
    /// </summary>
    /// <remarks>
    /// All writes, moves and deletions target TumThai's own local <c>files/</c> folder exclusively; external folders are
    /// never modified or deleted from.
    /// </remarks>
    public class SharedFileStorage : Storage
    {
        private const string sources_relative_path = @"lazer-share-sources.txt";

        private static readonly StringComparison path_comparison =
            OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        private static readonly StringComparer path_comparer =
            OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

        private static readonly ConcurrentDictionary<string, string[]> cached_sources = new ConcurrentDictionary<string, string[]>(path_comparer);
        private static readonly object register_lock = new object();

        private readonly Storage rootStorage;
        private readonly Storage localFiles;
        private readonly string localBasePath;

        public static SharedFileStorage ForFiles(Storage rootStorage, Storage? localFiles = null) =>
            new SharedFileStorage(rootStorage, localFiles ?? rootStorage.GetStorageForDirectory(@"files"));

        public SharedFileStorage(Storage rootStorage, Storage localFiles)
            : base(localFiles.GetFullPath(string.Empty))
        {
            this.rootStorage = rootStorage;
            this.localFiles = localFiles;
            localBasePath = normalizeDir(localFiles.GetFullPath(string.Empty));
        }

        /// <summary>
        /// Records an external lazer/fork <c>files/</c> directory as a read-only fallback source for <paramref name="rootStorage"/>.
        /// </summary>
        public static void RegisterSource(Storage rootStorage, string externalFilesPath)
        {
            if (string.IsNullOrWhiteSpace(externalFilesPath) || !Directory.Exists(externalFilesPath))
                return;

            string normalizedExternal;

            try
            {
                normalizedExternal = normalizeDir(externalFilesPath);
            }
            catch
            {
                return;
            }

            string rootKey = getEffectiveRootPath(rootStorage);
            string ownFiles = normalizeDir(Path.Combine(rootKey, @"files"));

            if (string.Equals(normalizedExternal, ownFiles, path_comparison))
                return;

            lock (register_lock)
            {
                var current = loadSourcesFromDisk(rootKey).ToList();

                if (!current.Any(existing => string.Equals(existing, normalizedExternal, path_comparison)))
                {
                    current.Add(normalizedExternal);
                    saveSourcesToDisk(rootStorage, rootKey, current);
                }

                cached_sources[rootKey] = current.ToArray();
            }
        }

        /// <summary>
        /// Returns all external <c>files/</c> directories registered for <paramref name="rootStorage"/>.
        /// </summary>
        public static IReadOnlyList<string> GetRegisteredSources(Storage rootStorage)
        {
            string rootKey = getEffectiveRootPath(rootStorage);
            return cached_sources.GetOrAdd(rootKey, loadSourcesFromDisk);
        }

        public override bool Exists(string path)
        {
            if (existsLocally(path))
                return true;

            return tryResolveExternalReadPath(path) != null;
        }

        public override bool ExistsDirectory(string path)
        {
            if (isInsideLocalOrRelative(path) && localFiles.ExistsDirectory(toLocalRelative(path)))
                return true;

            foreach (string extRoot in GetRegisteredSources(rootStorage))
            {
                string? candidate = tryCombineInside(extRoot, path);
                if (candidate != null && Directory.Exists(candidate))
                    return true;
            }

            return false;
        }

        public override void DeleteDirectory(string path)
        {
            if (isInsideLocalOrRelative(path))
                localFiles.DeleteDirectory(toLocalRelative(path));
        }

        public override void Delete(string path)
        {
            // Never delete from external shared lazer/fork folders.
            if (isInsideLocalOrRelative(path))
                localFiles.Delete(toLocalRelative(path));
        }

        public override IEnumerable<string> GetDirectories(string path) =>
            localFiles.GetDirectories(toLocalRelative(path));

        public override IEnumerable<string> GetFiles(string path, string pattern = "*") =>
            localFiles.GetFiles(toLocalRelative(path), pattern);

        public override void Move(string from, string to) =>
            localFiles.Move(toLocalRelative(from), toLocalRelative(to));

        public override string GetFullPath(string path, bool createIfNotExisting = false)
        {
            if (createIfNotExisting)
                return localFiles.GetFullPath(toLocalRelative(path), true);

            if (isInsideLocalOrRelative(path))
            {
                string localRel = toLocalRelative(path);
                string localFull = localFiles.GetFullPath(localRel, false);

                if (File.Exists(localFull) || Directory.Exists(localFull))
                    return localFull;

                string? extMatch = tryResolveExternalReadPath(localRel);
                if (extMatch != null)
                    return extMatch;

                return localFull;
            }

            string? externalRooted = tryResolveExternalReadPath(path);
            if (externalRooted != null)
                return externalRooted;

            // Let localFiles throw its standard traversal ArgumentException for unknown rooted paths.
            return localFiles.GetFullPath(path, false);
        }

        public override Stream? GetStream(string path, FileAccess access = FileAccess.Read, FileMode mode = FileMode.OpenOrCreate)
        {
            if (access != FileAccess.Read)
                return localFiles.GetStream(toLocalRelative(path), access, mode);

            if (existsLocally(path))
                return localFiles.GetStream(toLocalRelative(path), FileAccess.Read, mode);

            string? extPath = tryResolveExternalReadPath(path);

            if (extPath != null && File.Exists(extPath))
                return new FileStream(extPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            return null;
        }

        public override Storage GetStorageForDirectory(string path) =>
            localFiles.GetStorageForDirectory(toLocalRelative(path));

        public override bool OpenFileExternally(string filename) =>
            localFiles.OpenFileExternally(toLocalRelative(filename));

        public override bool PresentFileExternally(string filename) =>
            localFiles.PresentFileExternally(toLocalRelative(filename));

        private bool existsLocally(string path) =>
            isInsideLocalOrRelative(path) && localFiles.Exists(toLocalRelative(path));

        private bool isInsideLocalOrRelative(string path)
        {
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path))
                return true;

            try
            {
                string full = Path.GetFullPath(path);
                return string.Equals(full, localBasePath, path_comparison)
                       || full.StartsWith(localBasePath + Path.DirectorySeparatorChar, path_comparison);
            }
            catch
            {
                return false;
            }
        }

        private string toLocalRelative(string path)
        {
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path))
                return path;

            string full = Path.GetFullPath(path);

            if (string.Equals(full, localBasePath, path_comparison))
                return string.Empty;

            string prefix = localBasePath + Path.DirectorySeparatorChar;
            return full.StartsWith(prefix, path_comparison) ? full[prefix.Length..] : path;
        }

        private string? tryResolveExternalReadPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;

            var sources = GetRegisteredSources(rootStorage);
            if (sources.Count == 0)
                return null;

            if (Path.IsPathRooted(path))
            {
                string full;

                try
                {
                    full = Path.GetFullPath(path);
                }
                catch
                {
                    return null;
                }

                foreach (string extRoot in sources)
                {
                    if (full.StartsWith(extRoot + Path.DirectorySeparatorChar, path_comparison) && File.Exists(full))
                        return full;
                }

                return null;
            }

            foreach (string extRoot in sources)
            {
                string? candidate = tryCombineInside(extRoot, path);
                if (candidate != null && File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        private static string? tryCombineInside(string baseDir, string relativePath)
        {
            try
            {
                string normalized = relativePath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
                string combined = Path.GetFullPath(Path.Combine(baseDir, normalized));

                if (string.Equals(combined, baseDir, path_comparison)
                    || combined.StartsWith(baseDir + Path.DirectorySeparatorChar, path_comparison))
                {
                    return combined;
                }
            }
            catch
            {
            }

            return null;
        }

        private static string getEffectiveRootPath(Storage rootStorage)
        {
            string baseRoot = normalizeDir(rootStorage.GetFullPath(string.Empty));

            // DrawableStoryboard passes host.Storage (the default folder containing storage.ini) rather than OsuStorage.
            // Follow storage.ini FullPath when sources.txt isn't in baseRoot so custom TumThai storage locations still resolve.
            if (!File.Exists(Path.Combine(baseRoot, sources_relative_path)))
            {
                string ini = Path.Combine(baseRoot, @"storage.ini");

                if (File.Exists(ini))
                {
                    try
                    {
                        foreach (string line in File.ReadLines(ini))
                        {
                            int eq = line.IndexOf('=');
                            if (eq < 0 || !line[..eq].Trim().Equals(@"FullPath", StringComparison.OrdinalIgnoreCase))
                                continue;

                            string redirected = line[(eq + 1)..].Trim();
                            if (!string.IsNullOrEmpty(redirected) && Directory.Exists(redirected))
                                return normalizeDir(redirected);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return baseRoot;
        }

        private static string[] loadSourcesFromDisk(string rootPath)
        {
            try
            {
                string file = Path.Combine(rootPath, sources_relative_path);
                if (!File.Exists(file))
                    return Array.Empty<string>();

                var results = new List<string>();

                foreach (string raw in File.ReadAllLines(file))
                {
                    string trimmed = raw.Trim();
                    if (string.IsNullOrEmpty(trimmed))
                        continue;

                    try
                    {
                        string norm = normalizeDir(trimmed);
                        if (!results.Any(r => string.Equals(r, norm, path_comparison)))
                            results.Add(norm);
                    }
                    catch
                    {
                    }
                }

                return results.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private static void saveSourcesToDisk(Storage rootStorage, string rootPath, IReadOnlyCollection<string> sources)
        {
            try
            {
                using (var stream = rootStorage.CreateFileSafely(sources_relative_path))
                using (var writer = new StreamWriter(stream))
                {
                    foreach (string s in sources)
                        writer.WriteLine(s);
                }
            }
            catch
            {
                try
                {
                    Directory.CreateDirectory(rootPath);
                    File.WriteAllLines(Path.Combine(rootPath, sources_relative_path), sources);
                }
                catch
                {
                }
            }
        }

        private static string normalizeDir(string path) =>
            Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
