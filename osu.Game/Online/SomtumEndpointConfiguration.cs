// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Online
{
    /// <summary>
    /// The one place that decides which server this client talks to, for both the built-in somtum.fun
    /// endpoints and a custom server configured via <see cref="Configuration.OsuSetting.CustomApiUrl"/>.
    /// Changing servers should only ever mean editing the constants below.
    /// </summary>
    public class SomtumEndpointConfiguration : EndpointConfiguration
    {
        /// <summary>
        /// Whether this client was built targeting the Somtum development server (<c>-p:SomtumServer=dev</c>).
        /// </summary>
#if SOMTUM_DEV
        public const bool IS_DEVELOPMENT_SERVER_BUILD = true;
#else
        public const bool IS_DEVELOPMENT_SERVER_BUILD = false;
#endif

        /// <summary>
        /// The host serving the API and website.
        /// </summary>
#if SOMTUM_DEV
        public const string API_HOST = @"osu.blueskychan.dev";
#else
        public const string API_HOST = @"osu.somtum.fun";
#endif

        /// <summary>
        /// The host serving the realtime (SignalR) endpoints. A sibling of <see cref="API_HOST"/> rather
        /// than a path on it, matching how the server is deployed.
        /// </summary>
#if SOMTUM_DEV
        public const string SPECTATOR_HOST = @"spectator.blueskychan.dev";
#else
        public const string SPECTATOR_HOST = @"spectator.somtum.fun";
#endif

        /// <summary>
        /// The host serving user avatars. Kept consistent with <see cref="ResolveAvatarHost"/>, which
        /// derives the same value from <see cref="API_HOST"/>.
        /// </summary>
#if SOMTUM_DEV
        public const string AVATAR_HOST = @"a.blueskychan.dev";
#else
        public const string AVATAR_HOST = @"a.somtum.fun";
#endif

        /// <summary>
        /// The host serving server assets (medal icons, profile badges, banners).
        /// </summary>
#if SOMTUM_DEV
        public const string ASSETS_HOST = @"assets.blueskychan.dev";
#else
        public const string ASSETS_HOST = @"assets.somtum.fun";
#endif

        /// <summary>
        /// Where installed TumThai builds look for updates (a Velopack feed made by <c>vpk pack</c>).
        /// </summary>
#if SOMTUM_DEV
        public const string UPDATE_URL = @"https://dl.blueskychan.dev/lazer/releases";
#else
        public const string UPDATE_URL = @"https://dl.somtum.fun/lazer/releases";
#endif

        /// <summary>
        /// The list of every download and its version (the website's download page reads it too).
        /// </summary>
#if SOMTUM_DEV
        public const string MANIFEST_URL = @"https://dl.blueskychan.dev/manifest.json";
#else
        public const string MANIFEST_URL = @"https://dl.somtum.fun/manifest.json";
#endif

        /// <summary>
        /// The website's download page.
        /// </summary>
        public const string DOWNLOAD_PAGE_URL = $@"https://{API_HOST}/home/download";

        /// <summary>
        /// Endpoints for the built-in server.
        /// </summary>
        public SomtumEndpointConfiguration()
            : this(null)
        {
        }

        /// <param name="customApiServer">
        /// A custom server, as a bare host optionally carrying a scheme or port. Empty or null selects the
        /// built-in server.
        /// </param>
        public SomtumEndpointConfiguration(string? customApiServer)
            : this(customApiServer, null, null, null)
        {
        }

        public SomtumEndpointConfiguration(string? customApiServer, string? customWebsiteUrl, string? customClientId, string? customClientSecret)
        {
            // the server validates against osu!'s public client credentials, the same pair
            // ProductionEndpointConfiguration sends. Leaving these empty makes the token endpoint reject
            // every sign-in attempt with "Check the `client_id` parameter" before any username is checked.
            APIClientID = !string.IsNullOrWhiteSpace(customClientId) ? customClientId.Trim() : @"5";
            APIClientSecret = !string.IsNullOrWhiteSpace(customClientSecret) ? customClientSecret.Trim() : @"FGc9GAtyHzeQDshWP5Ah7dega8hJACAJpQtw6OXk";

            string sanitizedApiServer = ServerHost.IsBlockedPpyHost(customApiServer) ? string.Empty : (customApiServer ?? string.Empty);
            string customUrl = ServerHost.ToBaseUrl(sanitizedApiServer);

            if (customUrl.Length == 0)
            {
                WebsiteUrl = APIUrl = $@"https://{API_HOST}";

                SpectatorUrl = $@"https://{SPECTATOR_HOST}/spectator";
                MultiplayerUrl = $@"https://{SPECTATOR_HOST}/multiplayer";
                MetadataUrl = $@"https://{SPECTATOR_HOST}/metadata";

                // the server hosts beatmap submission under the API host (TomYum's /beatmap-submission).
                BeatmapSubmissionServiceUrl = $@"https://{API_HOST}/beatmap-submission";
                return;
            }

            APIUrl = customUrl;

            string sanitizedWebsite = ServerHost.IsBlockedPpyHost(customWebsiteUrl) ? string.Empty : ServerHost.ToBaseUrl(customWebsiteUrl);

            // prefer a separate website host where the pattern is recognised, so chat and external links
            // resolve against the website rather than the JSON-only API host.
            WebsiteUrl = sanitizedWebsite.Length > 0 ? sanitizedWebsite : DeriveWebsiteUrl(customUrl);

            // an arbitrary server cannot be assumed to have a sibling realtime host, so use the paths that
            // a single-host deployment exposes.
            SpectatorUrl = $@"{customUrl}/signalr/spectator";
            MultiplayerUrl = $@"{customUrl}/signalr/multiplayer";
            MetadataUrl = $@"{customUrl}/signalr/metadata";
            BeatmapSubmissionServiceUrl = $@"{customUrl}/beatmap-submission";
        }

        /// <summary>
        /// The host to look up avatars on when the API does not supply an explicit URL. An explicitly
        /// configured avatar host always wins. Otherwise the host follows whichever server is configured,
        /// because every deployment involved serves avatars from an "a." sibling of its registrable domain
        /// (<see cref="AVATAR_HOST"/> for <see cref="API_HOST"/>).
        /// </summary>
        public static string ResolveAvatarHost(string? customApiServer, string? customAvatarServer)
        {
            string configured = ServerHost.IsBlockedPpyHost(customAvatarServer) ? string.Empty : ServerHost.Normalise(customAvatarServer);

            if (configured.Length > 0)
                return configured;

            if (ServerHost.IsBlockedPpyHost(customApiServer))
                return AVATAR_HOST;

            string normalisedApi = ServerHost.Normalise(customApiServer);
            if (normalisedApi.Equals(@"dev.ppy.sh", StringComparison.OrdinalIgnoreCase)
                || normalisedApi.EndsWith(@".dev.ppy.sh", StringComparison.OrdinalIgnoreCase))
                return @"a.dev.ppy.sh";

            string? domain = ServerHost.RegistrableDomain(customApiServer);

            return domain == null ? AVATAR_HOST : $@"a.{domain}";
        }

        /// <summary>
        /// The official osu! medal icon URL used as a fallback when a server does not host its own medal assets.
        /// </summary>
        public static string OfficialMedalImageUrl(string slug) =>
            $@"https://s.ppy.sh/images/medals-client/{slug}@2x.png";

        /// <summary>
        /// Resolves the retina medal image URL for a medal slug against the configured API server.
        /// Prefers an explicit <paramref name="coverUrl"/> from the server when provided (upgrading <c>.png</c>
        /// to <c>@2x.png</c>); otherwise resolves to <c>https://assets.&lt;domain&gt;/medals/client/{slug}@2x.png</c>
        /// so both custom and official medals load from the active server.
        /// </summary>
        public static string ResolveMedalImageUrl(string? apiUrl, string slug, string? coverUrl = null)
        {
            if (!string.IsNullOrWhiteSpace(coverUrl)
                && Uri.TryCreate(coverUrl.Trim(), UriKind.Absolute, out var coverUri)
                && (coverUri.Scheme == Uri.UriSchemeHttp || coverUri.Scheme == Uri.UriSchemeHttps))
            {
                string trimmed = coverUri.AbsoluteUri;
                if (trimmed.EndsWith(@".png", StringComparison.OrdinalIgnoreCase)
                    && !trimmed.EndsWith(@"@2x.png", StringComparison.OrdinalIgnoreCase))
                    return string.Concat(trimmed.AsSpan(0, trimmed.Length - 4), @"@2x.png");

                return trimmed;
            }

            if (string.IsNullOrWhiteSpace(apiUrl) || ServerHost.IsBlockedPpyHost(apiUrl))
                return $@"https://{ASSETS_HOST}/medals/client/{slug}@2x.png";

            string normalisedApi = ServerHost.Normalise(apiUrl);
            if (normalisedApi.Equals(@"dev.ppy.sh", StringComparison.OrdinalIgnoreCase)
                || normalisedApi.EndsWith(@".dev.ppy.sh", StringComparison.OrdinalIgnoreCase))
                return OfficialMedalImageUrl(slug);

            string? domain = ServerHost.RegistrableDomain(apiUrl);
            return domain == null
                ? OfficialMedalImageUrl(slug)
                : $@"https://assets.{domain}/medals/client/{slug}@2x.png";
        }

        /// <summary>
        /// Returns <c>true</c> when the active API URL points to the Somtum development server (<c>blueskychan.dev</c>),
        /// or when using the built-in server of a <c>-p:SomtumServer=dev</c> build.
        /// </summary>
        public static bool IsDevelopmentServer(string? apiUrl)
        {
            if (string.IsNullOrWhiteSpace(apiUrl) || ServerHost.IsBlockedPpyHost(apiUrl))
                return IS_DEVELOPMENT_SERVER_BUILD;

            string? domain = ServerHost.RegistrableDomain(apiUrl);

            return domain != null && domain.Equals(@"blueskychan.dev", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns <c>true</c> when the active API URL belongs to Somtum (the built-in server, or an explicit
        /// <c>somtum.fun</c>, <c>blueskychan.dev</c> or <c>freedomdive.dev</c> host).
        /// </summary>
        public static bool IsSomtumServer(string? apiUrl)
        {
            if (string.IsNullOrWhiteSpace(apiUrl) || ServerHost.IsBlockedPpyHost(apiUrl))
                return true;

            string? domain = ServerHost.RegistrableDomain(apiUrl);

            return domain != null && (
                domain.Equals(@"somtum.fun", StringComparison.OrdinalIgnoreCase)
                || domain.Equals(@"blueskychan.dev", StringComparison.OrdinalIgnoreCase)
                || domain.Equals(@"freedomdive.dev", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Derives a website URL from an API URL, handling the two common private-server patterns of an
        /// "api." prefix or an "-api" suffix on the first label. Returns the input unchanged when neither
        /// applies, i.e. when the API and website share a host.
        /// </summary>
        public static string DeriveWebsiteUrl(string apiUrl)
        {
            if (string.IsNullOrEmpty(apiUrl))
                return apiUrl;

            try
            {
                var uri = new Uri(apiUrl);
                string host = uri.Host;
                string newHost = host;

                if (host.Contains(@"-api.", StringComparison.OrdinalIgnoreCase))
                    newHost = host.Replace(@"-api.", @".", StringComparison.OrdinalIgnoreCase);
                else if (host.StartsWith(@"api.", StringComparison.OrdinalIgnoreCase))
                    newHost = host.Substring(4);

                if (newHost == host)
                    return apiUrl;

                return $@"{uri.Scheme}://{newHost}";
            }
            catch (UriFormatException)
            {
                return apiUrl;
            }
        }
    }
}
