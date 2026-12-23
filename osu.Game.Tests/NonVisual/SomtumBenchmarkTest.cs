// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.Configuration;
using osu.Game.Performance;
using osu.Game.Rulesets.Osu;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class SomtumBenchmarkTest
    {
        [Test]
        public void TestCliArgsParsing()
        {
            Assert.That(SomtumBenchmarkOptions.TryParse(null, out _), Is.False);
            Assert.That(SomtumBenchmarkOptions.TryParse(new[] { "--tournament" }, out _), Is.False);

            Assert.That(SomtumBenchmarkOptions.TryParse(new[] { "--bench=current", "--bench-seconds=2.5", "--bench-out=/tmp/out.json", "--bench-keep-open" }, out var opts), Is.True);
            Assert.That(opts.Enabled, Is.True);
            Assert.That(opts.AutoStart, Is.True);
            Assert.That(opts.AutoExit, Is.False);
            Assert.That(opts.Mode, Is.EqualTo(SomtumBenchmarkMode.CurrentSettings));
            Assert.That(opts.StageDurationSeconds, Is.EqualTo(2.5));
            Assert.That(opts.OutputPath, Is.EqualTo("/tmp/out.json"));

            // Space-separated CLI flags (--bench-out <path>, --bench-seconds <sec>, --bench current)
            Assert.That(SomtumBenchmarkOptions.TryParse(new[] { "--bench", "current", "--bench-seconds", "1.5", "--bench-out", "/tmp/mbp2011.json" }, out var spaceOpts), Is.True);
            Assert.That(spaceOpts.Mode, Is.EqualTo(SomtumBenchmarkMode.CurrentSettings));
            Assert.That(spaceOpts.StageDurationSeconds, Is.EqualTo(1.5));
            Assert.That(spaceOpts.OutputPath, Is.EqualTo("/tmp/mbp2011.json"));

            // Legacy iGPU & software renderer preset detection
            var (hd3000Preset, hd3000Reason) = PerformancePresetHelper.RecommendForCurrentDevice("Mesa Intel(R) HD Graphics 3000 (SNB GT2)");
            Assert.That(hd3000Preset, Is.EqualTo(PerformancePreset.ExtremePotato));
            Assert.That(hd3000Reason, Does.Contain("HD Graphics 3000"));

            var (hd4000Preset, _) = PerformancePresetHelper.RecommendForCurrentDevice("Mesa Intel(R) HD Graphics 4000 (IVB GT2)");
            Assert.That(hd4000Preset, Is.EqualTo(PerformancePreset.Potato));

            var (llvmPreset, _) = PerformancePresetHelper.RecommendForCurrentDevice("llvmpipe (LLVM 21.1.8, 256 bits)");
            Assert.That(llvmPreset, Is.EqualTo(PerformancePreset.ExtremePotato));
        }

        [Test]
        public void TestStageSampleCollectorAndPresetRecommendation()
        {
            var collector = new SomtumStageSampleCollector(512);
            collector.Begin();

            for (int i = 0; i < 99; i++)
                collector.RecordFrame(2.0, drawHz: 500, updateHz: 1000, inputHz: 1000, audioHz: 1000);

            // 1 slow frame (20 ms = 50 fps) -> worst 1% of 100 frames is this single 20 ms frame -> 1% low = 50 fps.
            collector.RecordFrame(20.0, drawHz: 50, updateHz: 1000, inputHz: 1000, audioHz: 1000);

            var stage = collector.Finish("gameplay_dense", captureGlobalStatistics: false);
            Assert.That(stage.Frames, Is.EqualTo(100));
            Assert.That(stage.P50Ms, Is.EqualTo(2.0).Within(0.01));
            Assert.That(stage.MaxMs, Is.EqualTo(20.0).Within(0.01));
            Assert.That(stage.Low1PctFps, Is.EqualTo(50.0).Within(0.2));
            Assert.That(stage.StutterFramesOver167Ms, Is.EqualTo(1));

            var (preset, _) = SomtumBenchmarkAnalyzer.RecommendPreset(new[]
            {
                new SomtumBenchmarkStageResult { Name = "gameplay_dense", Frames = 300, AvgFps = 420, Low1PctFps = 260 },
                new SomtumBenchmarkStageResult { Name = "fbo_overdraw_blur", Frames = 300, AvgFps = 310, Low1PctFps = 210 },
            });

            if (!osu.Framework.RuntimeInfo.IsMobile)
                Assert.That(preset, Is.EqualTo(PerformancePreset.High));
        }

        [Test]
        public void TestCpuMicroBenchmarksAndJsonSerialization()
        {
            var cpu = SomtumBenchmarkAnalyzer.RunCpuMicroBenchmarks(new OsuRuleset().RulesetInfo);
            Assert.That(cpu.PlaraObjects, Is.EqualTo(2500));
            Assert.That(cpu.PlaraTimedMs, Is.GreaterThan(0));
            Assert.That(cpu.ReplayFrames, Is.EqualTo(3000));
            Assert.That(cpu.ReplayEncodedBytes, Is.GreaterThan(100));

            var report = new SomtumBenchmarkReport
            {
                CpuMicrobench = cpu,
                RecommendedPreset = "High",
            };

            string json = JsonConvert.SerializeObject(report);
            Assert.That(json, Does.Contain("\"plara_objects\":2500"));
            Assert.That(json, Does.Contain("\"replay_frames\":3000"));
        }
    }
}
