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
    public partial class SomtumCustomRulesetsAndSortTest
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
            var previouslyDisabled = SomtumCustomRulesets.DisabledBrokenFiles.Keys;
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
                // ApplyPending records startup warnings globally. Keep this fixture out of later game sessions.
                foreach (string fileName in SomtumCustomRulesets.KnownBrokenRulesetFiles)
                {
                    string assembly = Path.GetFileNameWithoutExtension(fileName);
                    if (!previouslyDisabled.Contains(assembly))
                        SomtumCustomRulesets.DisabledBrokenFiles.TryRemove(assembly, out _);
                }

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

        [Test]
        public void TestPlaraLivePerformanceAutoplayFilterAndProgressiveRamp()
        {
            var osuRuleset = new osu.Game.Rulesets.Osu.OsuRuleset();
            var mods = new osu.Game.Rulesets.Mods.Mod[]
            {
                new osu.Game.Rulesets.Osu.Mods.OsuModDoubleTime(),
                new osu.Game.Rulesets.Osu.Mods.OsuModAutoplay(),
                new osu.Game.Rulesets.Osu.Mods.OsuModCinema(),
            };

            var filtered = System.Linq.Enumerable.ToArray(osu.Game.Screens.Play.HUD.LivePerformanceTracker.FilterModsForLivePerformance(mods));
            Assert.That(System.Linq.Enumerable.Select(filtered, m => m.Acronym), Is.EqualTo(new[] { @"DT" }));

            var spaceProfile = Somtum.Plara.PlaraProfiles.Find(@"osu.Game.Rulesets.Space")!;
            var plaraCalc = new Somtum.Plara.PlaraPerformanceCalculator(osuRuleset, spaceProfile);
            var attrs = new osu.Game.Rulesets.Difficulty.DifficultyAttributes { StarRating = 4.4688, MaxCombo = 3226 };

            // Autoplay filtered out -> non-zero valid pp, ramping smoothly from early notes to exact full-map server pp.
            var earlyScore = new ScoreInfo(ruleset: osuRuleset.RulesetInfo)
            {
                Accuracy = 1.0,
                Mods = filtered,
                Statistics = new System.Collections.Generic.Dictionary<osu.Game.Rulesets.Scoring.HitResult, int>
                {
                    [osu.Game.Rulesets.Scoring.HitResult.Perfect] = 25,
                },
            };

            var midScore = new ScoreInfo(ruleset: osuRuleset.RulesetInfo)
            {
                Accuracy = 1.0,
                Mods = filtered,
                Statistics = new System.Collections.Generic.Dictionary<osu.Game.Rulesets.Scoring.HitResult, int>
                {
                    [osu.Game.Rulesets.Scoring.HitResult.Perfect] = 526,
                },
            };

            var finalLiveScore = new ScoreInfo(ruleset: osuRuleset.RulesetInfo)
            {
                Accuracy = 1.0,
                Mods = filtered,
                Statistics = new System.Collections.Generic.Dictionary<osu.Game.Rulesets.Scoring.HitResult, int>
                {
                    [osu.Game.Rulesets.Scoring.HitResult.Perfect] = 3226,
                },
            };

            var finalServerScore = finalLiveScore.DeepClone();
            finalServerScore.MaximumStatistics[osu.Game.Rulesets.Scoring.HitResult.Perfect] = 3226;

            var earlyAttr = (Somtum.Plara.PlaraPerformanceAttributes)plaraCalc.Calculate(earlyScore, attrs);
            var midAttr = (Somtum.Plara.PlaraPerformanceAttributes)plaraCalc.Calculate(midScore, attrs);
            var finalLiveAttr = (Somtum.Plara.PlaraPerformanceAttributes)plaraCalc.Calculate(finalLiveScore, attrs);
            var finalServerAttr = (Somtum.Plara.PlaraPerformanceAttributes)plaraCalc.Calculate(finalServerScore, attrs);

            Assert.Multiple(() =>
            {
                Assert.That(earlyAttr.HasPp, Is.True);
                Assert.That(earlyAttr.Total, Is.GreaterThan(0));
                Assert.That(midAttr.Total, Is.GreaterThan(earlyAttr.Total));
                Assert.That(finalLiveAttr.Total, Is.GreaterThan(midAttr.Total));
                Assert.That(finalLiveAttr.Total, Is.EqualTo(finalServerAttr.Total).Within(1e-9));
            });
        }

        [Test]
        public void TestEntryEqualsDetectsMetadataChanges()
        {
            var a = new APISomtumCustomRuleset
            {
                ID = 26,
                Slug = @"osuspace",
                Name = @"osu!space",
                Assembly = @"osu.Game.Rulesets.Space",
                Version = @"2026.1210.0",
                Icon = @"https://osu.blueskychan.dev/tomyum/rulesets/osuspace/icon",
                DownloadUrl = @"https://example.com/Space.dll",
                Sha256 = @"0634e57f409eeedcba59a4782b9b7907c8872d7bccfdb664d9a7fe7edca2b126",
                Size = 687616,
                Ranking = @"pp",
            };

            var same = new APISomtumCustomRuleset
            {
                ID = 26,
                Slug = @"osuspace",
                Name = @"osu!space",
                Assembly = @"osu.Game.Rulesets.Space",
                Version = @"2026.1210.0",
                Icon = @"https://osu.blueskychan.dev/tomyum/rulesets/osuspace/icon",
                DownloadUrl = @"https://example.com/Space.dll",
                Sha256 = @"0634E57F409EEEDCBA59A4782B9B7907C8872D7BCCFDB664D9A7FE7EDCA2B126",
                Size = 687616,
                Ranking = @"pp",
            };

            var updated = new APISomtumCustomRuleset
            {
                ID = 26,
                Slug = @"osuspace",
                Name = @"osu!space",
                Assembly = @"osu.Game.Rulesets.Space",
                Version = @"2026.1217.0",
                Icon = @"https://osu.blueskychan.dev/tomyum/rulesets/osuspace/icon",
                DownloadUrl = @"https://example.com/Space.dll",
                Sha256 = @"1111111111111111111111111111111111111111111111111111111111111111",
                Size = 687616,
                Ranking = @"pp",
            };

            Assert.Multiple(() =>
            {
                Assert.That(SomtumCustomRulesets.EntryEquals(a, same), Is.True);
                Assert.That(SomtumCustomRulesets.EntryEquals(a, updated), Is.False);
            });
        }

        [Test]
        public void TestHealthProcessorCanFailBlocksEarlyRulesetDeathHandlers()
        {
            var hp = new TestCustomHealthProcessor();
            bool rulesetCharacterDied = false;
            bool playerFailed = false;
            bool allowFail = false;

            // Simulates TouhosuRuleset.CreateHealthProcessor() subscribing TouhosuPlayfield.onFail BEFORE Player.load().
            hp.Failed += () =>
            {
                rulesetCharacterDied = true;
                return true;
            };

            hp.CanFail = () => allowFail;
            hp.Failed += () =>
            {
                if (!allowFail)
                    return false;

                playerFailed = true;
                return true;
            };

            hp.TriggerFailure();

            Assert.Multiple(() =>
            {
                Assert.That(rulesetCharacterDied, Is.False, @"Ruleset death handler must not run while NoFail blocks failure.");
                Assert.That(playerFailed, Is.False);
                Assert.That(hp.HasFailed, Is.False);
            });

            allowFail = true;
            hp.TriggerFailure();

            Assert.Multiple(() =>
            {
                Assert.That(rulesetCharacterDied, Is.True);
                Assert.That(playerFailed, Is.True);
                Assert.That(hp.HasFailed, Is.True);
            });
        }

        [Test]
        public void TestOsuSpaceScrollSpeedAdjustmentViaRulesetConfigManager()
        {
            var spaceInfo = new RulesetInfo
            {
                Name = @"osu!space",
                ShortName = @"osuspaceruleset",
                OnlineID = 26,
            };

            using var spaceConfig = new FakeSpaceRulesetConfigManager(spaceInfo);
            var scrollConfig = (osu.Game.Rulesets.Configuration.ICustomRulesetScrollSpeedConfig)spaceConfig;

            Assert.That(scrollConfig.HasAdjustableScrollSpeed, Is.True);
            Assert.That(spaceConfig.Get<float>(FakeSpaceRulesetSetting.approachRate), Is.EqualTo(40f));

            Assert.That(scrollConfig.TryAdjustScrollSpeed(1, @"F3 / F4", out var incDesc), Is.True);
            Assert.That(spaceConfig.Get<float>(FakeSpaceRulesetSetting.approachRate), Is.EqualTo(41f));
            Assert.That(incDesc.Value.ToString(), Is.EqualTo(@"41 m/s"));

            Assert.That(scrollConfig.TryAdjustScrollSpeed(-1, @"F3 / F4", out var decDesc), Is.True);
            Assert.That(spaceConfig.Get<float>(FakeSpaceRulesetSetting.approachRate), Is.EqualTo(40f));
            Assert.That(decDesc.Value.ToString(), Is.EqualTo(@"40 m/s"));

            spaceConfig.SetValue(FakeSpaceRulesetSetting.approachRate, 200f);
            Assert.That(scrollConfig.TryAdjustScrollSpeed(1, @"F3 / F4", out _), Is.True);
            Assert.That(spaceConfig.Get<float>(FakeSpaceRulesetSetting.approachRate), Is.EqualTo(200f));

            spaceConfig.SetValue(FakeSpaceRulesetSetting.approachRate, 1f);
            Assert.That(scrollConfig.TryAdjustScrollSpeed(-1, @"F3 / F4", out _), Is.True);
            Assert.That(spaceConfig.Get<float>(FakeSpaceRulesetSetting.approachRate), Is.EqualTo(1f));

            var otherInfo = new RulesetInfo { Name = @"touhosu", ShortName = @"Touhosu", OnlineID = 20 };
            using var otherConfig = new FakeSpaceRulesetConfigManager(otherInfo);
            Assert.That(((osu.Game.Rulesets.Configuration.ICustomRulesetScrollSpeedConfig)otherConfig).HasAdjustableScrollSpeed, Is.False);
        }

        [Test]
        public void TestConstrainedIconContainerAcceptsAutoSizedCustomRulesetIcon()
        {
            var autoSizedIcon = new osu.Framework.Graphics.Containers.Container
            {
                AutoSizeAxes = osu.Framework.Graphics.Axes.Both,
                Child = new osu.Framework.Graphics.Shapes.Box { Size = new osuTK.Vector2(32) },
            };

            Assert.Throws<System.InvalidOperationException>(() => autoSizedIcon.Size = new osuTK.Vector2(20));

            osu.Game.Graphics.Containers.ConstrainedIconContainer? wrapped = null;
            Assert.DoesNotThrow(() =>
            {
                wrapped = new osu.Game.Graphics.Containers.ConstrainedIconContainer
                {
                    Icon = autoSizedIcon,
                    Size = new osuTK.Vector2(20),
                };
            });

            Assert.That(wrapped!.Size, Is.EqualTo(new osuTK.Vector2(20)));
        }

        private partial class TestCustomHealthProcessor : osu.Game.Rulesets.Scoring.HealthProcessor
        {
        }

        private enum FakeSpaceRulesetSetting
        {
            approachRate,
            spawnDistance,
        }

        private class FakeSpaceRulesetConfigManager : osu.Game.Rulesets.Configuration.RulesetConfigManager<FakeSpaceRulesetSetting>
        {
            public FakeSpaceRulesetConfigManager(RulesetInfo ruleset)
                : base(null, ruleset)
            {
            }

            protected override void InitialiseDefaults()
            {
                base.InitialiseDefaults();
                SetDefault(FakeSpaceRulesetSetting.approachRate, 40f, 1f, 200f, 1f);
                SetDefault(FakeSpaceRulesetSetting.spawnDistance, 40f, 5f, 250f, 1f);
            }
        }
    }
}
