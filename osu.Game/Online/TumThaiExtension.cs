// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using osu.Framework.IO.Network;
using osu.Framework.Logging;
using osu.Game.Online.API;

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

        /// <summary>Starts the extension, if this build has one. Call once the API exists.</summary>
        public static void Start(IAPIProvider api)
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
