// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NUnit.Framework;
using osu.Game.Online;

namespace osu.Game.Tests.Online
{
    [TestFixture]
    public class TestTumThaiCertificatePins
    {
        // Let's Encrypt's ISRG Root X1, as public as certificates get.
        private const string isrg_root_x1 =
            "-----BEGIN CERTIFICATE-----\n"
            + "MIIFazCCA1OgAwIBAgIRAIIQz7DSQONZRGPgu2OCiwAwDQYJKoZIhvcNAQELBQAw\n"
            + "TzELMAkGA1UEBhMCVVMxKTAnBgNVBAoTIEludGVybmV0IFNlY3VyaXR5IFJlc2Vh\n"
            + "cmNoIEdyb3VwMRUwEwYDVQQDEwxJU1JHIFJvb3QgWDEwHhcNMTUwNjA0MTEwNDM4\n"
            + "WhcNMzUwNjA0MTEwNDM4WjBPMQswCQYDVQQGEwJVUzEpMCcGA1UEChMgSW50ZXJu\n"
            + "ZXQgU2VjdXJpdHkgUmVzZWFyY2ggR3JvdXAxFTATBgNVBAMTDElTUkcgUm9vdCBY\n"
            + "MTCCAiIwDQYJKoZIhvcNAQEBBQADggIPADCCAgoCggIBAK3oJHP0FDfzm54rVygc\n"
            + "h77ct984kIxuPOZXoHj3dcKi/vVqbvYATyjb3miGbESTtrFj/RQSa78f0uoxmyF+\n"
            + "0TM8ukj13Xnfs7j/EvEhmkvBioZxaUpmZmyPfjxwv60pIgbz5MDmgK7iS4+3mX6U\n"
            + "A5/TR5d8mUgjU+g4rk8Kb4Mu0UlXjIB0ttov0DiNewNwIRt18jA8+o+u3dpjq+sW\n"
            + "T8KOEUt+zwvo/7V3LvSye0rgTBIlDHCNAymg4VMk7BPZ7hm/ELNKjD+Jo2FR3qyH\n"
            + "B5T0Y3HsLuJvW5iB4YlcNHlsdu87kGJ55tukmi8mxdAQ4Q7e2RCOFvu396j3x+UC\n"
            + "B5iPNgiV5+I3lg02dZ77DnKxHZu8A/lJBdiB3QW0KtZB6awBdpUKD9jf1b0SHzUv\n"
            + "KBds0pjBqAlkd25HN7rOrFleaJ1/ctaJxQZBKT5ZPt0m9STJEadao0xAH0ahmbWn\n"
            + "OlFuhjuefXKnEgV4We0+UXgVCwOPjdAvBbI+e0ocS3MFEvzG6uBQE3xDk3SzynTn\n"
            + "jh8BCNAw1FtxNrQHusEwMFxIt4I7mKZ9YIqioymCzLq9gwQbooMDQaHWBfEbwrbw\n"
            + "qHyGO0aoSCqI3Haadr8faqU9GY/rOPNk3sgrDQoo//fb4hVC1CLQJ13hef4Y53CI\n"
            + "rU7m2Ys6xt0nUW7/vGT1M0NPAgMBAAGjQjBAMA4GA1UdDwEB/wQEAwIBBjAPBgNV\n"
            + "HRMBAf8EBTADAQH/MB0GA1UdDgQWBBR5tFnme7bl5AFzgAiIyBpY9umbbjANBgkq\n"
            + "hkiG9w0BAQsFAAOCAgEAVR9YqbyyqFDQDLHYGmkgJykIrGF1XIpu+ILlaS/V9lZL\n"
            + "ubhzEFnTIZd+50xx+7LSYK05qAvqFyFWhfFQDlnrzuBZ6brJFe+GnY+EgPbk6ZGQ\n"
            + "3BebYhtF8GaV0nxvwuo77x/Py9auJ/GpsMiu/X1+mvoiBOv/2X/qkSsisRcOj/KK\n"
            + "NFtY2PwByVS5uCbMiogziUwthDyC3+6WVwW6LLv3xLfHTjuCvjHIInNzktHCgKQ5\n"
            + "ORAzI4JMPJ+GslWYHb4phowim57iaztXOoJwTdwJx4nLCgdNbOhdjsnvzqvHu7Ur\n"
            + "TkXWStAmzOVyyghqpZXjFaH3pO3JLF+l+/+sKAIuvtd7u+Nxe5AW0wdeRlN8NwdC\n"
            + "jNPElpzVmbUq4JUagEiuTDkHzsxHpFKVK7q4+63SM1N95R1NbdWhscdCb+ZAJzVc\n"
            + "oyi3B43njTOQ5yOf+1CceWxG1bQVs5ZufpsMljq4Ui0/1lvh+wjChP4kqKOJ2qxq\n"
            + "4RgqsahDYVvTH9w7jXbyLeiNdd8XM2w9U/t7y0Ff/9yi0GE44Za4rF2LN9d11TPA\n"
            + "mRGunUHBcnWEvgJBQl9nJEiU0Zsnvgc/ubhPgXRR4Xq37Z0j4r7g1SgEEzwxA57d\n"
            + "emyPxgcYxn/eR44/KJ4EBs+lVDR3veyJm+kXQ99b21/+jh5Xos1AnX5iItreGCc=\n"
            + "-----END CERTIFICATE-----\n";

        [TestCase(@"osu.somtum.fun", true)]
        [TestCase(@"osu.blueskychan.dev", true)]
        [TestCase(@"somtum.fun", false)]
        [TestCase(@"spectator.blueskychan.dev", false)]
        [TestCase(@"a.somtum.fun", false)]
        [TestCase(@"OSU.SOMTUM.FUN.", true)]
        [TestCase(@"notsomtum.fun", false)]
        [TestCase(@"somtum.fun.example.com", false)]
        [TestCase(@"osu.ppy.sh", false)]
        [TestCase(null, false)]
        public void TestPinnedHosts(string? host, bool pinned) => Assert.That(TumThaiCertificatePins.IsPinnedHost(host), Is.EqualTo(pinned));

        [Test]
        public void TestPinnedAuthorityIsKnown()
        {
            using var root = X509Certificate2.CreateFromPem(isrg_root_x1);

            Assert.That(TumThaiCertificatePins.PinOf(root), Is.EqualTo(@"C5+lpZ7tcVwmwQIMcRtPbsQtWLABXhQzejna0wHFr8M="));
            Assert.That(TumThaiCertificatePins.Matches(new[] { root }), Is.True);
        }

        [Test]
        public void TestOwnCertificateIsRefusedOnlyOnPinnedHosts()
        {
            // what an intercepting proxy shows: a certificate the machine trusts, from an authority that isn't pinned
            using var key = ECDsa.Create();
            using var proxy = new CertificateRequest(@"CN=Intercepting Proxy Root", key, HashAlgorithmName.SHA256)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

            Assert.That(TumThaiCertificatePins.Check(@"osu.somtum.fun", proxy, null, SslPolicyErrors.None), Is.False);
            Assert.That(TumThaiCertificatePins.Check(@"osu.ppy.sh", proxy, null, SslPolicyErrors.None), Is.True);
        }

        [Test]
        public void TestNormalChecksStillApply()
            => Assert.That(TumThaiCertificatePins.Check(@"osu.ppy.sh", null, null, SslPolicyErrors.RemoteCertificateNameMismatch), Is.False);

        [Test]
        public void TestPinsAreWellFormed()
        {
            Assert.That(TumThaiCertificatePins.PINS, Has.Count.GreaterThanOrEqualTo(10));
            foreach (string pin in TumThaiCertificatePins.PINS)
                Assert.That(Convert.FromBase64String(pin), Has.Length.EqualTo(32), pin);
        }

        [Test]
        public void TestFrameworkClientCanBePinned()
            // fails when an osu!framework update changes how its web client is made: the pins wouldn't apply then.
            => Assert.That(TumThaiCertificatePins.InstallInFramework(), Is.True);
    }
}
