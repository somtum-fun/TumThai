// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace osu.Game.Screens.Menu
{
    internal static class LazerAppImage
    {
        private static string? tool => File.Exists("/usr/bin/unsquashfs") ? "/usr/bin/unsquashfs"
            : File.Exists("/bin/unsquashfs") ? "/bin/unsquashfs" : null;

        // Read a type 2 AppImage as data. Never invoke AppRun or the selected executable.
        internal static Stream? Open(string path, bool allowExternalTool = true)
        {
            if (!Path.IsPathFullyQualified(path))
                return null;

            using var file = File.OpenRead(path);
            byte[] prefix = new byte[Math.Min(file.Length, 4 * 1024 * 1024)];
            file.ReadExactly(prefix);
            if (prefix.Length < 96 || !prefix.AsSpan(0, 4).SequenceEqual("\u007fELF"u8) || !prefix.AsSpan(8, 3).SequenceEqual("AI\u0002"u8))
                return null;

            for (int i = 11; i <= prefix.Length - 96; i++)
            {
                if (!prefix.AsSpan(i, 4).SequenceEqual("hsqs"u8) || prefix[i + 28] != 4 || prefix[i + 29] != 0)
                    continue;

                var header = prefix.AsSpan(i, 96);
                if (BinaryPrimitives.ReadUInt16LittleEndian(header[20..]) == 1)
                {
                    try
                    {
                        var reader = new LazerSquashReader(file, i, header);
                        return reader.ReadResources(BinaryPrimitives.ReadUInt64LittleEndian(header[32..]));
                    }
                    catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or OverflowException)
                    {
                        // Other package layouts can still use the system reader.
                    }
                }

                if (!allowExternalTool || tool is not { } executable)
                    return null;

                string offset = i.ToString(CultureInfo.InvariantCulture);
                using var listing = run(executable, ["-ls", "-o", offset, path], 2 * 1024 * 1024);
                if (listing == null)
                    return null;

                var entries = new HashSet<string>(Encoding.UTF8.GetString(listing.GetBuffer(), 0, (int)listing.Length).Split('\n'));
                foreach (string entry in entries)
                {
                    const string name = "osu.Game.Resources.dll";
                    const string root = "squashfs-root/";
                    if (!entry.StartsWith(root, StringComparison.Ordinal) || !entry.EndsWith("/" + name, StringComparison.Ordinal))
                        continue;

                    string directory = entry[..^name.Length];
                    if (entries.Contains(directory + "osu.Game.dll") && (entries.Contains(directory + "osu!") || entries.Contains(directory + "osu")))
                        return run(executable, ["-cat", "-no-wildcards", "-processors", "2", "-o", offset, path, entry[root.Length..]], 256 * 1024 * 1024);
                }

                break;
            }

            return null;
        }

        private static MemoryStream? run(string executable, string[] arguments, int limit)
        {
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true };
            start.Environment.Remove("LD_LIBRARY_PATH");
            foreach (string arg in arguments)
                start.ArgumentList.Add(arg);

            using var process = Process.Start(start);
            if (process == null)
                return null;

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            using var registration = timeout.Token.Register(() =>
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            });

            var result = new MemoryStream();
            byte[] buffer = new byte[81920];
            int count;
            while ((count = process.StandardOutput.BaseStream.Read(buffer)) > 0)
            {
                if (result.Length + count > limit)
                {
                    timeout.Cancel();
                    result.Dispose();
                    return null;
                }

                result.Write(buffer, 0, count);
            }

            process.WaitForExit();
            if (process.ExitCode != 0 || timeout.IsCancellationRequested)
            {
                result.Dispose();
                return null;
            }

            result.Position = 0;
            return result;
        }
    }
}
