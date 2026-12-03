// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Globalization;
using System.Linq;
using System.Reflection;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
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
    /// TumThai: release builds can ship an optional extension assembly (<c>TumThai.Extension</c>) that isn't part of this
    /// repository. When it's there it is started once with what it needs from the game, and it may add one value to a
    /// score token request. Builds from source have none, and everything here does nothing.
    /// </summary>
    public static class TumThaiExtension
    {
        /// <summary>The score token request parameter the extension's value goes in.</summary>
        public const string PARAMETER = @"client_extension";

        private static Func<string?>? scoreValue;
        private static bool started;

        /// <summary>The most notices an extension may show in one launch.</summary>
        private const int max_notices = 3;

        private static readonly System.Collections.Concurrent.ConcurrentQueue<string> pendingNotices = new System.Collections.Concurrent.ConcurrentQueue<string>();
        private static Action<string>? noticeHandler;
        private static int noticesShown;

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
                if (System.Threading.Interlocked.Increment(ref noticesShown) > max_notices)
                    return;

                handler(text);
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

        /// <summary>Starts the extension, if this build has one. Call once the API exists.</summary>
        public static void Start(IAPIProvider api, Func<IReadOnlyDictionary<string, string>>? settings = null)
        {
            if (started)
                return;

            started = true;

            Assembly assembly;

            try
            {
                assembly = Assembly.Load(@"TumThai.Extension");
            }
            catch (FileNotFoundException)
            {
                return;
            }
            catch (Exception e)
            {
                Logger.Log($@"TumThai extension couldn't be loaded: {e.Message}", LoggingTarget.Network);
                return;
            }

            try
            {
                var start = assembly.GetType(@"TumThai.Extension.Entry")?.GetMethod(@"Start", BindingFlags.Public | BindingFlags.Static);
                if (start == null)
                    return;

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

                if (start.Invoke(null, new object[] { host }) is IReadOnlyDictionary<string, object> returned
                    && returned.TryGetValue(@"score", out object? score))
                    scoreValue = score as Func<string?>;
            }
            catch (Exception e)
            {
                Logger.Log($@"TumThai extension didn't start: {e.Message}", LoggingTarget.Network);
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
