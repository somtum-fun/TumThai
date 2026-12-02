// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using osu.Framework.IO.Network;
using osu.Framework.Logging;

namespace osu.Game.Online
{
    /// <summary>
    /// TumThai: somtum.fun's API host (and the development server's) is only trusted with a certificate that chains to
    /// one of a few certificate authorities, by their public keys (SPKI SHA-256). A proxy that reads or edits the game's
    /// traffic (with its own root certificate installed on the machine) is refused there, even though the machine trusts it.
    /// <para>
    /// The pins are the roots, not one intermediate: the hosts are behind Cloudflare, which may switch between Let's
    /// Encrypt, Google Trust Services and SSL.com at any time, and Let's Encrypt rotates its intermediates. Every one of
    /// them stays pinned so a switch can't lock an old build out. The normal certificate checks still apply first.
    /// </para>
    /// Only the API host (sign-in, scores, the account's requests) is pinned; downloads, avatars, spectating and other
    /// servers (a private server profile) aren't.
    /// </summary>
    public static class TumThaiCertificatePins
    {
        /// <summary>The pinned hosts.</summary>
        public static readonly IReadOnlyList<string> HOSTS = new[] { @"osu.somtum.fun", @"osu.blueskychan.dev", @"osu.freedomdive.dev" };

        /// <summary>SPKI SHA-256 (base64) of the pinned authorities.</summary>
        public static readonly IReadOnlySet<string> PINS = new HashSet<string>
        {
            // Let's Encrypt: ISRG Root X1, ISRG Root X2, Root YE, Root YR
            @"C5+lpZ7tcVwmwQIMcRtPbsQtWLABXhQzejna0wHFr8M=",
            @"diGVwiVYbubAI3RW4hB9xU8e/CH2GnkuvVFZE8zmgzI=",
            @"sCkq5UWXjg+7mKu9lMhhYF5bGLsy7VI/UNW3tccdR7w=",
            @"fk6IOKit1ild5647BH06ujSIq5XbCgqlbYl6ANhhi88=",
            // Google Trust Services: GTS Root R1, R2, R3, R4, and GlobalSign Root CA (which signs R1 for older systems)
            @"hxqRlPTu1bMS/0DITB1SSu0vd4u/8l8TjPgfaAp63Gc=",
            @"Vfd95BwDeSQo+NUYxVEEIlvkOlWY2SalKK1lPhzOx78=",
            @"QXnt2YHvdHR3tJYmQIr0Paosp6t/nggsEGD4QJZ3Q0g=",
            @"mEflZT5enoR1FuXLgYYGqnVEoZvmf9c2bVBpiOjYQ0c=",
            @"K87oWBWM9UZfyddvDfoxL+8lpNyoUB2ptGtn0fv6G2Q=",
            // SSL.com: Root Certification Authority ECC, RSA, EV ECC, TLS ECC Root CA 2022, TLS RSA Root CA 2022
            @"oyD01TTXvpfBro3QSZc1vIlcMjrdLTiL/M9mLCPX+Zo=",
            @"0cRTd+vc1hjNFlHcLgLCHXUeWqn80bNDH/bs9qMTSPo=",
            @"NIdnza073SiyuN1TUa7DDGjOxc1p0nbfOCfbxPWAZGQ=",
            @"G/ANXI8TwJTdF+AFBM8IiIUPEv0Gf6H5LA/b9guG4yE=",
            @"K89VOmb1cJAN3TK6bf4ezAbJGC1mLcG2Dh97dnwr3VQ=",
        };

        private static readonly ConcurrentDictionary<string, bool> reported = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether <paramref name="host"/> is one of the pinned hosts.</summary>
        public static bool IsPinnedHost(string? host)
        {
            if (string.IsNullOrEmpty(host))
                return false;

            host = host.TrimEnd('.');
            return HOSTS.Any(h => host.Equals(h, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The certificate's SPKI SHA-256, base64.</summary>
        public static string PinOf(X509Certificate2 certificate)
            => Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));

        /// <summary>Whether any of <paramref name="certificates"/> is a pinned authority.</summary>
        public static bool Matches(IEnumerable<X509Certificate2> certificates) => certificates.Any(c => PINS.Contains(PinOf(c)));

        /// <summary>A certificate check: the normal one, then, for a pinned host, the pins.</summary>
        public static bool Check(string? host, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
        {
            if (errors != SslPolicyErrors.None)
                return false;

            if (!IsPinnedHost(host))
                return true;

            var certificates = new List<X509Certificate2>();
            if (chain != null)
                certificates.AddRange(chain.ChainElements.Select(e => e.Certificate));
            if (certificate != null)
                certificates.Add(certificate as X509Certificate2 ?? new X509Certificate2(certificate));

            if (Matches(certificates))
                return true;

            if (reported.TryAdd(host!, true))
            {
                Logger.Log($@"TumThai couldn't verify its secure connection to {host}: something on this computer is intercepting it "
                           + @"(a proxy, a debugging tool, or antivirus ""HTTPS scanning""). Turn that off for TumThai to play online.",
                    LoggingTarget.Network, LogLevel.Important);
                Logger.Log($@"Certificate chain for {host}: {string.Join(@" <- ", certificates.Select(c => c.Subject))}", LoggingTarget.Network);
            }

            return false;
        }

        /// <summary>For an <see cref="SslClientAuthenticationOptions"/> or a web socket (sender is the <see cref="SslStream"/>).</summary>
        public static bool CheckStream(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
            => Check((sender as SslStream)?.TargetHostName, certificate, chain, errors);

        /// <summary>Pins <paramref name="handler"/>'s connections (an <see cref="HttpClientHandler"/> or a <see cref="SocketsHttpHandler"/>).</summary>
        public static HttpMessageHandler Apply(HttpMessageHandler handler)
        {
            switch (handler)
            {
                case SocketsHttpHandler sockets:
                    sockets.SslOptions.RemoteCertificateValidationCallback = CheckStream;
                    break;

                case HttpClientHandler client:
                    client.ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) => Check(request.RequestUri?.Host, certificate, chain, errors);
                    break;
            }

            return handler;
        }

        /// <summary>A pinned handler for an <see cref="HttpClient"/> of TumThai's own.</summary>
        public static SocketsHttpHandler CreateHandler() => (SocketsHttpHandler)Apply(new SocketsHttpHandler());

        private static bool installed;

        /// <summary>
        /// Gives the framework's web requests the check (it pins only the API host). osu!framework makes them through one
        /// static client of its own with no setting for this, so its handler is found by reflection and given the check
        /// before the first request. Returns whether that worked; call it as early as possible.
        /// </summary>
        public static bool InstallInFramework()
        {
            if (installed)
                return true;

            try
            {
                var clientField = typeof(WebRequest).GetField(@"client", BindingFlags.NonPublic | BindingFlags.Static)
                                  ?? throw new MissingFieldException(nameof(WebRequest), @"client");
                var client = (HttpMessageInvoker)clientField.GetValue(null)!;
                var handlerField = typeof(HttpMessageInvoker).GetField(@"_handler", BindingFlags.NonPublic | BindingFlags.Instance)
                                   ?? throw new MissingFieldException(nameof(HttpMessageInvoker), @"_handler");

                if (handlerField.GetValue(client) is not SocketsHttpHandler handler)
                    throw new InvalidOperationException(@"the framework's web client doesn't use a SocketsHttpHandler");

                // SocketsHttpHandler copies its settings on its first request: after that a change wouldn't apply.
                if (typeof(SocketsHttpHandler).GetField(@"_handler", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(handler) != null)
                    throw new InvalidOperationException(@"the framework's web client was already used");

                handler.SslOptions.RemoteCertificateValidationCallback = CheckStream;
                installed = true;
                return true;
            }
            catch (Exception e)
            {
                Logger.Error(e, @"TumThai couldn't pin its secure connections");
                return false;
            }
        }
    }
}
