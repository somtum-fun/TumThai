// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Tests.Beatmaps;
using Somtum.Plara;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public partial class PlaraAndCustomRulesetCrashRegressionTest
    {
        [Test]
        public void TestPlaraCalculateTimedMatchesCalculateAndAvoidsQuadraticAllocation()
        {
            var beatmap = new Beatmap();

            // 5,000 objects in tight 20-object bursts (simulating dense touhosu bullet-hell conversions).
            for (int i = 0; i < 5000; i++)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = (i / 20) * 100,
                });
            }

            var ruleset = new OsuRuleset();
            beatmap.BeatmapInfo.Ruleset = ruleset.RulesetInfo;
            var working = new TestWorkingBeatmap(beatmap);

            var full = (PlaraDifficultyAttributes)new PlaraDifficultyCalculator(ruleset.RulesetInfo, working, 0.25).Calculate(Array.Empty<Mod>());

            long allocBefore = GC.GetTotalAllocatedBytes(true);
            var timed = new PlaraDifficultyCalculator(ruleset.RulesetInfo, working, 0.25).CalculateTimed(Array.Empty<Mod>());
            long allocBytes = GC.GetTotalAllocatedBytes(true) - allocBefore;

            Assert.That(timed.Count, Is.EqualTo(beatmap.HitObjects.Count));

            var finalTimed = (PlaraDifficultyAttributes)timed[^1].Attributes;
            Assert.That(finalTimed.StarRating, Is.EqualTo(full.StarRating));
            Assert.That(finalTimed.Density, Is.EqualTo(full.Density));
            Assert.That(finalTimed.Stamina, Is.EqualTo(full.Stamina));
            Assert.That(finalTimed.Rhythm, Is.EqualTo(full.Rhythm));
            Assert.That(finalTimed.ObjectCount, Is.EqualTo(full.ObjectCount));
            Assert.That(finalTimed.MaxCombo, Is.EqualTo(full.MaxCombo));

            // Before the incremental fix, 5,000 objects allocated >150 MB of LOH list copies; after the fix it stays well under 30 MB.
            Assert.That(allocBytes, Is.LessThan(30L * 1024 * 1024), $@"Expected bounded allocations in CalculateTimed, got {allocBytes / (1024 * 1024)} MB");

            // Verify cancellation stops promptly inside CalculateTimed.
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.Throws<OperationCanceledException>(() =>
                new PlaraDifficultyCalculator(ruleset.RulesetInfo, working, 0.25).CalculateTimed(Array.Empty<Mod>(), cts.Token));
        }

        [Test]
        public void TestOfficialAndTestDrawableHitObjectStillThrowsOnDuplicateApplyResult()
        {
            var dho = new TestDuplicateApplyDrawableHitObject(new HitCircle());
            var clock = new FramedClock(new ManualClock { CurrentTime = 1000 });
            clock.ProcessFrame();
            dho.Clock = clock;

            dho.TriggerMinResult();
            Assert.That(dho.Result.Type, Is.EqualTo(HitResult.Miss));

            Assert.Throws<InvalidOperationException>(() => dho.TriggerMaxResult());
        }

        [Test]
        public void TestThirdPartyCustomRulesetDuplicateApplyResultPreservesFirstResult()
        {
            var asmBuilder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(@"osu.Game.Rulesets.FakeCustomTest"), AssemblyBuilderAccess.Run);
            var modBuilder = asmBuilder.DefineDynamicModule(@"Main");
            var typeBuilder = modBuilder.DefineType(
                @"FakeCustomDrawableHitObject",
                TypeAttributes.Public | TypeAttributes.Class,
                typeof(DrawableHitObject));

            var baseCtor = typeof(DrawableHitObject).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(HitObject) }, null)!;
            var ctor = typeBuilder.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, new[] { typeof(HitObject) });
            var ctorIl = ctor.GetILGenerator();
            ctorIl.Emit(OpCodes.Ldarg_0);
            ctorIl.Emit(OpCodes.Ldarg_1);
            ctorIl.Emit(OpCodes.Call, baseCtor);
            ctorIl.Emit(OpCodes.Ret);

            var applyMin = typeof(DrawableHitObject).GetMethod(@"ApplyMinResult", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var applyMax = typeof(DrawableHitObject).GetMethod(@"ApplyMaxResult", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var triggerMin = typeBuilder.DefineMethod(@"TriggerMin", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
            var minIl = triggerMin.GetILGenerator();
            minIl.Emit(OpCodes.Ldarg_0);
            minIl.Emit(OpCodes.Call, applyMin);
            minIl.Emit(OpCodes.Ret);

            var triggerMax = typeBuilder.DefineMethod(@"TriggerMax", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
            var maxIl = triggerMax.GetILGenerator();
            maxIl.Emit(OpCodes.Ldarg_0);
            maxIl.Emit(OpCodes.Call, applyMax);
            maxIl.Emit(OpCodes.Ret);

            Type customType = typeBuilder.CreateType()!;
            var dho = (DrawableHitObject)Activator.CreateInstance(customType, new HitCircle())!;
            var clock = new FramedClock(new ManualClock { CurrentTime = 1000 });
            clock.ProcessFrame();
            dho.Clock = clock;

            int resultEvents = 0;
            dho.OnNewResult += (_, _) => resultEvents++;

            customType.GetMethod(@"TriggerMin")!.Invoke(dho, null);
            Assert.DoesNotThrow(() => customType.GetMethod(@"TriggerMax")!.Invoke(dho, null));

            Assert.That(dho.Result.Type, Is.EqualTo(HitResult.Miss));
            Assert.That(resultEvents, Is.EqualTo(1));
        }

        private partial class TestDuplicateApplyDrawableHitObject : DrawableHitObject
        {
            public TestDuplicateApplyDrawableHitObject(HitObject hitObject)
                : base(hitObject)
            {
            }

            public void TriggerMinResult() => ApplyMinResult();
            public void TriggerMaxResult() => ApplyMaxResult();
        }
    }
}
