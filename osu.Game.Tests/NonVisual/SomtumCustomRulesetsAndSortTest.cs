// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.Online;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class SomtumCustomRulesetsAndSortTest
    {
        [TestCase(@"pp", true)]
        [TestCase(@"PP", true)]
        [TestCase(@"score", false)]
        [TestCase(@"", false)]
        [TestCase(null, false)]
        public void TestRanksByPp(string? ranking, bool expected)
        {
            var entry = new APISomtumCustomRuleset { Ranking = ranking };
            Assert.That(entry.RanksByPp, Is.EqualTo(expected));
        }

        [Test]
        public void TestDeserializeCustomRulesetRanking()
        {
            const string json = @"{""rulesets"":[{""id"":15,""slug"":""tau"",""name"":""tau"",""assembly"":""osu.Game.Rulesets.Tau"",""ranking"":""pp""},{""id"":16,""slug"":""cytosu"",""name"":""cytosu"",""assembly"":""osu.Game.Rulesets.Cytosu"",""ranking"":""score""}]}";
            var parsed = JsonConvert.DeserializeObject<APISomtumCustomRulesets>(json)!;

            Assert.That(parsed.Rulesets, Has.Count.EqualTo(2));
            Assert.That(parsed.Rulesets[0].RanksByPp, Is.True);
            Assert.That(parsed.Rulesets[1].RanksByPp, Is.False);
        }

        [Test]
        public void TestApplyPendingDisablesKnownBrokenRulesets()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $@"somtum-rulesets-test-{System.Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                string[] brokenNames =
                {
                    @"osu.Game.Rulesets.Diva.dll",
                    @"osu.Game.Rulesets.OsuDiva.dll",
                    @"osu.Game.Rulesets.Hitokori.dll",
                    @"osu.Game.Rulesets.Solosu.dll",
                };

                foreach (string name in brokenNames)
                    File.WriteAllBytes(Path.Combine(tempDir, name), new byte[] { 1, 2, 3 });

                // Also simulate a pending .update of a broken ruleset DLL.
                File.WriteAllBytes(Path.Combine(tempDir, @"osu.Game.Rulesets.Hitokori.dll.update"), new byte[] { 4, 5, 6 });

                // Valid rulesets must remain untouched.
                string validPath = Path.Combine(tempDir, @"osu.Game.Rulesets.Sentakki.dll");
                File.WriteAllBytes(validPath, new byte[] { 7, 8, 9 });

                SomtumCustomRulesets.ApplyPending(tempDir);

                foreach (string name in brokenNames)
                {
                    Assert.That(File.Exists(Path.Combine(tempDir, name)), Is.False, $@"{name} should be renamed before loading");
                    Assert.That(File.Exists(Path.Combine(tempDir, name + @".broken")), Is.True, $@"{name}.broken should exist");
                }

                Assert.That(File.Exists(validPath), Is.True);
                Assert.That(File.Exists(validPath + @".broken"), Is.False);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void TestOrdersByPerformanceCustomRulesetRespectsRanksByPp()
        {
            var customRulesets = new SomtumCustomRulesets();
            customRulesets.LoadRulesetsForTest(new[]
            {
                new APISomtumCustomRuleset
                {
                    ID = 15,
                    Slug = @"tau",
                    Assembly = @"osu.Game.Rulesets.Tau",
                    Ranking = @"pp",
                },
                new APISomtumCustomRuleset
                {
                    ID = 16,
                    Slug = @"cytosu",
                    Assembly = @"osu.Game.Rulesets.Cytosu",
                    Ranking = @"score",
                },
            });

            var ppScore = new ScoreInfo
            {
                Ruleset = new RulesetInfo { ShortName = @"tau", OnlineID = -1, InstantiationInfo = @"osu.Game.Rulesets.Tau.TauRuleset, osu.Game.Rulesets.Tau" },
                Mods = new Mod[] { new OsuModRelax() },
            };

            var scoreScore = new ScoreInfo
            {
                Ruleset = new RulesetInfo { ShortName = @"cytosu", OnlineID = -1, InstantiationInfo = @"osu.Game.Rulesets.Cytosu.CytosuRuleset, osu.Game.Rulesets.Cytosu" },
                Mods = new Mod[] { new OsuModRelax() },
            };

            Assert.That(SoloResultsScreen.OrdersByPerformance(ppScore, customRulesets), Is.True);
            Assert.That(SoloResultsScreen.OrdersByPerformance(scoreScore, customRulesets), Is.False);

            ppScore.Mods = System.Array.Empty<Mod>();
            Assert.That(SoloResultsScreen.OrdersByPerformance(ppScore, customRulesets), Is.False);
        }

        [Test]
        public void TestSubmissionProblemAlertsUnrankedAndBrokenRulesets()
        {
            var customRulesets = new SomtumCustomRulesets();
            customRulesets.LoadRulesetsForTest(new[]
            {
                new APISomtumCustomRuleset
                {
                    ID = 26,
                    Slug = @"osuspace",
                    Name = @"osu!space",
                    Assembly = @"osu.Game.Rulesets.Space",
                    Version = @"2026.1210.0",
                    Sha256 = new string('a', 64),
                    Ranking = @"pp",
                },
            });

            var unranked = new RulesetInfo
            {
                Name = @"MysteryRuleset",
                ShortName = @"mystery",
                OnlineID = -1,
                InstantiationInfo = @"osu.Game.Rulesets.Mystery.MysteryRuleset, osu.Game.Rulesets.Mystery",
            };

            Assert.That(customRulesets.SubmissionProblem(unranked), Does.Contain(@"not a ranked custom ruleset"));

            RulesetStore.FailedAssemblies[@"osu.Game.Rulesets.BrokenTest"] = true;

            try
            {
                var broken = new RulesetInfo
                {
                    Name = @"BrokenTest",
                    ShortName = @"brokentest",
                    OnlineID = -1,
                    InstantiationInfo = @"osu.Game.Rulesets.BrokenTest.BrokenRuleset, osu.Game.Rulesets.BrokenTest",
                };

                Assert.That(customRulesets.SubmissionProblem(broken), Does.Contain(@"invalid or incompatible"));
            }
            finally
            {
                RulesetStore.FailedAssemblies.TryRemove(@"osu.Game.Rulesets.BrokenTest", out _);
            }
        }

        [Test]
        public async System.Threading.Tasks.Task TestRulesetConfigManagerInitialisesAndSavesOnBackgroundThread()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $@"somtum-ruleset-cfg-{System.Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var storage = new osu.Framework.Platform.NativeStorage(tempDir);
                using var realm = new osu.Game.Database.RealmAccess(storage, @"client.realm");
                var osuInfo = new osu.Game.Rulesets.Osu.OsuRuleset().RulesetInfo;

                await System.Threading.Tasks.Task.Run(() =>
                {
                    using var config = (osu.Game.Rulesets.Osu.Configuration.OsuRulesetConfigManager)osuInfo.CreateInstance().CreateConfig(new osu.Game.Configuration.SettingsStore(realm))!;
                    config.SetValue(osu.Game.Rulesets.Osu.Configuration.OsuRulesetSetting.SnakingInSliders, false);
                    config.Save();
                });

                using var reloaded = (osu.Game.Rulesets.Osu.Configuration.OsuRulesetConfigManager)osuInfo.CreateInstance().CreateConfig(new osu.Game.Configuration.SettingsStore(realm))!;
                Assert.That(reloaded.Get<bool>(osu.Game.Rulesets.Osu.Configuration.OsuRulesetSetting.SnakingInSliders), Is.False);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }
    }
}
