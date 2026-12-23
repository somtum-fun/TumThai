// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using osu.Framework;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Textures;
using osu.Framework.Statistics;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Replays;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Skinning;
using osu.Game.Users;
using osuTK;
using Somtum.Plara;

namespace osu.Game.Performance
{
    public enum SomtumBenchmarkMode
    {
        Uncapped = 0,
        CurrentSettings = 1,
    }

    public sealed class SomtumBenchmarkOptions
    {
        public bool Enabled { get; init; }
        public bool AutoStart { get; init; }
        public bool AutoExit { get; init; }
        public SomtumBenchmarkMode Mode { get; init; } = SomtumBenchmarkMode.Uncapped;
        public double StageDurationSeconds { get; init; } = 3.0;
        public string? OutputPath { get; init; }

        public static bool HasBenchmarkArg(string[]? args)
            => TryParse(args, out _);

        public static bool TryParse(string[]? args, out SomtumBenchmarkOptions options)
        {
            options = new SomtumBenchmarkOptions();

            if (args == null || args.Length == 0)
                return false;

            bool enabled = false;
            var mode = SomtumBenchmarkMode.Uncapped;
            double stageSeconds = 3.0;
            string? outputPath = null;
            bool autoExit = true;

            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i];
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                string[] parts = raw.Split('=', 2);
                string key = parts[0].Trim();
                string val = parts.Length > 1 ? parts[1].Trim() : string.Empty;

                string consumeNextIfPresent()
                {
                    if (!string.IsNullOrEmpty(val))
                        return val;

                    if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].TrimStart().StartsWith("--", StringComparison.Ordinal))
                        return args[++i].Trim();

                    return string.Empty;
                }

                switch (key)
                {
                    case "--bench":
                    case "--benchmark":
                        enabled = true;
                        string modeVal = val;
                        if (string.IsNullOrEmpty(modeVal) && i + 1 < args.Length)
                        {
                            string peek = args[i + 1].Trim();
                            if (peek.Equals("current", StringComparison.OrdinalIgnoreCase) || peek.Equals("uncapped", StringComparison.OrdinalIgnoreCase))
                                modeVal = args[++i].Trim();
                        }

                        if (modeVal.Equals("current", StringComparison.OrdinalIgnoreCase))
                            mode = SomtumBenchmarkMode.CurrentSettings;
                        else if (modeVal.Equals("uncapped", StringComparison.OrdinalIgnoreCase))
                            mode = SomtumBenchmarkMode.Uncapped;
                        break;

                    case "--bench-out":
                        enabled = true;
                        string outVal = consumeNextIfPresent();
                        if (!string.IsNullOrEmpty(outVal))
                            outputPath = outVal;
                        break;

                    case "--bench-seconds":
                        enabled = true;
                        string secVal = consumeNextIfPresent();
                        if (double.TryParse(secVal, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed) && parsed >= 0.5 && parsed <= 60)
                            stageSeconds = parsed;
                        break;

                    case "--bench-keep-open":
                        enabled = true;
                        autoExit = false;
                        break;
                }
            }

            if (!enabled)
                return false;

            options = new SomtumBenchmarkOptions
            {
                Enabled = true,
                AutoStart = true,
                AutoExit = autoExit,
                Mode = mode,
                StageDurationSeconds = stageSeconds,
                OutputPath = outputPath,
            };

            return true;
        }
    }

    public sealed class SomtumBenchmarkReport
    {
        [JsonProperty("schema_version")]
        public int SchemaVersion { get; set; } = 1;

        [JsonProperty("timestamp_utc")]
        public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;

        [JsonProperty("mode")]
        public string Mode { get; set; } = "uncapped";

        [JsonProperty("warmup_ms")]
        public double WarmupMs { get; set; }

        [JsonProperty("device")]
        public SomtumBenchmarkDeviceInfo Device { get; set; } = new SomtumBenchmarkDeviceInfo();

        [JsonProperty("settings")]
        public SomtumBenchmarkSettingsInfo Settings { get; set; } = new SomtumBenchmarkSettingsInfo();

        [JsonProperty("stages")]
        public List<SomtumBenchmarkStageResult> Stages { get; set; } = new List<SomtumBenchmarkStageResult>();

        [JsonProperty("cpu_microbench")]
        public SomtumCpuMicroBenchmarkResult CpuMicrobench { get; set; } = new SomtumCpuMicroBenchmarkResult();

        [JsonProperty("recommended_preset")]
        public string RecommendedPreset { get; set; } = string.Empty;

        [JsonProperty("recommended_reason")]
        public string RecommendedReason { get; set; } = string.Empty;
    }

    public sealed class SomtumBenchmarkDeviceInfo
    {
        [JsonProperty("game_version")]
        public string GameVersion { get; set; } = string.Empty;

        [JsonProperty("os_platform")]
        public string OsPlatform { get; set; } = RuntimeInfo.OS.ToString();

        [JsonProperty("os_description")]
        public string OsDescription { get; set; } = RuntimeInformation.OSDescription;

        [JsonProperty("architecture")]
        public string Architecture { get; set; } = RuntimeInformation.ProcessArchitecture.ToString();

        [JsonProperty("dotnet_version")]
        public string DotnetVersion { get; set; } = RuntimeInformation.FrameworkDescription;

        [JsonProperty("processor_count")]
        public int ProcessorCount { get; set; } = Environment.ProcessorCount;

        [JsonProperty("total_ram_mb")]
        public long TotalRamMb { get; set; }

        [JsonProperty("renderer")]
        public string Renderer { get; set; } = string.Empty;

        [JsonProperty("gpu_adapter")]
        public string GpuAdapter { get; set; } = string.Empty;

        [JsonProperty("window_width")]
        public int WindowWidth { get; set; }

        [JsonProperty("window_height")]
        public int WindowHeight { get; set; }

        [JsonProperty("audio_output_latency_ms")]
        public double AudioOutputLatencyMs { get; set; }

        [JsonProperty("thermal_status")]
        public string ThermalStatus { get; set; } = string.Empty;

        [JsonProperty("low_power_mode")]
        public bool LowPowerMode { get; set; }
    }

    public sealed class SomtumBenchmarkSettingsInfo
    {
        [JsonProperty("execution_mode")]
        public string ExecutionMode { get; set; } = string.Empty;

        [JsonProperty("frame_sync")]
        public string FrameSync { get; set; } = string.Empty;

        [JsonProperty("performance_preset")]
        public string PerformancePreset { get; set; } = string.Empty;

        [JsonProperty("menu_frame_rate")]
        public string MenuFrameRate { get; set; } = string.Empty;

        [JsonProperty("menu_render_scale")]
        public float MenuRenderScale { get; set; }

        [JsonProperty("gameplay_render_scale")]
        public float GameplayRenderScale { get; set; }

        [JsonProperty("potato_mode")]
        public bool PotatoMode { get; set; }

        [JsonProperty("ultra_potato_mode")]
        public bool UltraPotatoMode { get; set; }
    }

    public sealed class SomtumBenchmarkStageResult
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("frames")]
        public int Frames { get; set; }

        [JsonProperty("duration_ms")]
        public double DurationMs { get; set; }

        [JsonProperty("avg_fps")]
        public double AvgFps { get; set; }

        [JsonProperty("low_1_pct_fps")]
        public double Low1PctFps { get; set; }

        [JsonProperty("low_0_1_pct_fps")]
        public double Low01PctFps { get; set; }

        [JsonProperty("p50_ms")]
        public double P50Ms { get; set; }

        [JsonProperty("p95_ms")]
        public double P95Ms { get; set; }

        [JsonProperty("p99_ms")]
        public double P99Ms { get; set; }

        [JsonProperty("p99_9_ms")]
        public double P999Ms { get; set; }

        [JsonProperty("max_ms")]
        public double MaxMs { get; set; }

        [JsonProperty("stutter_frames_over_16_7ms")]
        public int StutterFramesOver167Ms { get; set; }

        [JsonProperty("stutter_frames_over_33_3ms")]
        public int StutterFramesOver333Ms { get; set; }

        [JsonProperty("draw_hz")]
        public double DrawHz { get; set; }

        [JsonProperty("update_hz")]
        public double UpdateHz { get; set; }

        [JsonProperty("input_hz")]
        public double InputHz { get; set; }

        [JsonProperty("audio_hz")]
        public double AudioHz { get; set; }

        [JsonProperty("allocated_mb")]
        public double AllocatedMb { get; set; }

        [JsonProperty("alloc_kb_per_sec")]
        public double AllocKbPerSec { get; set; }

        [JsonProperty("alloc_bytes_per_frame")]
        public double AllocBytesPerFrame { get; set; }

        [JsonProperty("gen0_collections")]
        public int Gen0Collections { get; set; }

        [JsonProperty("gen1_collections")]
        public int Gen1Collections { get; set; }

        [JsonProperty("gen2_collections")]
        public int Gen2Collections { get; set; }

        [JsonProperty("gc_pause_ms")]
        public double GcPauseMs { get; set; }

        [JsonProperty("heap_mb")]
        public double HeapMb { get; set; }

        [JsonProperty("loh_mb")]
        public double LohMb { get; set; }

        [JsonProperty("global_counters")]
        public Dictionary<string, string> GlobalCounters { get; set; } = new Dictionary<string, string>();
    }

    public sealed class SomtumCpuMicroBenchmarkResult
    {
        [JsonProperty("plara_objects")]
        public int PlaraObjects { get; set; }

        [JsonProperty("plara_timed_ms")]
        public double PlaraTimedMs { get; set; }

        [JsonProperty("plara_alloc_kb")]
        public double PlaraAllocKb { get; set; }

        [JsonProperty("replay_frames")]
        public int ReplayFrames { get; set; }

        [JsonProperty("replay_encode_ms")]
        public double ReplayEncodeMs { get; set; }

        [JsonProperty("replay_encoded_bytes")]
        public int ReplayEncodedBytes { get; set; }

        [JsonProperty("replay_alloc_kb")]
        public double ReplayAllocKb { get; set; }
    }

    /// <summary>
    /// Pre-allocated frame-time and GC telemetry collector so benchmark recording introduces zero per-frame heap allocations.
    /// </summary>
    public sealed class SomtumStageSampleCollector
    {
        private readonly double[] frameTimesMs;
        private int count;

        private long startTimestamp;
        private long startAllocatedBytes;
        private TimeSpan startGcPause;
        private int startGen0;
        private int startGen1;
        private int startGen2;

        private double drawHzSum;
        private double updateHzSum;
        private double inputHzSum;
        private double audioHzSum;
        private int hzSamples;

        public SomtumStageSampleCollector(int maxFrames = 65536)
        {
            frameTimesMs = new double[Math.Max(256, maxFrames)];
        }

        public int SampleCount => count;

        private readonly object sync = new object();

        public void Begin()
        {
            lock (sync)
            {
                count = 0;
                drawHzSum = 0;
                updateHzSum = 0;
                inputHzSum = 0;
                audioHzSum = 0;
                hzSamples = 0;

                startGen0 = GC.CollectionCount(0);
                startGen1 = GC.CollectionCount(1);
                startGen2 = GC.CollectionCount(2);
                startGcPause = GC.GetTotalPauseDuration();
                startAllocatedBytes = GC.GetTotalAllocatedBytes(false);
                startTimestamp = Stopwatch.GetTimestamp();
            }
        }

        public void RecordFrame(double frameDeltaMs, double drawHz = 0, double updateHz = 0, double inputHz = 0, double audioHz = 0)
        {
            if (frameDeltaMs <= 0 || double.IsNaN(frameDeltaMs) || double.IsInfinity(frameDeltaMs))
                return;

            lock (sync)
            {
                if (count < frameTimesMs.Length)
                    frameTimesMs[count++] = frameDeltaMs;

                if (drawHz > 0 || updateHz > 0)
                {
                    drawHzSum += drawHz;
                    updateHzSum += updateHz;
                    inputHzSum += inputHz;
                    audioHzSum += audioHz;
                    hzSamples++;
                }
            }
        }

        public SomtumBenchmarkStageResult Finish(string name, bool captureGlobalStatistics = true)
        {
            int snapshotCount;
            double[] sorted;
            double wallMs;
            long allocDelta;
            double gcPauseMs;
            int gen0, gen1, gen2;
            double avgDrawHz, avgUpdateHz, avgInputHz, avgAudioHz;

            lock (sync)
            {
                wallMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
                allocDelta = Math.Max(0, GC.GetTotalAllocatedBytes(false) - startAllocatedBytes);
                gcPauseMs = Math.Max(0, (GC.GetTotalPauseDuration() - startGcPause).TotalMilliseconds);
                gen0 = Math.Max(0, GC.CollectionCount(0) - startGen0);
                gen1 = Math.Max(0, GC.CollectionCount(1) - startGen1);
                gen2 = Math.Max(0, GC.CollectionCount(2) - startGen2);

                snapshotCount = count;
                sorted = new double[snapshotCount];
                if (snapshotCount > 0)
                    Array.Copy(frameTimesMs, sorted, snapshotCount);

                avgDrawHz = hzSamples > 0 ? Math.Round(drawHzSum / hzSamples, 1) : 0;
                avgUpdateHz = hzSamples > 0 ? Math.Round(updateHzSum / hzSamples, 1) : 0;
                avgInputHz = hzSamples > 0 ? Math.Round(inputHzSum / hzSamples, 1) : 0;
                avgAudioHz = hzSamples > 0 ? Math.Round(audioHzSum / hzSamples, 1) : 0;
            }

            var memInfo = GC.GetGCMemoryInfo();
            double heapMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
            double lohMb = memInfo.GenerationInfo.Length > 3
                ? memInfo.GenerationInfo[3].SizeAfterBytes / (1024.0 * 1024.0)
                : 0;

            var result = new SomtumBenchmarkStageResult
            {
                Name = name,
                Frames = snapshotCount,
                DurationMs = Math.Round(wallMs, 2),
                Gen0Collections = gen0,
                Gen1Collections = gen1,
                Gen2Collections = gen2,
                GcPauseMs = Math.Round(gcPauseMs, 3),
                AllocatedMb = Math.Round(allocDelta / (1024.0 * 1024.0), 3),
                AllocKbPerSec = wallMs > 0 ? Math.Round((allocDelta / 1024.0) / (wallMs / 1000.0), 1) : 0,
                AllocBytesPerFrame = snapshotCount > 0 ? Math.Round((double)allocDelta / snapshotCount, 1) : 0,
                HeapMb = Math.Round(heapMb, 2),
                LohMb = Math.Round(lohMb, 2),
                DrawHz = avgDrawHz,
                UpdateHz = avgUpdateHz,
                InputHz = avgInputHz,
                AudioHz = avgAudioHz,
            };

            if (snapshotCount > 0)
            {
                Array.Sort(sorted);

                double sumMs = 0;
                int over16 = 0;
                int over33 = 0;

                for (int i = 0; i < snapshotCount; i++)
                {
                    double ms = sorted[i];
                    sumMs += ms;
                    if (ms > 16.67) over16++;
                    if (ms > 33.34) over33++;
                }

                double effectiveDurationMs = wallMs > 1 ? wallMs : sumMs;
                result.AvgFps = effectiveDurationMs > 0 ? Math.Round(snapshotCount * 1000.0 / effectiveDurationMs, 1) : 0;
                result.P50Ms = Math.Round(percentileSorted(sorted, 0.50), 3);
                result.P95Ms = Math.Round(percentileSorted(sorted, 0.95), 3);
                result.P99Ms = Math.Round(percentileSorted(sorted, 0.99), 3);
                result.P999Ms = Math.Round(percentileSorted(sorted, 0.999), 3);
                result.MaxMs = Math.Round(sorted[^1], 3);
                result.Low1PctFps = Math.Round(tailLowFps(sorted, 0.01), 1);
                result.Low01PctFps = Math.Round(tailLowFps(sorted, 0.001), 1);
                result.StutterFramesOver167Ms = over16;
                result.StutterFramesOver333Ms = over33;
            }

            if (captureGlobalStatistics)
            {
                foreach (var stat in GlobalStatistics.GetStatistics())
                {
                    if (stat.Group is "Draw" or "Veldrid" or "GL" or "Renderer" or "Audio" or "Input")
                        result.GlobalCounters[$"{stat.Group}.{stat.Name}"] = stat.DisplayValue;
                }
            }

            return result;
        }

        private static double percentileSorted(double[] sorted, double p)
        {
            if (sorted.Length == 0)
                return 0;

            double idx = (sorted.Length - 1) * Math.Clamp(p, 0, 1);
            int lo = (int)Math.Floor(idx);
            int hi = (int)Math.Ceiling(idx);
            if (lo == hi)
                return sorted[lo];

            double frac = idx - lo;
            return sorted[lo] * (1 - frac) + sorted[hi] * frac;
        }

        private static double tailLowFps(double[] sorted, double worstFraction)
        {
            if (sorted.Length == 0)
                return 0;

            int tailCount = Math.Max(1, (int)Math.Ceiling(sorted.Length * worstFraction));
            double sum = 0;

            for (int i = sorted.Length - tailCount; i < sorted.Length; i++)
                sum += sorted[i];

            double meanWorstMs = sum / tailCount;
            return meanWorstMs > 0 ? 1000.0 / meanWorstMs : 0;
        }
    }

    public static class SomtumBenchmarkAnalyzer
    {
        public static (PerformancePreset Preset, string Reason) RecommendPreset(IReadOnlyList<SomtumBenchmarkStageResult> stages)
        {
            var gameplay = stages.FirstOrDefault(s => s.Name == "gameplay_dense") ?? stages.FirstOrDefault();
            var fbo = stages.FirstOrDefault(s => s.Name == "fbo_overdraw_blur");

            if (gameplay == null || gameplay.Frames == 0)
                return PerformancePresetHelper.RecommendForCurrentDevice();

            double gameplayLow = gameplay.Low1PctFps;
            double gameplayAvg = gameplay.AvgFps;
            double fboAvg = fbo?.AvgFps ?? gameplayAvg;

            if (gameplayAvg < 60 || gameplayLow < 40)
                return (PerformancePreset.ExtremePotato, $"dense gameplay avg {gameplayAvg:0.#} fps / 1% low {gameplayLow:0.#} fps");

            if (gameplayAvg < 110 || gameplayLow < 65 || fboAvg < 55)
                return (PerformancePreset.Potato, $"dense gameplay avg {gameplayAvg:0.#} fps (1% low {gameplayLow:0.#} fps), FBO blur {fboAvg:0.#} fps");

            if (fboAvg < 100 || gameplayLow < 95)
                return (PerformancePreset.Battery, $"FBO blur {fboAvg:0.#} fps / 1% low {gameplayLow:0.#} fps (lower render scale helps fill-rate)");

            if (RuntimeInfo.IsMobile || gameplayAvg < 220)
                return (PerformancePreset.Balanced, $"dense gameplay avg {gameplayAvg:0.#} fps / 1% low {gameplayLow:0.#} fps (60 Hz menus save heat)");

            return (PerformancePreset.High, $"dense gameplay avg {gameplayAvg:0.#} fps / 1% low {gameplayLow:0.#} fps, FBO blur {fboAvg:0.#} fps");
        }

        public static SomtumCpuMicroBenchmarkResult RunCpuMicroBenchmarks(RulesetInfo? rulesetInfo)
        {
            var result = new SomtumCpuMicroBenchmarkResult();
            var ruleset = rulesetInfo ?? new RulesetInfo("osu", "osu!", string.Empty, 0);

            // 1. Plara CalculateTimed deterministic 2,500-object burst map
            const int plara_count = 2500;
            var beatmap = new Beatmap();

            for (int i = 0; i < plara_count; i++)
            {
                beatmap.HitObjects.Add(new SyntheticPositionedHitObject
                {
                    StartTime = (i / 15) * 90 + (i % 3) * 4,
                    Position = new Vector2((i * 19) % 512, (i * 13) % 384),
                });
            }

            beatmap.BeatmapInfo.Ruleset = ruleset;
            var working = new SyntheticBenchmarkWorkingBeatmap(beatmap);

            long allocBeforePlara = GC.GetTotalAllocatedBytes(true);
            long swPlara = Stopwatch.GetTimestamp();
            var timed = new PlaraDifficultyCalculator(ruleset, working, 0.25, dodging: true).CalculateTimed(Array.Empty<Mod>());
            double plaraMs = Stopwatch.GetElapsedTime(swPlara).TotalMilliseconds;
            long plaraAlloc = Math.Max(0, GC.GetTotalAllocatedBytes(true) - allocBeforePlara);

            result.PlaraObjects = timed.Count;
            result.PlaraTimedMs = Math.Round(plaraMs, 2);
            result.PlaraAllocKb = Math.Round(plaraAlloc / 1024.0, 1);

            // 2. LegacyScoreEncoder LZMA replay encode microbench (3,000 frames)
            const int frame_count = 3000;
            if (!string.IsNullOrEmpty(ruleset.InstantiationInfo))
            {
                var replay = new Replay();

                for (int i = 0; i < frame_count; i++)
                {
                    replay.Frames.Add(new LegacyReplayFrame(
                        i * 16,
                        (i * 7) % 512,
                        (i * 13) % 384,
                        i % 2 == 0 ? ReplayButtonState.Left1 : ReplayButtonState.None));
                }

                var scoreInfo = new ScoreInfo(beatmap.BeatmapInfo, ruleset)
                {
                    TotalScore = 987654,
                    MaxCombo = 1234,
                    Accuracy = 0.9912,
                    Date = DateTimeOffset.UnixEpoch,
                    User = new APIUser { Id = 2, Username = "SomtumBench" },
                    Statistics = new Dictionary<HitResult, int>
                    {
                        [HitResult.Great] = 1200,
                        [HitResult.Ok] = 12,
                        [HitResult.Miss] = 1,
                    },
                };
                scoreInfo.BeatmapInfo!.MD5Hash = "0123456789abcdef0123456789abcdef";

                var score = new Score
                {
                    ScoreInfo = scoreInfo,
                    Replay = replay,
                };

                using var ms = new MemoryStream(65536);
                long allocBeforeReplay = GC.GetTotalAllocatedBytes(true);
                long swReplay = Stopwatch.GetTimestamp();
                new LegacyScoreEncoder(score, beatmap).Encode(ms, leaveOpen: true);
                double replayMs = Stopwatch.GetElapsedTime(swReplay).TotalMilliseconds;
                long replayAlloc = Math.Max(0, GC.GetTotalAllocatedBytes(true) - allocBeforeReplay);

                result.ReplayFrames = frame_count;
                result.ReplayEncodeMs = Math.Round(replayMs, 2);
                result.ReplayEncodedBytes = (int)ms.Length;
                result.ReplayAllocKb = Math.Round(replayAlloc / 1024.0, 1);
            }

            return result;
        }

        private sealed class SyntheticBenchmarkWorkingBeatmap : WorkingBeatmap
        {
            private readonly IBeatmap syntheticBeatmap;

            public SyntheticBenchmarkWorkingBeatmap(IBeatmap beatmap)
                : base(beatmap.BeatmapInfo, null)
            {
                syntheticBeatmap = beatmap;
            }

            protected override IBeatmap GetBeatmap() => syntheticBeatmap;
            public override Texture? GetBackground() => null;
            protected override Track? GetBeatmapTrack() => null;
            protected internal override ISkin? GetSkin() => null;
            public override Stream? GetStream(string storagePath) => null;
        }

        private sealed class SyntheticPositionedHitObject : HitObject, IHasPosition
        {
            public float X { get; set; }
            public float Y { get; set; }

            public Vector2 Position
            {
                get => new Vector2(X, Y);
                set
                {
                    X = value.X;
                    Y = value.Y;
                }
            }
        }
    }
}
