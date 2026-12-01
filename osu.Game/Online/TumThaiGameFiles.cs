// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using osu.Framework.IO.Network;
using osu.Framework.Logging;

namespace osu.Game.Online
{
    /// <summary>
    /// TumThai: one digest over the game's own files, so a TomYum server can tell a release as it was shipped from one
    /// whose files were changed. The files are the ones next to the game: every <c>osu*.dll</c> (the game, its rulesets,
    /// the framework), the game's own <c>tumthai.dll</c>, any <c>tumthai.*.dll</c> shipped with it, and its
    /// <c>.runtimeconfig.json</c> and <c>.deps.json</c>. Each
    /// is hashed (SHA-256) into a line <c>name:hash</c>; the lines, sorted, are hashed again. A game file that was loaded
    /// from somewhere else (a copy with the same name) adds a <c>loaded/</c> line, so it changes the digest too.
    /// scripts/tumthai-files.py works the same out for each release, from its published files.
    /// <para>Android keeps its files packed inside the app: nothing is sent there (<see cref="Current"/> is null).</para>
    /// </summary>
    public static class TumThaiGameFiles
    {
        /// <summary>The digest, with a score token request.</summary>
        public const string PARAMETER = @"files_hash";

        /// <summary>The custom rulesets loaded (<c>assembly:sha256</c>, comma separated), with a score token request.</summary>
        public const string CUSTOM_PARAMETER = @"custom_rulesets";

        /// <summary>The digest at sign-in.</summary>
        public const string HEADER = @"X-TumThai-Files";

        private const string entry_name = @"tumthai";

        /// <summary>The digest of the files as they are now (read again each time), or null where they can't be read.</summary>
        public static string? Current()
        {
            try
            {
                return Compute(AppContext.BaseDirectory, entry_name, AppDomain.CurrentDomain.GetAssemblies());
            }
            catch (Exception e)
            {
                Logger.Log($@"TumThai couldn't read its game files: {e.Message}", LoggingTarget.Network);
                return null;
            }
        }

        private static string? atStartup;
        private static bool startupDone;

        /// <summary>The digest worked out once (for sign-in, which happens often).</summary>
        public static string? AtStartup()
        {
            if (!startupDone)
            {
                atStartup = Current();
                startupDone = true;
            }

            return atStartup;
        }

        /// <summary>
        /// The digest of the game files in <paramref name="directory"/>, plus game files of the same names loaded from
        /// elsewhere among <paramref name="loaded"/>; null when the game's own dll isn't there (Android).
        /// </summary>
        public static string? Compute(string directory, string entryName, IEnumerable<Assembly> loaded)
        {
            directory = Path.GetFullPath(directory);
            var lines = new List<string>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string path in Directory.EnumerateFiles(directory))
            {
                string name = Path.GetFileName(path);
                if (!IsGameFile(name, entryName))
                    continue;

                names.Add(name);
                lines.Add($@"{name.ToLowerInvariant()}:{sha256(path)}");
            }

            if (!names.Contains(entryName + @".dll"))
                return null;

            foreach (string location in loadedFrom(loaded))
            {
                string name = Path.GetFileName(location);
                if (!names.Contains(name) || isIn(location, directory))
                    continue;

                lines.Add($@"loaded/{name.ToLowerInvariant()}:{sha256(location)}");
            }

            lines.Sort(StringComparer.Ordinal);
            return hex(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
        }

        /// <summary>
        /// The custom rulesets loaded (game rulesets from outside the game's folder), as <c>assembly:sha256</c>, comma
        /// separated; null when there are none.
        /// </summary>
        public static string? CustomRulesets()
        {
            try
            {
                string directory = Path.GetFullPath(AppContext.BaseDirectory);
                var parts = loadedFrom(AppDomain.CurrentDomain.GetAssemblies())
                            .Where(l => Path.GetFileName(l).StartsWith(@"osu.Game.Rulesets.", StringComparison.OrdinalIgnoreCase) && !isIn(l, directory))
                            .Select(l => $@"{Path.GetFileNameWithoutExtension(l)}:{sha256(l)}")
                            .Distinct()
                            .OrderBy(p => p, StringComparer.Ordinal)
                            .ToList();

                if (parts.Count == 0)
                    return null;

                string joined = string.Join(',', parts);
                return joined.Length > 4000 ? joined[..4000] : joined;
            }
            catch (Exception e)
            {
                Logger.Log($@"TumThai couldn't read its custom rulesets: {e.Message}", LoggingTarget.Network);
                return null;
            }
        }

        /// <summary>Adds the digest and the custom rulesets to a score token request (on a TomYum server).</summary>
        public static void AddTo(WebRequest request)
        {
            if (!TumThaiClient.IsTomYumServer)
                return;

            if (Current() is string files)
                request.AddParameter(PARAMETER, files);
            if (CustomRulesets() is string custom)
                request.AddParameter(CUSTOM_PARAMETER, custom);
        }

        /// <summary>Whether <paramref name="name"/>, a file next to the game, is one of the game's own.</summary>
        public static bool IsGameFile(string name, string entryName)
        {
            if (name.StartsWith(@"osu", StringComparison.OrdinalIgnoreCase) && name.EndsWith(@".dll", StringComparison.OrdinalIgnoreCase))
                return true;

            if (name.StartsWith(entryName + @".", StringComparison.OrdinalIgnoreCase) && name.EndsWith(@".dll", StringComparison.OrdinalIgnoreCase))
                return true;

            return string.Equals(name, entryName + @".dll", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(name, entryName + @".runtimeconfig.json", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(name, entryName + @".deps.json", StringComparison.OrdinalIgnoreCase);
        }

        private static IEnumerable<string> loadedFrom(IEnumerable<Assembly> assemblies)
        {
            foreach (var assembly in assemblies)
            {
                string location;

                try
                {
                    if (assembly.IsDynamic)
                        continue;

                    location = assembly.Location;
                }
                catch (NotSupportedException)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(location) && File.Exists(location))
                    yield return Path.GetFullPath(location);
            }
        }

        private static bool isIn(string path, string directory)
            => string.Equals(Path.GetDirectoryName(path)?.TrimEnd(Path.DirectorySeparatorChar), directory.TrimEnd(Path.DirectorySeparatorChar),
                OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

        private static string sha256(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return hex(SHA256.HashData(stream));
        }

        private static string hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
