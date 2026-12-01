// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using osu.Game.Online;

namespace osu.Game.Tests.Online
{
    [TestFixture]
    public class TestTumThaiGameFiles
    {
        private string directory = null!;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), @"tumthai-files-" + Guid.NewGuid().ToString(@"N"));
            Directory.CreateDirectory(directory);
            write(@"tumthai.dll", @"game");
            write(@"osu.Game.dll", @"osu game");
            write(@"osu.Game.Rulesets.Osu.dll", @"osu ruleset");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(directory, true);

        [Test]
        public void TestDigestIsTheSortedLinesHashed()
        {
            // The same as scripts/tumthai-files.py: name (lower case):sha256, sorted, joined with \n, sha256 again.
            string expected = sha(string.Join('\n',
                $@"osu.game.dll:{sha(@"osu game")}",
                $@"osu.game.rulesets.osu.dll:{sha(@"osu ruleset")}",
                $@"tumthai.dll:{sha(@"game")}"));

            Assert.That(compute(), Is.EqualTo(expected));
        }

        [Test]
        public void TestAChangedRulesetChangesTheDigest()
        {
            string before = compute()!;
            File.AppendAllText(Path.Combine(directory, @"osu.Game.Rulesets.Osu.dll"), @"!");

            Assert.That(compute(), Is.Not.EqualTo(before));
        }

        [Test]
        public void TestOtherFilesDontCount()
        {
            string before = compute()!;
            write(@"osu.Game.xml", @"docs");
            write(@"SDL3.dll", @"native");
            write(@"something.json", @"{}");

            Assert.That(compute(), Is.EqualTo(before));
        }

        [Test]
        public void TestTheGamesOwnSettingsCount()
        {
            string before = compute()!;
            write(@"tumthai.runtimeconfig.json", @"{}");

            Assert.That(compute(), Is.Not.EqualTo(before));
        }

        [Test]
        public void TestShippedExtrasCount()
        {
            string before = compute()!;
            write(@"TumThai.Extension.dll", @"extra");

            Assert.That(compute(), Is.Not.EqualTo(before));
        }

        [Test]
        public void TestNothingWithoutTheGame()
        {
            File.Delete(Path.Combine(directory, @"tumthai.dll"));

            Assert.That(compute(), Is.Null);
        }

        [Test]
        public void TestAGameFileLoadedFromElsewhereCounts()
        {
            // osu.Game.dll is loaded here from the test's folder, not from `directory`: a copy loaded from somewhere else.
            Assembly game = typeof(TumThaiGameFiles).Assembly;
            Assert.That(Path.GetFileName(game.Location), Is.EqualTo(@"osu.Game.dll"));

            Assert.That(TumThaiGameFiles.Compute(directory, @"tumthai", new[] { game }), Is.Not.EqualTo(compute()));
        }

        [Test]
        public void TestOtherLoadedAssembliesDontCount()
            => Assert.That(TumThaiGameFiles.Compute(directory, @"tumthai", new[] { typeof(TestAttribute).Assembly }), Is.EqualTo(compute()));

        private string? compute() => TumThaiGameFiles.Compute(directory, @"tumthai", Array.Empty<Assembly>());

        private void write(string name, string content) => File.WriteAllText(Path.Combine(directory, name), content);

        private static string sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
