// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Replays;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Beatmaps.Formats;
using osu.Game.Tests.Resources;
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

        [Test]
        public void TestScoreInfoCloneVariantsDetachGameplayHitObjectsAndSkipEmptyHitWindows()
        {
            var timedHitObject = new HitCircle();
            timedHitObject.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var bulletHitObject = new EmptyWindowsHitObject();
            bulletHitObject.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var scoreInfo = new ScoreInfo
            {
                HealthGraph = new List<HealthValue> { new HealthValue(0, 1.0), new HealthValue(1000, 0.8) },
            };

            for (int i = 0; i < 60; i++)
                scoreInfo.HitEvents.Add(new HitEvent((i % 11) - 5.0, 1.0, HitResult.Great, timedHitObject, timedHitObject, null));

            for (int i = 0; i < 5000; i++)
                scoreInfo.HitEvents.Add(new HitEvent(0, 1.0, HitResult.IgnoreHit, bulletHitObject, bulletHitObject, null));

            var submissionClone = scoreInfo.CloneForSubmission();
            Assert.That(submissionClone.HitEvents, Is.Empty);
            Assert.That(submissionClone.HealthGraph, Is.Empty);

            var offsetClone = scoreInfo.CloneForOffsetReference();
            Assert.That(offsetClone.HitEvents, Has.Count.EqualTo(60));
            Assert.That(offsetClone.HealthGraph, Is.Empty);
            Assert.That(offsetClone.HitEvents.CalculateMedianHitError(), Is.EqualTo(scoreInfo.HitEvents.CalculateMedianHitError()));
            Assert.That(offsetClone.HitEvents.CalculateUnstableRate()?.Result, Is.EqualTo(scoreInfo.HitEvents.CalculateUnstableRate()?.Result));

            foreach (var ev in offsetClone.HitEvents)
            {
                Assert.That(ev.HitObject, Is.Not.SameAs(timedHitObject));
                Assert.That(ev.LastHitObject, Is.Null);
            }
        }

        [Test]
        public void TestLegacyScoreEncoderMultiChunkRoundTrip()
        {
            var ruleset = new OsuRuleset().RulesetInfo;
            var scoreInfo = TestResources.CreateTestScoreInfo(ruleset);
            var beatmap = new TestBeatmap(ruleset);
            var replay = new Replay();

            // 1,500 frames (~38 KB ASCII) spans multiple 8,000-char StringBuilder chunks.
            for (int i = 0; i < 1500; i++)
            {
                replay.Frames.Add(new LegacyReplayFrame(
                    i * 16,
                    (i * 7) % 512,
                    (i * 13) % 384,
                    i % 2 == 0 ? ReplayButtonState.Left1 : ReplayButtonState.None));
            }

            var score = new Score
            {
                ScoreInfo = scoreInfo,
                Replay = replay,
            };

            using var ms = new MemoryStream();
            new LegacyScoreEncoder(score, beatmap).Encode(ms, leaveOpen: true);
            ms.Seek(0, SeekOrigin.Begin);

            var decoded = new LegacyScoreDecoderTest.TestLegacyScoreDecoder(LegacyBeatmapDecoder.LATEST_VERSION).Parse(ms);
            Assert.That(decoded.Replay.Frames, Has.Count.EqualTo(replay.Frames.Count));

            var first = (OsuReplayFrame)decoded.Replay.Frames[0];
            var last = (OsuReplayFrame)decoded.Replay.Frames[^1];
            Assert.That(first.Time, Is.EqualTo(0));
            Assert.That(first.Actions, Contains.Item(OsuAction.LeftButton));
            Assert.That(last.Time, Is.EqualTo(1499 * 16));
            Assert.That(last.Position.X, Is.EqualTo((1499 * 7) % 512));
            Assert.That(last.Position.Y, Is.EqualTo((1499 * 13) % 384));
            Assert.That(last.Actions, Is.Empty);
        }

        private class EmptyWindowsHitObject : HitObject
        {
            protected override HitWindows CreateHitWindows() => HitWindows.Empty;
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
