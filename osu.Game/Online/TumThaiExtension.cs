// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using osu.Framework;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Development;
using osu.Framework.Input.Handlers.Tablet;
using osu.Framework.IO.Network;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Online.API;
using osuTK;

namespace osu.Game.Online
{
    /// <summary>
    /// TumThai: optional client extension (<c>TumThai.Extension</c>) that isn't part of this repository.
    /// On platforms without JIT (iOS) it may be bundled at publish time; on desktop and Android it is fetched
    /// in memory over a pinned connection once signed in, verified against the server's pinned ECDSA-P256 public key,
    /// and never written to disk. Source builds connected to other servers load nothing.
    /// </summary>
    public static class TumThaiExtension
    {
        /// <summary>The score token request parameter the extension's value goes in.</summary>
        public const string PARAMETER = @"client_extension";

        // Pinned SPKI (DER, base64) ECDSA-P256 public keys for signed extension packages.
        // Prod key is accepted only for *.somtum.fun; dev key only for *.blueskychan.dev / *.freedomdive.dev.
        internal const string PROD_SPKI_BASE64 = @"MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEbSG5RZxwJGM2mIBY9kRgyXvTCa++Sl2QKBvRE7PTBDxc34+x0FtveAvvDp4HGggpeCOylWqV0zdgsGjEui03Jw==";
        internal const string DEV_SPKI_BASE64 = @"MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE7lU9TaJE56rfkNCiAcKetAawv14tpClA1b9QVs1WjeNkYd+/ak8OlCm2TskbH/CU6K0aRiaCDX1j7hOCwCVhyQ==";

        /// <summary>The most notices an extension may show in one launch.</summary>
        private const int max_notices = 3;
        private const int max_fetch_retries = 20;

        private static readonly ConcurrentQueue<string> pendingNotices = new ConcurrentQueue<string>();
        private static Action<string>? noticeHandler;
        private static int noticesShown;
        private static Func<string?>? scoreValue;
        private static Action? stopAction;
        private static int started;
        private static volatile bool loaded;

        /// <summary>Where the extension's notices go (set by the game once its notifications are up). Earlier ones wait.</summary>
        public static Action<string>? NoticeHandler
        {
            set
            {
                noticeHandler = value;
                flushNotices();
            }
        }

        private static void notice(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 400)
                return;

            pendingNotices.Enqueue(text);
            flushNotices();
        }

        private static void flushNotices()
        {
            if (noticeHandler is not Action<string> handler)
                return;

            while (pendingNotices.TryDequeue(out string? text))
            {
                if (Interlocked.Increment(ref noticesShown) > max_notices)
                    return;

                handler(text);
            }
        }

        internal static string? PinnedPublicKeyForUrl(string? apiUrl)
        {
            if (string.IsNullOrWhiteSpace(apiUrl))
                return null;

            string candidate = apiUrl.Trim();
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
                Uri.TryCreate($@"https://{candidate.TrimStart('/')}", UriKind.Absolute, out uri);

            if (uri == null || string.IsNullOrEmpty(uri.Host))
                return null;

            string host = uri.IdnHost.TrimEnd('.');
            if (host.Equals(@"somtum.fun", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(@".somtum.fun", StringComparison.OrdinalIgnoreCase))
                return PROD_SPKI_BASE64;

            if (host.Equals(@"blueskychan.dev", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(@".blueskychan.dev", StringComparison.OrdinalIgnoreCase)
                || host.Equals(@"freedomdive.dev", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(@".freedomdive.dev", StringComparison.OrdinalIgnoreCase))
                return DEV_SPKI_BASE64;

            return null;
        }

        internal static bool VerifySignedExtension(string? apiUrl, byte[] dllBytes, string? expectedSha256Hex, string? sigBase64)
        {
            if (dllBytes.Length < 4096 || dllBytes[0] != (byte)'M' || dllBytes[1] != (byte)'Z')
                return false;

            if (string.IsNullOrWhiteSpace(expectedSha256Hex) || string.IsNullOrWhiteSpace(sigBase64))
                return false;

            string? spkiBase64 = PinnedPublicKeyForUrl(apiUrl);
            if (spkiBase64 == null)
                return false;

            string actualSha = Convert.ToHexString(SHA256.HashData(dllBytes)).ToLowerInvariant();
            if (!string.Equals(actualSha, expectedSha256Hex.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;

            try
            {
                byte[] sigBytes = Convert.FromBase64String(sigBase64.Trim());
                byte[] spkiBytes = Convert.FromBase64String(spkiBase64);
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(spkiBytes, out _);
                return ecdsa.VerifyData(dllBytes, sigBytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// A few of the player's input, display and audio settings (tablet area, display mode, window mode, audio offset),
        /// as plain text values, for the extension to include in what it sends. Read when asked; a value that can't be
        /// read is left out.
        /// </summary>
        public static Func<IReadOnlyDictionary<string, string>> SettingsFrom(GameHost host, OsuConfigManager config, FrameworkConfigManager framework)
        {
            IBindable<WindowMode> windowMode = framework.GetBindable<WindowMode>(FrameworkSetting.WindowMode);
            IBindable<double> audioOffset = config.GetBindable<double>(OsuSetting.AudioOffset);

            return () =>
            {
                var values = new Dictionary<string, string>();

                void add(string key, Func<string?> value)
                {
                    try
                    {
                        if (value() is string v)
                            values[key] = v;
                    }
                    catch (Exception)
                    {
                    }
                }

                static string num(double v) => v.ToString(@"0.##", CultureInfo.InvariantCulture);
                static string size(Vector2 v) => num(v.X) + @"x" + num(v.Y);
                static string pos(Vector2 v) => num(v.X) + @"," + num(v.Y);

                ITabletHandler? tablet;

                try
                {
                    tablet = host.AvailableInputHandlers.OfType<ITabletHandler>().FirstOrDefault();
                }
                catch (Exception)
                {
                    tablet = null;
                }

                if (tablet != null)
                {
                    add(@"tablet_enabled", () => tablet.Enabled.Value ? @"1" : @"0");
                    add(@"tablet", () => tablet.Tablet.Value?.Name);
                    add(@"tablet_size", () => tablet.Tablet.Value is TabletInfo info ? size(info.Size) : null);
                    add(@"tablet_area", () => size(tablet.AreaSize.Value));
                    add(@"tablet_position", () => pos(tablet.AreaOffset.Value));
                    add(@"tablet_rotation", () => num(tablet.Rotation.Value));
                    add(@"tablet_output_area", () => size(tablet.OutputAreaSize.Value));
                    add(@"tablet_output_position", () => pos(tablet.OutputAreaOffset.Value));
                }

                add(@"display", () => host.Window?.CurrentDisplayMode.Value is DisplayMode mode
                    ? mode.Size.Width.ToString(CultureInfo.InvariantCulture) + @"x" + mode.Size.Height.ToString(CultureInfo.InvariantCulture) + @"@" + num(mode.RefreshRate)
                    : null);
                add(@"window_mode", () => windowMode.Value.ToString());
                add(@"audio_offset", () => num(audioOffset.Value));
                return values;
            };
        }

        /// <summary>Starts the extension (bundled on Full-AOT platforms, or streamed in memory once signed in).</summary>
        public static void Start(IAPIProvider api, Func<IReadOnlyDictionary<string, string>>? settings = null)
        {
            if (Interlocked.Exchange(ref started, 1) != 0)
                return;

            // Bundled builds (e.g. iOS Full-AOT) carry the assembly directly.
            try
            {
                var bundled = Assembly.Load(@"TumThai.Extension");
                activate(bundled, api, settings);
                return;
            }
            catch (FileNotFoundException)
            {
            }
            catch (Exception e)
            {
                Logger.Log($@"TumThai extension couldn't be loaded: {e.Message}", LoggingTarget.Network);
                return;
            }

            if (DebugUtils.IsNUnitRunning || OperatingSystem.IsIOS())
                return;

            var thread = new Thread(() => streamFromServer(api, settings))
            {
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal,
                Name = @"tumthai-extension",
            };
            thread.Start();
        }

        private static void streamFromServer(IAPIProvider api, Func<IReadOnlyDictionary<string, string>>? settings)
        {
            _ = TumThaiGameFiles.AtStartup();

            using var http = new HttpClient(TumThaiCertificatePins.CreateHandler(), disposeHandler: true)
            {
                Timeout = TimeSpan.FromSeconds(20),
            };

            int failures = 0;

            while (!loaded && failures < max_fetch_retries)
            {
                string? apiUrl = TumThaiClient.IsTomYumServer ? api.Endpoints?.APIUrl : null;
                string? token = api.State.Value == APIState.Online ? api.AccessToken : null;
                long userId = api.State.Value == APIState.Online ? api.LocalUser.Value.Id : 0;

                if (string.IsNullOrEmpty(apiUrl) || PinnedPublicKeyForUrl(apiUrl) == null || string.IsNullOrEmpty(token) || userId <= 1)
                {
                    Thread.Sleep(2000);
                    continue;
                }

                try
                {
                    string platform = RuntimeInfo.OS.ToString().ToLowerInvariant();
                    string url = $@"{apiUrl.TrimEnd('/')}/release/extension?client=tumthai&platform={Uri.EscapeDataString(platform)}";
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.Authorization = new AuthenticationHeaderValue(@"Bearer", token);

                    using var resp = http.Send(req);
                    if ((int)resp.StatusCode == 404)
                    {
                        failures++;
                        Thread.Sleep(TimeSpan.FromMinutes(2));
                        continue;
                    }

                    if (!resp.IsSuccessStatusCode)
                    {
                        failures++;
                        Thread.Sleep(TimeSpan.FromSeconds(30));
                        continue;
                    }

                    using var doc = JsonDocument.Parse(resp.Content.ReadAsStream());
                    var root = doc.RootElement;
                    string? sha = root.TryGetProperty(@"sha256", out var sEl) ? sEl.GetString() : null;
                    string? sig = root.TryGetProperty(@"sig", out var sigEl) ? sigEl.GetString() : null;
                    string? dllB64 = root.TryGetProperty(@"dll_b64", out var bEl) ? bEl.GetString() : null;

                    if (string.IsNullOrEmpty(dllB64))
                    {
                        failures++;
                        Thread.Sleep(TimeSpan.FromSeconds(30));
                        continue;
                    }

                    byte[] dllBytes = Convert.FromBase64String(dllB64);
                    if (!VerifySignedExtension(apiUrl, dllBytes, sha, sig))
                    {
                        Logger.Log(@"TumThai extension signature verification failed.", LoggingTarget.Network);
                        return;
                    }

                    Assembly assembly;
                    using (var ms = new MemoryStream(dllBytes, writable: false))
                        assembly = AssemblyLoadContext.Default.LoadFromStream(ms);

                    if (activate(assembly, api, settings))
                        return;

                    return;
                }
                catch (Exception e)
                {
                    failures++;
                    Logger.Log($@"TumThai extension fetch attempt {failures} failed: {e.Message}", LoggingTarget.Network);
                    Thread.Sleep(TimeSpan.FromSeconds(30));
                }
            }
        }

        private static bool activate(Assembly assembly, IAPIProvider api, Func<IReadOnlyDictionary<string, string>>? settings)
        {
            try
            {
                var start = assembly.GetType(@"TumThai.Extension.Entry")?.GetMethod(@"Start", BindingFlags.Public | BindingFlags.Static);
                if (start == null)
                    return false;

                var host = new Dictionary<string, object>
                {
                    [@"api"] = (Func<string?>)(() => TumThaiClient.IsTomYumServer ? api.Endpoints.APIUrl : null),
                    [@"token"] = (Func<string?>)(() => api.State.Value == APIState.Online ? api.AccessToken : null),
                    [@"user"] = (Func<long?>)(() => api.State.Value == APIState.Online && api.LocalUser.Value.Id > 1 ? api.LocalUser.Value.Id : null),
                    [@"handler"] = (Func<HttpMessageHandler>)(() => TumThaiCertificatePins.CreateHandler()),
                    [@"files"] = (Func<string?>)TumThaiGameFiles.AtStartup,
                    [@"notify"] = (Action<string>)notice,
                };

                if (settings != null)
                    host[@"settings"] = settings;

                if (start.Invoke(null, new object[] { host }) is IReadOnlyDictionary<string, object> returned)
                {
                    if (returned.TryGetValue(@"score", out object? score))
                        scoreValue = score as Func<string?>;
                    if (returned.TryGetValue(@"stop", out object? stop))
                        stopAction = stop as Action;
                }

                loaded = true;
                return true;
            }
            catch (Exception e)
            {
                Logger.Log($@"TumThai extension didn't start: {e.Message}", LoggingTarget.Network);
                return false;
            }
        }

        /// <summary>Stops the extension if running.</summary>
        public static void Stop()
        {
            try
            {
                stopAction?.Invoke();
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Adds the extension's value to a score token request (on a TomYum server).</summary>
        public static void AddTo(WebRequest request)
        {
            if (!TumThaiClient.IsTomYumServer || scoreValue == null)
                return;

            try
            {
                if (scoreValue() is string value)
                    request.AddParameter(PARAMETER, value);
            }
            catch (Exception)
            {
            }
        }
    }
}
