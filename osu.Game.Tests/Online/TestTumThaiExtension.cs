// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Security.Cryptography;
using NUnit.Framework;
using osu.Game.Online;

namespace osu.Game.Tests.Online
{
    [TestFixture]
    public class TestTumThaiExtension
    {
        [TestCase(@"https://osu.somtum.fun", TumThaiExtension.PROD_SPKI_BASE64)]
        [TestCase(@"https://somtum.fun", TumThaiExtension.PROD_SPKI_BASE64)]
        [TestCase(@"https://OSU.SOMTUM.FUN.", TumThaiExtension.PROD_SPKI_BASE64)]
        [TestCase(@"https://osu.blueskychan.dev", TumThaiExtension.DEV_SPKI_BASE64)]
        [TestCase(@"https://osu.freedomdive.dev", TumThaiExtension.DEV_SPKI_BASE64)]
        [TestCase(@"https://osu.ppy.sh", null)]
        [TestCase(@"https://notsomtum.fun", null)]
        [TestCase(@"https://somtum.fun.example.com", null)]
        [TestCase(@"", null)]
        [TestCase(null, null)]
        public void TestPinnedPublicKeyForUrl(string? apiUrl, string? expectedKey)
            => Assert.That(TumThaiExtension.PinnedPublicKeyForUrl(apiUrl), Is.EqualTo(expectedKey));

        [Test]
        public void TestPinnedPublicKeysAreValidEcdsaP256()
        {
            foreach (string spki in new[] { TumThaiExtension.PROD_SPKI_BASE64, TumThaiExtension.DEV_SPKI_BASE64 })
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(spki), out _);
                Assert.That(ecdsa.KeySize, Is.EqualTo(256));
            }
        }

        [Test]
        public void TestVerifySignedExtensionRejectsInvalidInputs()
        {
            byte[] fakePe = new byte[8192];
            fakePe[0] = (byte)'M';
            fakePe[1] = (byte)'Z';
            string sha = Convert.ToHexString(SHA256.HashData(fakePe)).ToLowerInvariant();
            string zeroSig = Convert.ToBase64String(new byte[64]);

            // Zero signature must fail ECDSA verification.
            Assert.That(TumThaiExtension.VerifySignedExtension(@"https://osu.blueskychan.dev", fakePe, sha, zeroSig), Is.False);

            // Unknown host must fail before verification.
            Assert.That(TumThaiExtension.VerifySignedExtension(@"https://osu.ppy.sh", fakePe, sha, zeroSig), Is.False);

            // Non-MZ buffer must fail immediately.
            byte[] notPe = new byte[8192];
            string notPeSha = Convert.ToHexString(SHA256.HashData(notPe)).ToLowerInvariant();
            Assert.That(TumThaiExtension.VerifySignedExtension(@"https://osu.blueskychan.dev", notPe, notPeSha, zeroSig), Is.False);
        }
    }
}
