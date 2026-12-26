// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Catch;
using osu.Game.Rulesets.Catch.Mods;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osu.Game.Skinning.Triangles;
using osu.Game.Tests.Beatmaps;
using Somtum.Plara;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class SongSelectPpAndCustomKeybindsTest
    {
        [Test]
        public void TestSkinLayoutWithUnknownForkDrawableTypeSanitisesWithoutException()
        {
            const string fork_hud_json = """
            {
              "Version": 1,
              "DrawableInfo": {
                "": [
                  {
                    "Type": "osu.Game.Screens.Play.HUD.MosuCustomPpOverlay, osu.Game, Version=2026.1223.0.0, Culture=neutral, PublicKeyToken=null",
                    "Position": { "x": 10, "y": 10 },
                    "Rotation": 0,
                    "Scale": { "x": 1, "y": 1 },
                    "Anchor": 18,
                    "Origin": 18,
                    "UsesFixedAnchor": true,
                    "Settings": {},
                    "Children": []
                  },
                  {
                    "Type": "osu.Game.Skinning.Triangles.TrianglesPerformancePointsCounter, osu.Game",
                    "Position": { "x": 20, "y": 30 },
                    "Rotation": 0,
                    "Scale": { "x": 1, "y": 1 },
                    "Anchor": 18,
                    "Origin": 18,
                    "UsesFixedAnchor": true,
                    "Settings": {},
                    "Children": []
                  }
                ]
              }
            }
            """;

            var store = new InMemoryByteStore(new Dictionary<string, byte[]>
            {
                [$"{GlobalSkinnableContainers.MainHUDComponents}.json"] = Encoding.UTF8.GetBytes(fork_hud_json),
            });

            TestForkSkin? skin = null;
            Assert.DoesNotThrow(() => skin = new TestForkSkin(new SkinInfo { Name = "ForkSharedSkin" }, store));
            Assert.That(skin, Is.Not.Null);
            Assert.That(skin!.LayoutInfos.ContainsKey(GlobalSkinnableContainers.MainHUDComponents), Is.True);

            var layout = skin.LayoutInfos[GlobalSkinnableContainers.MainHUDComponents];
            Assert.That(layout.AllDrawables.Select(d => d.Type), Is.EquivalentTo(new[] { typeof(TrianglesPerformancePointsCounter) }));
        }

        [Test]
        public void TestSongSelectPerformancePreviewStandardRelaxCatchDaAndPlaraCustomRulesets()
        {
            var osuRuleset = new OsuRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = osuRuleset.RulesetInfo,
                    Status = BeatmapOnlineStatus.Ranked,
                    Difficulty = new BeatmapDifficulty
                    {
                        CircleSize = 4,
                        ApproachRate = 9.2f,
                        OverallDifficulty = 8.5f,
                        DrainRate = 6,
                    },
                }
            };

            for (int i = 0; i < 120; i++)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = i * 220,
                    Position = new osuTK.Vector2((i * 73) % 480, (i * 59) % 340),
                });
            }

            beatmap.BeatmapInfo.TotalObjectCount = beatmap.HitObjects.Count;
            var working = new TestWorkingBeatmap(beatmap);

            // 1. Standard osu! NM
            var diffAttr = osuRuleset.CreateDifficultyCalculator(working).Calculate();
            var perfCalc = PlaraCalculators.CreatePerformanceCalculator(osuRuleset)!;
            var maxPerf = perfCalc.Calculate(createPerfectOsuScore(working, osuRuleset, Array.Empty<Mod>()), diffAttr);
            var starDiff = new StarDifficulty(diffAttr, maxPerf);

            var table = SongSelectPerformancePreview.ComputeCalculator(working, osuRuleset.RulesetInfo, Array.Empty<Mod>(), starDiff);
            Assert.That(table, Is.Not.Null);
            Assert.That(SongSelectPerformancePreview.ComputeCalculator(working, osuRuleset.RulesetInfo, Array.Empty<Mod>(), starDiff), Is.SameAs(table));
            Assert.That(SongSelectPerformancePreview.ComputeCalculator(working, osuRuleset.RulesetInfo, Array.Empty<Mod>(), starDiff, misses: 1), Is.Not.SameAs(table));
            Assert.Throws<OperationCanceledException>(() => SongSelectPerformancePreview.ComputeCalculator(working, osuRuleset.RulesetInfo,
                Array.Empty<Mod>(), starDiff, cancellationToken: new CancellationToken(true)));

            var nmEst = SongSelectPerformancePreview.Compute(working, osuRuleset.RulesetInfo, Array.Empty<Mod>(), starDiff);
            Assert.That(nmEst, Is.Not.Null);
            Assert.That(nmEst!.Value.GrantsRankedPp, Is.True);
            Assert.That(nmEst.Value.Pp99, Is.Not.Null);
            Assert.That(nmEst.Value.Pp98, Is.Not.Null);
            Assert.That(nmEst.Value.Pp95, Is.Not.Null);
            Assert.That(nmEst.Value.Pp100, Is.GreaterThan(nmEst.Value.Pp99!.Value));
            Assert.That(nmEst.Value.Pp99!.Value, Is.GreaterThan(nmEst.Value.Pp98!.Value));
            Assert.That(nmEst.Value.Pp98!.Value, Is.GreaterThan(nmEst.Value.Pp95!.Value));
            Assert.That(SongSelectPerformancePreview.FormatTooltip(nmEst.Value), Does.Not.Contain("if ranked"));

            // 2. Standard osu! + RX (ranked on somtum.fun!)
            Mod[] rxMods = { new OsuModRelax() };
            var rxDiffAttr = osuRuleset.CreateDifficultyCalculator(working).Calculate(rxMods);
            var rxMaxPerf = perfCalc.Calculate(createPerfectOsuScore(working, osuRuleset, rxMods), rxDiffAttr);
            var rxEst = SongSelectPerformancePreview.Compute(working, osuRuleset.RulesetInfo, rxMods, new StarDifficulty(rxDiffAttr, rxMaxPerf));
            Assert.That(rxEst, Is.Not.Null);
            Assert.That(rxEst!.Value.GrantsRankedPp, Is.True);

            // 3. osu!catch + RX + DA (unranked on somtum.fun — must show "(if ranked)")
            var catchRuleset = new CatchRuleset();
            Mod[] catchRxDaMods = { new CatchModRelax(), new CatchModDifficultyAdjust { CircleSize = { Value = 3.0f } } };
            var catchDiffAttr = catchRuleset.CreateDifficultyCalculator(working).Calculate(catchRxDaMods);
            var catchPerfCalc = PlaraCalculators.CreatePerformanceCalculator(catchRuleset)!;
            var catchMaxPerf = catchPerfCalc.Calculate(createPerfectOsuScore(working, catchRuleset, catchRxDaMods), catchDiffAttr);
            var catchEst = SongSelectPerformancePreview.Compute(working, catchRuleset.RulesetInfo, catchRxDaMods, new StarDifficulty(catchDiffAttr, catchMaxPerf));
            Assert.That(catchEst, Is.Not.Null);
            Assert.That(catchEst!.Value.GrantsRankedPp, Is.False);
            Assert.That(SongSelectPerformancePreview.FormatTooltip(catchEst.Value), Does.Contain("(if ranked)"));

            // 4. Pla-ra v2 custom ruleset (osu.Game.Rulesets.Touhosu) vs no-PP custom ruleset (osu.Game.Rulesets.Sandbox)
            var touhosuRuleset = createDynamicCustomRuleset("osu.Game.Rulesets.Touhosu", typeof(FakeTouhosuRuleset));
            var touhosuDiff = PlaraCalculators.CreateDifficultyCalculator(touhosuRuleset, working).Calculate();
            var touhosuPerf = PlaraCalculators.CreatePerformanceCalculator(touhosuRuleset)!
                                              .Calculate(new osu.Game.Scoring.ScoreInfo(working.BeatmapInfo, touhosuRuleset.RulesetInfo) { Accuracy = 1.0 }, touhosuDiff);
            var touhosuEst = SongSelectPerformancePreview.Compute(working, touhosuRuleset.RulesetInfo, Array.Empty<Mod>(), new StarDifficulty(touhosuDiff, touhosuPerf));
            Assert.That(touhosuEst, Is.Not.Null);
            Assert.That(touhosuEst!.Value.GrantsRankedPp, Is.True);
            Assert.That(touhosuEst.Value.Pp99, Is.Not.Null);
            Assert.That(touhosuEst.Value.Pp95, Is.Not.Null);
            Assert.That(touhosuEst.Value.Pp100, Is.GreaterThan(touhosuEst.Value.Pp99!.Value));
            Assert.That(touhosuEst.Value.Pp99!.Value, Is.GreaterThan(touhosuEst.Value.Pp95!.Value));

            var sandboxRuleset = createDynamicCustomRuleset("osu.Game.Rulesets.Sandbox", typeof(FakeSandboxRuleset));
            var sandboxDiff = PlaraCalculators.CreateDifficultyCalculator(sandboxRuleset, working).Calculate();
            var sandboxPerf = PlaraCalculators.CreatePerformanceCalculator(sandboxRuleset)!
                                              .Calculate(new osu.Game.Scoring.ScoreInfo(working.BeatmapInfo, sandboxRuleset.RulesetInfo) { Accuracy = 1.0 }, sandboxDiff);
            var sandboxEst = SongSelectPerformancePreview.Compute(working, sandboxRuleset.RulesetInfo, Array.Empty<Mod>(), new StarDifficulty(sandboxDiff, sandboxPerf));
            Assert.That(sandboxEst, Is.Null);

            // 5. Website-style ComputeCalculator: 95/97/98/99/100 + custom 98.5% + misses + custom DT 1.35x rate
            var dt = new OsuModDoubleTime { SpeedChange = { Value = 1.35 } };
            Mod[] dtMods = { dt };
            var dtDiff = osuRuleset.CreateDifficultyCalculator(working).Calculate(dtMods);
            var dtPerf = PlaraCalculators.CreatePerformanceCalculator(osuRuleset)!
                                         .Calculate(createPerfectOsuScore(working, osuRuleset, dtMods), dtDiff);
            var calc0Miss = SongSelectPerformancePreview.ComputeCalculator(working, osuRuleset.RulesetInfo, dtMods, new StarDifficulty(dtDiff, dtPerf), misses: 0, customAccuracy: 0.985);
            Assert.That(calc0Miss, Is.Not.Null);
            Assert.That(calc0Miss!.GrantsRankedPp, Is.True);
            Assert.That(calc0Miss.Results.Any(r => r.IsCustom), Is.True);

            var calc3Miss = SongSelectPerformancePreview.ComputeCalculator(working, osuRuleset.RulesetInfo, dtMods, new StarDifficulty(dtDiff, dtPerf), misses: 3, customAccuracy: 0.985);
            Assert.That(calc3Miss, Is.Not.Null);
            Assert.That(calc3Miss!.MaxAchievableAccuracy, Is.Not.Null);
            Assert.That(calc3Miss.Results[^1].Pp!.Value, Is.LessThan(calc0Miss.Results[^1].Pp!.Value));

            var touhosuCalc2Miss = SongSelectPerformancePreview.ComputeCalculator(working, touhosuRuleset.RulesetInfo, Array.Empty<Mod>(), new StarDifficulty(touhosuDiff, touhosuPerf), misses: 2, customAccuracy: 0.965);
            Assert.That(touhosuCalc2Miss, Is.Not.Null);
            Assert.That(touhosuCalc2Miss!.IsCustomRuleset, Is.True);
            Assert.That(touhosuCalc2Miss.Results.Any(r => r.IsCustom), Is.True);
            Assert.That(touhosuCalc2Miss.Results[^1].Pp!.Value, Is.LessThan(touhosuEst.Value.Pp100));
        }

        [Test]
        public void TestDynamicCustomRulesetRegistersRealmKeyBindingsImmediately()
        {
            using var storage = new TemporaryNativeStorage($"touhosu-keybinds-{Guid.NewGuid():N}");
            using var realm = new RealmAccess(storage, "client.realm");
            var store = new RealmKeyBindingStore(realm, new ReadableKeyCombinationProvider());

            var touhosuInfo = new FakeTouhosuRuleset().RulesetInfo;

            // Simulate custom ruleset installed dynamically after initial startup registration.
            store.RegisterRulesets(new[] { touhosuInfo });

            var persisted = realm.Run(r => r.All<RealmKeyBinding>().Where(b => b.RulesetName == "touhosu" && b.Variant == 0).Detach());
            Assert.That(persisted, Has.Count.EqualTo(6));

            // Idempotent re-registration must not duplicate bindings.
            store.RegisterRulesets(new[] { touhosuInfo });
            var persistedAfterSecondCall = realm.Run(r => r.All<RealmKeyBinding>().Where(b => b.RulesetName == "touhosu" && b.Variant == 0).Detach());
            Assert.That(persistedAfterSecondCall, Has.Count.EqualTo(6));
        }

        private static osu.Game.Scoring.ScoreInfo createPerfectOsuScore(WorkingBeatmap working, Ruleset ruleset, Mod[] mods)
        {
            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, mods);
            var processor = ruleset.CreateScoreProcessor();
            processor.Mods.Value = mods;
            processor.ApplyBeatmap(playable);

            return new osu.Game.Scoring.ScoreInfo(working.BeatmapInfo, ruleset.RulesetInfo)
            {
                Passed = true,
                Accuracy = 1.0,
                Mods = mods,
                MaxCombo = processor.MaximumCombo,
                Combo = processor.MaximumCombo,
                Statistics = new Dictionary<osu.Game.Rulesets.Scoring.HitResult, int>(processor.MaximumStatistics),
                MaximumStatistics = new Dictionary<osu.Game.Rulesets.Scoring.HitResult, int>(processor.MaximumStatistics),
            };
        }

        private class TestForkSkin : Skin
        {
            public TestForkSkin(SkinInfo skin, IResourceStore<byte[]> resources)
                : base(skin, null, resources)
            {
            }

            public override ISample? GetSample(osu.Game.Audio.ISampleInfo sampleInfo) => null;
            public override Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => null;
            public override IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) => null;
        }

        private class InMemoryByteStore : IResourceStore<byte[]>
        {
            private readonly IReadOnlyDictionary<string, byte[]> files;

            public InMemoryByteStore(IReadOnlyDictionary<string, byte[]> files)
            {
                this.files = files;
            }

            public byte[] Get(string name) => files.GetValueOrDefault(name)!;
            public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));
            public Stream? GetStream(string name) => files.TryGetValue(name, out byte[]? bytes) ? new MemoryStream(bytes, writable: false) : null;
            public IEnumerable<string> GetAvailableResources() => files.Keys;
            public void Dispose() { }
        }

        public enum FakeTouhosuAction
        {
            MoveLeft,
            MoveRight,
            MoveUp,
            MoveDown,
            Shoot,
            Focus,
        }

        public class FakeTouhosuRuleset : Ruleset
        {
            public FakeTouhosuRuleset()
            {
                RulesetInfo.OnlineID = 920;
            }

            public override string Description => "touhosu";
            public override string ShortName => "touhosu";

            public override IEnumerable<KeyBinding> GetDefaultKeyBindings(int variant = 0) => new[]
            {
                new KeyBinding(InputKey.Left, FakeTouhosuAction.MoveLeft),
                new KeyBinding(InputKey.Right, FakeTouhosuAction.MoveRight),
                new KeyBinding(InputKey.Up, FakeTouhosuAction.MoveUp),
                new KeyBinding(InputKey.Down, FakeTouhosuAction.MoveDown),
                new KeyBinding(InputKey.Z, FakeTouhosuAction.Shoot),
                new KeyBinding(InputKey.LShift, FakeTouhosuAction.Focus),
            };

            public override IEnumerable<Mod> GetModsFor(ModType type) => Array.Empty<Mod>();
            public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null) => throw new NotImplementedException();
            public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) => new OsuRuleset().CreateBeatmapConverter(beatmap);
            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => new OsuRuleset().CreateDifficultyCalculator(beatmap);
        }

        public class FakeSandboxRuleset : FakeTouhosuRuleset
        {
            public FakeSandboxRuleset()
            {
                RulesetInfo.OnlineID = 999;
            }

            public override string Description => "sandbox";
            public override string ShortName => "sandbox";
        }

        private static Ruleset createDynamicCustomRuleset(string assemblyName, Type baseRulesetType)
        {
            var asmBuilder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.Run);
            var modBuilder = asmBuilder.DefineDynamicModule("Main");
            var typeBuilder = modBuilder.DefineType($"{assemblyName}.DynamicRuleset", TypeAttributes.Public | TypeAttributes.Class, baseRulesetType);
            Type created = typeBuilder.CreateType()!;
            var instance = (Ruleset)Activator.CreateInstance(created)!;
            RulesetStore.RuntimeLoadedTypes[instance.RulesetInfo.InstantiationInfo] = created;
            return instance;
        }
    }
}
