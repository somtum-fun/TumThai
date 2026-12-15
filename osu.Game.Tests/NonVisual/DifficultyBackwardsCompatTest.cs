// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Rooms;
using MatchType = osu.Game.Online.Rooms.MatchType;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;
using osu.Game.Utils;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class DifficultyBackwardsCompatTest
    {
        [Test]
        public void TestLegacyDifficultyCalculatorFourArgShim()
        {
            var beatmap = new Beatmap<HitObject>
            {
                HitObjects = { new HitObject { StartTime = 100 } }
            };

            var calc = new LegacyDifficultyCalculator(new TestWorkingBeatmap(beatmap));
            var attrs = calc.Calculate(new Mod[] { new TestDoubleTimeMod() });

            Assert.That(calc.LastClockRate, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(calc.LastHitObjectClockRate, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(calc.LastSkillsClockRate, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(attrs.StarRating, Is.EqualTo(18.51).Within(1e-6));
        }

        [Test]
        public async Task TestLegacyPerformanceCalculatorTwoArgShimAndIScoreInfoAdapter()
        {
            var calc = new LegacyPerformanceCalculator();
            var scoreInfo = new ScoreInfo { Accuracy = 0.95, MaxCombo = 200 };
            var diffAttrs = new DifficultyAttributes { StarRating = 5.0 };

            Assert.That(calc.Calculate(scoreInfo, diffAttrs).Total, Is.EqualTo(50.0).Within(1e-6));
            Assert.That(calc.Calculate((IScoreInfo)scoreInfo, diffAttrs).Total, Is.EqualTo(50.0).Within(1e-6));
            Assert.That((await calc.CalculateAsync(scoreInfo, diffAttrs, CancellationToken.None)).Total, Is.EqualTo(50.0).Within(1e-6));

            var soloScore = new SoloScoreInfo
            {
                Accuracy = 0.98,
                MaxCombo = 321,
                TotalScore = 950_000,
                Statistics = new Dictionary<HitResult, int> { [HitResult.Great] = 100 },
                MaximumStatistics = new Dictionary<HitResult, int> { [HitResult.Great] = 100 },
            };

            var soloAttrs = calc.Calculate((IScoreInfo)soloScore, diffAttrs);
            Assert.That(soloAttrs.Total, Is.EqualTo(50.0).Within(1e-6));
            Assert.That(calc.LastScore?.Accuracy, Is.EqualTo(0.98).Within(1e-6));
            Assert.That(calc.LastScore?.MaxCombo, Is.EqualTo(321));
        }

        [Test]
        public void TestDynamicEmittedLegacyRulesetPerformanceCalculator()
        {
            var asmName = new AssemblyName("DynamicLegacyCustomRulesetTest");
            var asmBuilder = AssemblyBuilder.DefineDynamicAssembly(asmName, AssemblyBuilderAccess.Run);
            var modBuilder = asmBuilder.DefineDynamicModule("Main");

            var baseType = typeof(PerformanceCalculator);
            var baseCtor = baseType.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Ruleset) }, null)!;
            var legacyCreateMethod = baseType.GetMethod(
                "CreatePerformanceAttributes",
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { typeof(ScoreInfo), typeof(DifficultyAttributes) },
                null)!;
            var legacyCalculateMethod = baseType.GetMethod(
                nameof(PerformanceCalculator.Calculate),
                BindingFlags.Instance | BindingFlags.Public,
                null,
                new[] { typeof(ScoreInfo), typeof(DifficultyAttributes) },
                null)!;

            Assert.That(legacyCreateMethod, Is.Not.Null);
            Assert.That(legacyCalculateMethod, Is.Not.Null);

            var typeBuilder = modBuilder.DefineType("EmittedLegacyPerformanceCalculator", TypeAttributes.Public | TypeAttributes.Class, baseType);

            var ctorBuilder = typeBuilder.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, new[] { typeof(Ruleset) });
            var ctorIl = ctorBuilder.GetILGenerator();
            ctorIl.Emit(OpCodes.Ldarg_0);
            ctorIl.Emit(OpCodes.Ldarg_1);
            ctorIl.Emit(OpCodes.Call, baseCtor);
            ctorIl.Emit(OpCodes.Ret);

            var overrideBuilder = typeBuilder.DefineMethod(
                "CreatePerformanceAttributes",
                MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig,
                typeof(PerformanceAttributes),
                new[] { typeof(ScoreInfo), typeof(DifficultyAttributes) });
            var il = overrideBuilder.GetILGenerator();
            var attrsLocal = il.DeclareLocal(typeof(PerformanceAttributes));
            il.Emit(OpCodes.Newobj, typeof(PerformanceAttributes).GetConstructor(Type.EmptyTypes)!);
            il.Emit(OpCodes.Stloc, attrsLocal);
            il.Emit(OpCodes.Ldloc, attrsLocal);
            il.Emit(OpCodes.Ldarg_2);
            il.Emit(OpCodes.Callvirt, typeof(DifficultyAttributes).GetProperty(nameof(DifficultyAttributes.StarRating))!.GetGetMethod()!);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Callvirt, typeof(ScoreInfo).GetProperty(nameof(ScoreInfo.Accuracy))!.GetGetMethod()!);
            il.Emit(OpCodes.Mul);
            il.Emit(OpCodes.Ldc_R8, 100.0);
            il.Emit(OpCodes.Mul);
            il.Emit(OpCodes.Callvirt, typeof(PerformanceAttributes).GetProperty(nameof(PerformanceAttributes.Total))!.GetSetMethod()!);
            il.Emit(OpCodes.Ldloc, attrsLocal);
            il.Emit(OpCodes.Ret);
            typeBuilder.DefineMethodOverride(overrideBuilder, legacyCreateMethod);

            var emittedType = typeBuilder.CreateType()!;
            var instance = (PerformanceCalculator)Activator.CreateInstance(emittedType, new TestRuleset())!;

            var score = new ScoreInfo { Accuracy = 0.9 };
            var diff = new DifficultyAttributes { StarRating = 6.0 };

            // Test both IScoreInfo dispatch and direct IL ScoreInfo signature invocation.
            Assert.That(instance.Calculate((IScoreInfo)score, diff).Total, Is.EqualTo(540.0).Within(1e-6));
            var directResult = (PerformanceAttributes)legacyCalculateMethod.Invoke(instance, new object[] { score, diff })!;
            Assert.That(directResult.Total, Is.EqualTo(540.0).Within(1e-6));
        }

        [Test]
        public void TestPinnedCustomRulesetDllLoadsAndCalculatesPerformanceWhenAvailable()
        {
            string? dllPath = Environment.GetEnvironmentVariable("SENTAKKI_DLL_PATH");
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
                Assert.Ignore("SENTAKKI_DLL_PATH not set or file not present; skipping external pinned DLL verification.");

            var assembly = Assembly.LoadFrom(dllPath);
            var rulesetType = assembly.GetExportedTypes().Single(t => !t.IsAbstract && typeof(Ruleset).IsAssignableFrom(t));
            var ruleset = (Ruleset)Activator.CreateInstance(rulesetType)!;

            var beatmap = new OsuBeatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 100, Position = new osuTK.Vector2(256, 192) },
                    new HitCircle { StartTime = 500, Position = new osuTK.Vector2(100, 100) },
                }
            };

            var diffCalc = ruleset.CreateDifficultyCalculator(new TestWorkingBeatmap(beatmap));
            var diffAttrs = diffCalc.Calculate();
            Assert.That(diffAttrs, Is.Not.Null);

            var perfCalc = ruleset.CreatePerformanceCalculator()!;
            Assert.That(perfCalc, Is.Not.Null);

            var scoreInfo = new ScoreInfo(new BeatmapInfo(), ruleset.RulesetInfo)
            {
                Accuracy = 0.99,
                MaxCombo = 2,
                Statistics = new Dictionary<HitResult, int> { [HitResult.Great] = 2 },
                MaximumStatistics = new Dictionary<HitResult, int> { [HitResult.Great] = 2 },
            };

            var perfFromScoreInfo = perfCalc.Calculate(scoreInfo, diffAttrs);
            var perfFromIScoreInfo = perfCalc.Calculate((IScoreInfo)scoreInfo, diffAttrs);
            var perfFromSoloScore = perfCalc.Calculate((IScoreInfo)new SoloScoreInfo
            {
                Accuracy = 0.99,
                MaxCombo = 2,
                Statistics = new Dictionary<HitResult, int> { [HitResult.Great] = 2 },
                MaximumStatistics = new Dictionary<HitResult, int> { [HitResult.Great] = 2 },
            }, diffAttrs);

            Assert.That(perfFromScoreInfo, Is.Not.Null);
            Assert.That(perfFromIScoreInfo.Total, Is.EqualTo(perfFromScoreInfo.Total).Within(1e-6));
            Assert.That(perfFromSoloScore.Total, Is.EqualTo(perfFromScoreInfo.Total).Within(1e-6));
        }

        [Test]
        public void TestOsuModRelaxPerfectTimingUnranked()
        {
            var relax = new OsuModRelax();
            Assert.That(relax.Ranked, Is.True);

            relax.PerfectTiming.Value = true;
            Assert.That(relax.Ranked, Is.False);

            relax.PerfectTiming.Value = false;
            Assert.That(relax.Ranked, Is.True);
        }

        [Test]
        public void TestOsuModDroidValidForMatchConfiguration()
        {
            var droid = new OsuModDroid();
            Assert.That(ModUtils.IsValidModForMatch(droid, required: true, MatchType.HeadToHead, freestyle: false), Is.True);
            Assert.That(ModUtils.IsValidModForMatch(droid, required: false, MatchType.HeadToHead, freestyle: false), Is.True);
            Assert.That(ModUtils.IsValidModForMatch(droid, required: true, MatchType.HeadToHead, freestyle: true), Is.False);
            Assert.That(ModUtils.IsValidModForMatch(droid, required: true, MatchType.Playlists, freestyle: false), Is.True);
        }

        [Test]
        public void TestLegacyHitWindowsSetDifficultyShim()
        {
            var hw = new LegacyHitWindows();
            hw.SetDifficulty(7.5);

            Assert.That(hw.WindowFor(HitResult.Great), Is.EqualTo(50.0).Within(1e-6));
        }

        private class TestDoubleTimeMod : ModDoubleTime
        {
        }

        private class TestRuleset : Ruleset
        {
            public override IEnumerable<Mod> GetModsFor(ModType type) => Enumerable.Empty<Mod>();
            public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null) => throw new NotImplementedException();
            public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) => new PassThroughConverter(beatmap);
            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => new LegacyDifficultyCalculator(beatmap);
            public override string Description => string.Empty;
            public override string ShortName => string.Empty;

            private class PassThroughConverter : IBeatmapConverter
            {
                public event Action<HitObject, IEnumerable<HitObject>>? ObjectConverted
                {
                    add { }
                    remove { }
                }

                public IBeatmap Beatmap { get; }
                public PassThroughConverter(IBeatmap beatmap) => Beatmap = beatmap;
                public bool CanConvert() => true;
                public IBeatmap Convert(CancellationToken cancellationToken = default) => Beatmap;
            }
        }

        private class LegacyDifficultyCalculator : DifficultyCalculator
        {
            public double LastClockRate { get; private set; }
            public double LastHitObjectClockRate { get; private set; }
            public double LastSkillsClockRate { get; private set; }

            public LegacyDifficultyCalculator(IWorkingBeatmap beatmap)
                : base(new TestRuleset().RulesetInfo, beatmap)
            {
            }

            protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills, double clockRate)
            {
                LastClockRate = clockRate;
                return new DifficultyAttributes(mods, 12.34 * clockRate);
            }

            protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, double clockRate)
            {
                LastHitObjectClockRate = clockRate;
                return Enumerable.Empty<DifficultyHitObject>();
            }

            protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods, double clockRate)
            {
                LastSkillsClockRate = clockRate;
                return Array.Empty<Skill>();
            }
        }

        private class LegacyPerformanceCalculator : PerformanceCalculator
        {
            public ScoreInfo? LastScore { get; private set; }

            public LegacyPerformanceCalculator()
                : base(new TestRuleset())
            {
            }

            protected override PerformanceAttributes CreatePerformanceAttributes(ScoreInfo score, DifficultyAttributes attributes)
            {
                LastScore = score;
                return new PerformanceAttributes { Total = attributes.StarRating * 10.0 };
            }
        }

        private class LegacyHitWindows : HitWindows
        {
            public override double WindowFor(HitResult result) => result == HitResult.Great ? 50.0 : 0.0;
        }
    }
}
