// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using osu.Framework.IO.Network;
using osu.Framework.Logging;

namespace osu.Game.Online
{
    /// <summary>
    /// What a platform can tell <see cref="TumThaiClient"/> about the machine (osu.Desktop and osu.Android set it).
    /// </summary>
    public interface ITumThaiMachineInfo
    {
        /// <summary>osu!(stable)'s uninstall id on this machine (Windows: <c>HKCU\Software\osu!\UninstallID</c>), or null.</summary>
        string? StableUninstallId { get; }

        /// <summary>
        /// The operating system's id for this machine (Windows: <c>MachineGuid</c>, Linux: <c>/etc/machine-id</c>,
        /// macOS: <c>IOPlatformUUID</c>, Android: <c>ANDROID_ID</c>), or null.
        /// </summary>
        string? MachineId { get; }
    }

    /// <summary>
    /// TumThai's machine hashes, sent to a TomYum server on every request (its sign-in included) as the
    /// <see cref="HEADER"/> header, in osu!(stable)'s client hash format:
    /// <c>md5(install path):adapters:md5(adapters):md5(md5(uninstall id)):md5(md5(machine id)):</c>.
    /// The server uses them as stable uses its own: to tell TumThai from other lazer clients, and to refuse an
    /// account on the machine of a restricted or banned one. On Windows the adapters and (with stable installed)
    /// the uninstall id are the values stable sends too, so a lazer account is matched against stable ones.
    /// Only hashes leave the machine. Nothing is sent to a server that isn't TomYum (<see cref="IsTomYumServer"/>).
    /// </summary>
    public static class TumThaiClient
    {
        public const string HEADER = @"X-TumThai-Client";

        /// <summary>
        /// What this build understands beyond osu!lazer, for a TomYum server to send it: <c>playstyles</c>, the website's
        /// extra playstyles (<see cref="osu.Game.Online.API.Requests.Responses.APIPlayStyle"/>). Other clients get osu!lazer's own.
        /// </summary>
        public const string FEATURES_HEADER = @"X-TumThai-Features";

        /// <summary>
        /// TumThai: the enabled apps that can tap the screen for the player (Android accessibility services with the
        /// "Perform Gestures" capability: auto-tappers and macro apps), comma separated. The server doesn't submit scores
        /// while one is on, so a play is unranked; sent only when there is one.
        /// </summary>
        public const string GESTURES_HEADER = @"X-TumThai-Gestures";

        /// <summary>The platform's list of such apps (set on Android; null elsewhere).</summary>
        public static Func<System.Collections.Generic.IReadOnlyList<string>>? GestureServices { get; set; }

        private static string? gesturesValue;
        private static long? gesturesCheckedAt;

        /// <summary>The enabled gesture apps as the header's value, or null when there are none (checked at most every 2 s).</summary>
        /// <summary>Forgets the last check (tests).</summary>
        public static void ResetGestureCheck()
        {
            gesturesCheckedAt = null;
            gesturesValue = null;
        }

        public static string? CurrentGestureServices()
        {
            if (GestureServices == null)
                return null;

            long now = Environment.TickCount64;
            if (gesturesCheckedAt is long checkedAt && now - checkedAt < 2000)
                return gesturesValue;

            gesturesCheckedAt = now;
            string? names;

            try
            {
                names = string.Join(@",", GestureServices().Select(n => new string(n.Where(c => !char.IsControl(c) && c != ',').ToArray()).Trim()).Where(n => n.Length > 0));
            }
            catch (Exception e)
            {
                Logger.Error(e, @"TumThai: couldn't list the accessibility apps that can tap the screen");
                names = null;
            }

            gesturesValue = string.IsNullOrEmpty(names) ? null : names.Length > 400 ? names[..400] : names;
            return gesturesValue;
        }

        public const string FEATURES = @"playstyles";

        /// <summary>
        /// Whether the server TumThai is connected to is a TomYum server: the built-in one, or a private
        /// server profile not marked as another kind of server. Off, TumThai is a plain lazer client there.
        /// </summary>
        public static bool IsTomYumServer { get; set; } = true;

        /// <summary>The platform's machine details; null leaves the uninstall id to TumThai's own and the machine id empty.</summary>
        public static ITumThaiMachineInfo? Machine { get; set; }

        /// <summary>Where TumThai keeps its own install id (set by the game once its storage is ready).</summary>
        public static string? InstallIdPath { get; set; }

        private static readonly object hashes_lock = new object();
        private static string? hashes;

        /// <summary>The header's value, or null when nothing is to be sent (not a TomYum server).</summary>
        public static string? Hashes
        {
            get
            {
                if (!IsTomYumServer)
                    return null;

                lock (hashes_lock)
                    return hashes ??= compute();
            }
        }

        /// <summary>Forgets the worked-out value, so the next use works it out again (tests).</summary>
        public static void ResetHashes()
        {
            lock (hashes_lock)
                hashes = null;
        }

        /// <summary>Adds the header to <paramref name="request"/> (when connected to a TomYum server).</summary>
        public static void AddTo(WebRequest request)
        {
            if (Hashes is string value)
            {
                request.AddHeader(HEADER, value);
                request.AddHeader(FEATURES_HEADER, FEATURES);

                if (CurrentGestureServices() is string gestures)
                    request.AddHeader(GESTURES_HEADER, gestures);
            }
        }

        private static string compute()
        {
            string path = md5(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLowerInvariant());
            string adapters = adapterList();
            string uninstall = md5(md5(safe(() => Machine?.StableUninstallId) ?? installId()));
            string? machineId = safe(() => Machine?.MachineId);
            string machine = string.IsNullOrWhiteSpace(machineId) ? string.Empty : md5(md5(machineId.Trim()));

            return $@"{path}:{adapters}:{md5(adapters)}:{uninstall}:{machine}:";
        }

        /// <summary>The network adapters' addresses, each followed by a dot, as osu!(stable) lists them (or empty when the OS hides every MAC).</summary>
        private static string adapterList()
        {
            try
            {
                return CollapseDotOnlyAdapters(string.Concat(NetworkInterface.GetAllNetworkInterfaces().Select(n => n.GetPhysicalAddress() + @".")));
            }
            catch (Exception)
            {
                // Android and sandboxed platforms may not list them.
                return string.Empty;
            }
        }

        /// <summary>
        /// Android 11+, iOS, and MAC-restricted sandboxes list interfaces with empty physical addresses (<c>"......"</c>);
        /// return empty so unrelated devices with the same interface count don't share an adapters hash, while preserving
        /// osu!(stable)'s exact string whenever at least one hardware address is present.
        /// </summary>
        internal static string CollapseDotOnlyAdapters(string list)
            => string.IsNullOrEmpty(list) || list.AsSpan().Trim('.').IsEmpty ? string.Empty : list;

        /// <summary>TumThai's own random id, made on first use and kept in its storage.</summary>
        private static string installId()
        {
            string? file = InstallIdPath;

            try
            {
                if (file != null && File.Exists(file))
                {
                    string existing = File.ReadAllText(file).Trim();
                    if (Guid.TryParse(existing, out _))
                        return existing;
                }

                string created = Guid.NewGuid().ToString();
                if (file != null)
                    File.WriteAllText(file, created);
                return created;
            }
            catch (Exception e)
            {
                Logger.Log($"TumThai's install id couldn't be kept: {e.Message}", LoggingTarget.Network);
                return Guid.NewGuid().ToString();
            }
        }

        private static string? safe(Func<string?> get)
        {
            try
            {
                return get();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string md5(string value)
            => Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }
}
