// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Configuration;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Utility
{
    public partial class SomtumBenchmarkScreen : OsuScreen
    {
        public override bool HideOverlaysOnEnter => true;

        public override float BackgroundParallaxAmount => 0;

        private readonly SomtumBenchmarkOptions options;
        private readonly SomtumStageSampleCollector collector = new SomtumStageSampleCollector();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private FrameworkConfigManager frameworkConfig { get; set; } = null!;

        [Resolved]
        private OsuConfigManager osuConfig { get; set; } = null!;

        [Resolved]
        private AudioManager audioManager { get; set; } = null!;

        [Resolved]
        private MusicController musicController { get; set; } = null!;

        [Resolved]
        private RulesetStore rulesetStore { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private OsuGame? game { get; set; }

        private SomtumBenchmarkMode selectedMode;
        private FrameSync savedFrameSync;
        private double savedInactiveHz;
        private bool uncappedApplied;
        private volatile bool recordingDrawFrames;
        private volatile int stageSettleFramesRemaining;
        private double lastHudUpdateTimeMs;

        private Container stageViewport = null!;
        private OsuSpriteText statusHeadline = null!;
        private OsuSpriteText liveMetricsText = null!;
        private Box progressFill = null!;
        private OsuTextFlowContainer summaryFlow = null!;
        private RoundedButton runButton = null!;
        private RoundedButton modeButton = null!;
        private RoundedButton copyJsonButton = null!;
        private RoundedButton openFolderButton = null!;

        private enum RunPhase
        {
            Idle,
            Warmup,
            UiScrollLayout,
            GameplayDense,
            FboOverdrawBlur,
            CpuMicrobench,
            Completed,
        }

        private RunPhase phase = RunPhase.Idle;
        private double phaseElapsedMs;
        private double phaseTargetMs;
        private long warmupStartTs;
        private double recordedWarmupMs;

        private SomtumBenchmarkReport? latestReport;
        private string? latestReportJson;
        private string? latestReportPath;

        // Animated scene nodes
        private Container? uiCardsContainer;
        private readonly List<Drawable> denseObjects = new List<Drawable>(420);
        private readonly List<BufferedContainer> blurBuffers = new List<BufferedContainer>(6);

        public SomtumBenchmarkScreen(SomtumBenchmarkOptions? options = null)
        {
            this.options = options ?? new SomtumBenchmarkOptions();
            selectedMode = this.options.Mode;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(15, 18, 24, 255),
                },
                stageViewport = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                },
                new BenchmarkFrameProbe(onDrawFrameRendered),
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = 16, Bottom = 56, Horizontal = 20 },
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Masking = true,
                            CornerRadius = 10,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = new Color4(18, 22, 30, 232),
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Padding = new MarginPadding(14),
                                    Spacing = new Vector2(0, 8),
                                    Children = new Drawable[]
                                    {
                                        new FillFlowContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Full,
                                            Spacing = new Vector2(8, 8),
                                            Children = new Drawable[]
                                            {
                                                new OsuSpriteText
                                                {
                                                    Text = "Somtum Performance Benchmark",
                                                    Font = OsuFont.GetFont(size: 20, weight: FontWeight.Bold),
                                                    Margin = new MarginPadding { Top = 8, Right = 12 },
                                                },
                                                runButton = new RoundedButton
                                                {
                                                    Width = 145,
                                                    Text = "Run benchmark",
                                                    Action = startBenchmark,
                                                },
                                                modeButton = new RoundedButton
                                                {
                                                    Width = 185,
                                                    Action = toggleMode,
                                                },
                                                copyJsonButton = new RoundedButton
                                                {
                                                    Width = 130,
                                                    Text = "Copy JSON",
                                                    Action = copyReportToClipboard,
                                                },
                                                openFolderButton = new RoundedButton
                                                {
                                                    Width = 140,
                                                    Text = "Open folder",
                                                    Action = openBenchmarksFolder,
                                                },
                                                new RoundedButton
                                                {
                                                    Width = 90,
                                                    Text = "Back",
                                                    Action = this.Exit,
                                                },
                                            },
                                        },
                                        statusHeadline = new OsuSpriteText
                                        {
                                            Text = "Ready — runs 4 deterministic GPU/UI/FBO/CPU stages (~10s) and saves a JSON report.",
                                            Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                                            Colour = new Color4(195, 210, 230, 255),
                                        },
                                        liveMetricsText = new OsuSpriteText
                                        {
                                            Text = string.Empty,
                                            Font = OsuFont.GetFont(size: 13),
                                            Colour = new Color4(145, 220, 175, 255),
                                        },
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 5,
                                            Masking = true,
                                            CornerRadius = 2.5f,
                                            Children = new Drawable[]
                                            {
                                                new Box
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Colour = new Color4(38, 45, 58, 255),
                                                },
                                                progressFill = new Box
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Width = 0,
                                                    Colour = new Color4(88, 178, 255, 255),
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Top = 145 },
                            Children = new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Masking = true,
                                    CornerRadius = 10,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = new Color4(14, 17, 23, 210),
                                        },
                                        new OsuScrollContainer
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Padding = new MarginPadding(14),
                                            Child = summaryFlow = new OsuTextFlowContainer(t => t.Font = OsuFont.GetFont(size: 13.5f))
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };

            updateModeButtonLabel();
            copyJsonButton.Enabled.Value = false;
            openFolderButton.Enabled.Value = !RuntimeInfo.IsMobile;
            renderIdleIntro();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (options.AutoStart)
                Schedule(startBenchmark);
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            musicController.Stop();
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            restoreHostCaps();
            clearStageScene();
            return base.OnExiting(e);
        }

        private void toggleMode()
        {
            if (phase != RunPhase.Idle && phase != RunPhase.Completed)
                return;

            selectedMode = selectedMode == SomtumBenchmarkMode.Uncapped
                ? SomtumBenchmarkMode.CurrentSettings
                : SomtumBenchmarkMode.Uncapped;

            updateModeButtonLabel();
        }

        private void updateModeButtonLabel()
        {
            modeButton.Text = selectedMode == SomtumBenchmarkMode.Uncapped
                ? "Mode: Uncapped"
                : "Mode: Current preset";
        }

        private void applyHostCapsForRun()
        {
            restoreHostCaps();

            savedInactiveHz = host.MaximumInactiveHz;

            if (selectedMode == SomtumBenchmarkMode.Uncapped)
            {
                savedFrameSync = frameworkConfig.Get<FrameSync>(FrameworkSetting.FrameSync);
                host.AllowBenchmarkUnlimitedFrames = true;
                host.DrawFrameRateCap.Value = 0;
                frameworkConfig.SetValue(FrameworkSetting.FrameSync, FrameSync.UnlimitedNoCap);
                host.MaximumInactiveHz = double.MaxValue;
                uncappedApplied = true;
            }
            else
            {
                host.MaximumInactiveHz = Math.Max(host.MaximumDrawHz, 1000);
                uncappedApplied = true;
                savedFrameSync = frameworkConfig.Get<FrameSync>(FrameworkSetting.FrameSync);
            }

            if (host.AudioThread != null)
                host.AudioThread.InactiveHz = host.AudioThread.ActiveHz;
            if (host.InputThread != null)
                host.InputThread.InactiveHz = host.InputThread.ActiveHz;
        }

        private void restoreHostCaps()
        {
            recordingDrawFrames = false;

            if (!uncappedApplied)
                return;

            host.AllowBenchmarkUnlimitedFrames = false;
            frameworkConfig.SetValue(FrameworkSetting.FrameSync, savedFrameSync);
            host.MaximumInactiveHz = savedInactiveHz;
            uncappedApplied = false;
        }

        private void startBenchmark()
        {
            if (phase != RunPhase.Idle && phase != RunPhase.Completed)
                return;

            runButton.Enabled.Value = false;
            modeButton.Enabled.Value = false;
            copyJsonButton.Enabled.Value = false;
            summaryFlow.Clear();

            latestReport = new SomtumBenchmarkReport
            {
                TimestampUtc = DateTimeOffset.UtcNow,
                Mode = selectedMode == SomtumBenchmarkMode.Uncapped ? "uncapped" : "current_settings",
                Device = captureDeviceInfo(),
                Settings = captureSettingsInfo(),
            };

            applyHostCapsForRun();
            enterPhase(RunPhase.Warmup);
        }

        private void enterPhase(RunPhase next)
        {
            phase = next;
            phaseElapsedMs = 0;
            double stageMs = options.StageDurationSeconds * 1000.0;

            switch (next)
            {
                case RunPhase.Warmup:
                    recordingDrawFrames = false;
                    phaseTargetMs = 1000.0;
                    warmupStartTs = Stopwatch.GetTimestamp();
                    statusHeadline.Text = "Warming up GPU pipelines & JIT (1.0s)...";
                    buildGameplayDenseScene(160);
                    break;

                case RunPhase.UiScrollLayout:
                    recordingDrawFrames = false;
                    recordedWarmupMs = Math.Round(Stopwatch.GetElapsedTime(warmupStartTs).TotalMilliseconds, 1);
                    if (latestReport != null)
                        latestReport.WarmupMs = recordedWarmupMs;

                    phaseTargetMs = stageMs;
                    statusHeadline.Text = $"Stage 1/4: UI Scroll, Masking & Text Layout ({options.StageDurationSeconds:F1}s)...";
                    buildUiScrollScene();
                    stageSettleFramesRemaining = 3;
                    recordingDrawFrames = true;
                    break;

                case RunPhase.GameplayDense:
                    recordingDrawFrames = false;
                    phaseTargetMs = stageMs;
                    statusHeadline.Text = $"Stage 2/4: Dense Gameplay Playfield & Trails (400 active drawables, {options.StageDurationSeconds:F1}s)...";
                    buildGameplayDenseScene(400);
                    stageSettleFramesRemaining = 3;
                    recordingDrawFrames = true;
                    break;

                case RunPhase.FboOverdrawBlur:
                    recordingDrawFrames = false;
                    phaseTargetMs = stageMs;
                    statusHeadline.Text = $"Stage 3/4: FBO Blur & Fill-Rate Overdraw ({options.StageDurationSeconds:F1}s)...";
                    buildFboBlurScene();
                    stageSettleFramesRemaining = 3;
                    recordingDrawFrames = true;
                    break;

                case RunPhase.CpuMicrobench:
                    recordingDrawFrames = false;
                    clearStageScene();
                    statusHeadline.Text = "Stage 4/4: Deterministic CPU & GC Micro-Benchmark (Plara CalculateTimed + Replay LZMA)...";
                    progressFill.Width = 0.92f;
                    Schedule(runCpuStageAndComplete);
                    break;
            }
        }

        private void onDrawFrameRendered(double drawDeltaMs)
        {
            if (!recordingDrawFrames)
                return;

            int settle = System.Threading.Interlocked.Decrement(ref stageSettleFramesRemaining);
            if (settle >= 0)
            {
                if (settle == 0)
                    collector.Begin();
                return;
            }

            double drawHz = host.DrawThread?.Clock.FramesPerSecond ?? 0;
            double updateHz = host.UpdateThread?.Clock.FramesPerSecond ?? 0;
            double inputHz = host.InputThread?.Clock.FramesPerSecond ?? updateHz;
            double audioHz = host.AudioThread?.Clock.FramesPerSecond ?? 0;

            collector.RecordFrame(drawDeltaMs, drawHz, updateHz, inputHz, audioHz);
        }

        protected override void Update()
        {
            base.Update();

            if (phase == RunPhase.Idle || phase == RunPhase.CpuMicrobench || phase == RunPhase.Completed)
                return;

            double dt = Clock.ElapsedFrameTime;
            if (stageSettleFramesRemaining <= 0)
                phaseElapsedMs += dt;

            animateActiveStage(Time.Current);

            double stageProgress = phaseTargetMs > 0 ? Math.Clamp(phaseElapsedMs / phaseTargetMs, 0, 1) : 1;
            float baseProgress = phase switch
            {
                RunPhase.Warmup => 0.0f,
                RunPhase.UiScrollLayout => 0.10f,
                RunPhase.GameplayDense => 0.37f,
                RunPhase.FboOverdrawBlur => 0.64f,
                _ => 0.90f,
            };
            float weight = phase == RunPhase.Warmup ? 0.10f : 0.27f;
            progressFill.Width = Math.Clamp(baseProgress + (float)stageProgress * weight, 0f, 1f);

            if (Time.Current - lastHudUpdateTimeMs >= 250)
            {
                lastHudUpdateTimeMs = Time.Current;
                double drawHz = host.DrawThread?.Clock.FramesPerSecond ?? 0;
                double updateHz = host.UpdateThread?.Clock.FramesPerSecond ?? 0;
                double inputHz = host.InputThread?.Clock.FramesPerSecond ?? updateHz;
                liveMetricsText.Text = $"Draw {drawHz:F0} fps  ·  Update {updateHz:F0} Hz  ·  Input {inputHz:F0} Hz  ·  Heap {GC.GetTotalMemory(false) / (1024.0 * 1024.0):F1} MB";
            }

            if (phaseElapsedMs >= phaseTargetMs)
            {
                recordingDrawFrames = false;

                switch (phase)
                {
                    case RunPhase.Warmup:
                        enterPhase(RunPhase.UiScrollLayout);
                        break;

                    case RunPhase.UiScrollLayout:
                        latestReport?.Stages.Add(collector.Finish("ui_scroll_layout"));
                        enterPhase(RunPhase.GameplayDense);
                        break;

                    case RunPhase.GameplayDense:
                        latestReport?.Stages.Add(collector.Finish("gameplay_dense"));
                        enterPhase(RunPhase.FboOverdrawBlur);
                        break;

                    case RunPhase.FboOverdrawBlur:
                        latestReport?.Stages.Add(collector.Finish("fbo_overdraw_blur"));
                        enterPhase(RunPhase.CpuMicrobench);
                        break;
                }
            }
        }

        private void runCpuStageAndComplete()
        {
            if (latestReport == null)
                return;

            latestReport.CpuMicrobench = SomtumBenchmarkAnalyzer.RunCpuMicroBenchmarks(rulesetStore.GetRuleset(0));

            var (preset, reason) = SomtumBenchmarkAnalyzer.RecommendPreset(latestReport.Stages);
            latestReport.RecommendedPreset = preset.GetDescription();
            latestReport.RecommendedReason = reason;

            restoreHostCaps();
            progressFill.Width = 1f;
            phase = RunPhase.Completed;

            saveAndRenderReport(latestReport);

            runButton.Enabled.Value = true;
            runButton.Text = "Re-run benchmark";
            modeButton.Enabled.Value = true;
            copyJsonButton.Enabled.Value = true;

            if (options.AutoExit)
                Scheduler.AddDelayed(() => host.Exit(), 150);
        }

        private void saveAndRenderReport(SomtumBenchmarkReport report)
        {
            latestReportJson = JsonConvert.SerializeObject(report, Formatting.Indented);

            try
            {
                var benchStorage = storage.GetStorageForDirectory("benchmarks");
                string fileName = $"bench-{report.TimestampUtc:yyyyMMdd-HHmmss}-{RuntimeInfo.OS.ToString().ToLowerInvariant()}.json";
                string fullPath = benchStorage.GetFullPath(fileName, true);
                File.WriteAllText(fullPath, latestReportJson);
                latestReportPath = fullPath;

                if (!string.IsNullOrWhiteSpace(options.OutputPath))
                {
                    string outFull = Path.GetFullPath(options.OutputPath);
                    string? parent = Path.GetDirectoryName(outFull);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);

                    File.WriteAllText(outFull, latestReportJson);
                    latestReportPath = outFull;
                }
            }
            catch (Exception ex)
            {
                Framework.Logging.Logger.Log($"[SOMTUM-BENCH] Failed to write benchmark file: {ex.Message}", Framework.Logging.LoggingTarget.Runtime, Framework.Logging.LogLevel.Important);
            }

            statusHeadline.Text = $"Completed — Suggested preset: {report.RecommendedPreset} ({report.RecommendedReason})";
            liveMetricsText.Text = latestReportPath != null ? $"Saved JSON: {latestReportPath}" : "Report ready (tap Copy JSON)";

            summaryFlow.Clear();
            string gpuLabel = string.IsNullOrWhiteSpace(report.Device.GpuAdapter)
                ? report.Device.Renderer
                : $"{report.Device.Renderer} ({report.Device.GpuAdapter})";
            summaryFlow.AddParagraph($"Device: {report.Device.OsPlatform} ({report.Device.Architecture}) · {report.Device.ProcessorCount} cores · {report.Device.TotalRamMb} MB RAM · Renderer: {gpuLabel} · Window: {report.Device.WindowWidth}x{report.Device.WindowHeight}");
            summaryFlow.AddParagraph($"Runtime: {report.Device.DotnetVersion} · Mode: {report.Mode} · Active preset: {report.Settings.PerformancePreset} (Potato={report.Settings.PotatoMode}, Ultra={report.Settings.UltraPotatoMode}) · Audio latency: {report.Device.AudioOutputLatencyMs:F1} ms");
            summaryFlow.AddParagraph(string.Empty);

            foreach (var stage in report.Stages)
            {
                string line = $"[{stage.Name}]  Avg {stage.AvgFps:F1} fps  |  1% low {stage.Low1PctFps:F1} fps  |  0.1% low {stage.Low01PctFps:F1} fps  |  p50 {stage.P50Ms:F2} ms · p95 {stage.P95Ms:F2} ms · p99 {stage.P99Ms:F2} ms · max {stage.MaxMs:F2} ms  |  Alloc {stage.AllocKbPerSec:F1} KB/s ({stage.AllocBytesPerFrame:F0} B/frame)  |  GC {stage.Gen0Collections}/{stage.Gen1Collections}/{stage.Gen2Collections} (pause {stage.GcPauseMs:F2} ms)  |  Heap {stage.HeapMb:F1} MB (LOH {stage.LohMb:F1} MB)";
                summaryFlow.AddParagraph(line);
                Console.WriteLine($"[SOMTUM-BENCH] {line}");
                Framework.Logging.Logger.Log($"[SOMTUM-BENCH] {line}", Framework.Logging.LoggingTarget.Runtime, Framework.Logging.LogLevel.Important);
            }

            string cpuLine = $"[cpu_microbench]  Plara CalculateTimed ({report.CpuMicrobench.PlaraObjects} objs): {report.CpuMicrobench.PlaraTimedMs:F2} ms ({report.CpuMicrobench.PlaraAllocKb:F1} KB)  |  Replay LZMA Encode ({report.CpuMicrobench.ReplayFrames} frames -> {report.CpuMicrobench.ReplayEncodedBytes} B): {report.CpuMicrobench.ReplayEncodeMs:F2} ms ({report.CpuMicrobench.ReplayAllocKb:F1} KB)";
            summaryFlow.AddParagraph(cpuLine);
            summaryFlow.AddParagraph(string.Empty);
            summaryFlow.AddParagraph($"Recommended preset: {report.RecommendedPreset} — {report.RecommendedReason}");

            if (latestReportPath != null)
            {
                summaryFlow.AddParagraph($"JSON report saved to: {latestReportPath}");
                Console.WriteLine($"[SOMTUM-BENCH] JSON={latestReportPath}");
                Framework.Logging.Logger.Log($"[SOMTUM-BENCH] JSON={latestReportPath}", Framework.Logging.LoggingTarget.Runtime, Framework.Logging.LogLevel.Important);
            }
        }

        private void renderIdleIntro()
        {
            summaryFlow.Clear();
            summaryFlow.AddParagraph("Tap \"Run benchmark\" above (or launch desktop with --bench --bench-out=report.json) to measure:");
            summaryFlow.AddParagraph("  1. ui_scroll_layout — 120 sheared, masked, text+gradient song-select panels scrolling & damping continuously.");
            summaryFlow.AddParagraph("  2. gameplay_dense — 400 simultaneous animated hit circles, approach rings, and additive trail particles.");
            summaryFlow.AddParagraph("  3. fbo_overdraw_blur — layered BufferedContainer Gaussian blur FBOs testing GPU fill-rate & bandwidth.");
            summaryFlow.AddParagraph("  4. cpu_microbench — deterministic Plara CalculateTimed (2,500 burst objects) + LegacyScoreEncoder LZMA (3,000 frames).");
            summaryFlow.AddParagraph("Every run records Avg FPS, 1% / 0.1% lows, p50/p95/p99/max frame times, thread Hz, GC Gen0/1/2 + pause duration, LOH size, and saves a full JSON file in benchmarks/.");
        }

        private void copyReportToClipboard()
        {
            if (string.IsNullOrEmpty(latestReportJson))
                return;

            game?.CopyToClipboard(latestReportJson);
            liveMetricsText.Text = "Copied full JSON benchmark report to clipboard!";
        }

        private void openBenchmarksFolder()
        {
            try
            {
                storage.GetStorageForDirectory("benchmarks").PresentExternally();
            }
            catch
            {
            }
        }

        private SomtumBenchmarkDeviceInfo captureDeviceInfo()
        {
            long ramBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

            return new SomtumBenchmarkDeviceInfo
            {
                GameVersion = game?.Version ?? "dev",
                TotalRamMb = ramBytes > 0 ? ramBytes / (1024 * 1024) : 0,
                Renderer = host.Renderer.GetType().Name,
                GpuAdapter = host.Renderer.GpuAdapterDescription,
                WindowWidth = host.Window?.ClientSize.Width ?? (int)DrawWidth,
                WindowHeight = host.Window?.ClientSize.Height ?? (int)DrawHeight,
                AudioOutputLatencyMs = Math.Round(Math.Max(0, audioManager.OutputLatency.Value), 2),
                ThermalStatus = host.ThermalStatus.Value.ToString(),
                LowPowerMode = host.IsLowPowerMode.Value,
            };
        }

        private SomtumBenchmarkSettingsInfo captureSettingsInfo()
        {
            return new SomtumBenchmarkSettingsInfo
            {
                ExecutionMode = frameworkConfig.Get<ExecutionMode>(FrameworkSetting.ExecutionMode).ToString(),
                FrameSync = frameworkConfig.Get<FrameSync>(FrameworkSetting.FrameSync).ToString(),
                PerformancePreset = osuConfig.Get<PerformancePreset>(OsuSetting.PerformancePreset).GetDescription(),
                MenuFrameRate = osuConfig.Get<MenuFrameRateMode>(OsuSetting.MenuFrameRate).ToString(),
                MenuRenderScale = osuConfig.Get<float>(OsuSetting.MenuRenderScale),
                GameplayRenderScale = osuConfig.Get<float>(OsuSetting.GameplayRenderScale),
                PotatoMode = PotatoMode.Active,
                UltraPotatoMode = PotatoMode.UltraActive,
            };
        }

        private void clearStageScene()
        {
            uiCardsContainer = null;
            denseObjects.Clear();
            blurBuffers.Clear();
            stageViewport.Clear(disposeChildren: true);
        }

        private void buildUiScrollScene()
        {
            clearStageScene();

            uiCardsContainer = new Container
            {
                RelativeSizeAxes = Axes.Both,
            };

            for (int i = 0; i < 120; i++)
            {
                int col = i % 2;
                int row = i / 2;
                byte hueByte = (byte)(60 + (i * 11) % 140);

                uiCardsContainer.Add(new Container
                {
                    Width = 420,
                    Height = 64,
                    X = col == 0 ? 40 : 500,
                    Y = row * 72,
                    Shear = new Vector2(0.15f, 0),
                    Masking = true,
                    CornerRadius = 10,
                    BorderThickness = 1.5f,
                    BorderColour = new Color4(hueByte, (byte)170, (byte)245, (byte)190),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = ColourInfo.GradientHorizontal(
                                new Color4((byte)24, (byte)32, (byte)46, (byte)235),
                                new Color4(hueByte, (byte)70, (byte)120, (byte)210)),
                        },
                        new OsuSpriteText
                        {
                            X = 16,
                            Y = 10,
                            Shear = new Vector2(-0.15f, 0),
                            Text = $"Somtum Benchmark Beatmap #{i + 1:000} [Insane ★{(3.2 + (i % 19) * 0.37):0.00}]",
                            Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
                        },
                        new OsuSpriteText
                        {
                            X = 16,
                            Y = 34,
                            Shear = new Vector2(-0.15f, 0),
                            Text = $"mapped by SomtumPerf · {170 + (i % 9) * 15} BPM · AR9.{(i % 8)} · OD9.{(i % 6)}",
                            Font = OsuFont.GetFont(size: 12),
                            Colour = new Color4(195, 210, 225, 255),
                        },
                    },
                });
            }

            stageViewport.Add(uiCardsContainer);
        }

        private void buildGameplayDenseScene(int objectCount)
        {
            clearStageScene();

            for (int i = 0; i < objectCount; i++)
            {
                byte r = (byte)(90 + (i * 23) % 160);
                byte g = (byte)(110 + (i * 41) % 140);
                byte b = (byte)(160 + (i * 17) % 95);
                bool additive = i % 3 == 0;

                var circle = new CircularContainer
                {
                    Size = new Vector2(44 + (i % 5) * 8),
                    Origin = Anchor.Centre,
                    Masking = true,
                    BorderThickness = 3f,
                    BorderColour = Color4.White,
                    Blending = additive ? BlendingParameters.Additive : BlendingParameters.Mixture,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(r, g, b, (byte)(additive ? 135 : 195)),
                    },
                };

                denseObjects.Add(circle);
                stageViewport.Add(circle);
            }
        }

        private void buildFboBlurScene()
        {
            clearStageScene();

            bool bypassBlurInCurrentPreset = selectedMode == SomtumBenchmarkMode.CurrentSettings && PotatoMode.Active;

            for (int layer = 0; layer < 5; layer++)
            {
                var buffer = new BufferedContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    BlurSigma = new Vector2(6 + layer * 4),
                    FrameBufferScale = new Vector2(0.75f),
                    Blending = BlendingParameters.Additive,
                    BypassBuffer = bypassBlurInCurrentPreset,
                };

                for (int j = 0; j < 24; j++)
                {
                    int idx = layer * 24 + j;
                    buffer.Add(new CircularContainer
                    {
                        Size = new Vector2(90 + (j % 4) * 35),
                        Origin = Anchor.Centre,
                        Masking = true,
                        X = 120 + (idx * 73) % 900,
                        Y = 90 + (idx * 59) % 520,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4((byte)(70 + (idx * 29) % 160), (byte)(95 + (idx * 19) % 140), (byte)235, (byte)95),
                        },
                    });
                }

                blurBuffers.Add(buffer);
                stageViewport.Add(buffer);
            }
        }

        private void animateActiveStage(double t)
        {
            float w = Math.Max(640f, DrawWidth);
            float h = Math.Max(480f, DrawHeight);

            if (phase == RunPhase.UiScrollLayout && uiCardsContainer != null)
            {
                float scrollRange = 60 * 72f;
                float yOffset = -((float)(t * 0.85) % scrollRange);
                uiCardsContainer.Y = yOffset;
                uiCardsContainer.X = (float)Math.Sin(t * 0.003) * 28f;
            }
            else if ((phase == RunPhase.Warmup || phase == RunPhase.GameplayDense) && denseObjects.Count > 0)
            {
                double sec = t * 0.001;

                for (int i = 0; i < denseObjects.Count; i++)
                {
                    var d = denseObjects[i];
                    double angle = sec * (1.4 + (i % 7) * 0.22) + i * 0.31;
                    double radiusX = (0.12 + (i % 13) * 0.028) * w;
                    double radiusY = (0.12 + (i % 11) * 0.028) * h;

                    d.X = w * 0.5f + (float)(Math.Cos(angle) * radiusX);
                    d.Y = h * 0.55f + (float)(Math.Sin(angle * 1.13) * radiusY);

                    float pulse = 0.72f + 0.35f * (float)(0.5 + 0.5 * Math.Sin(sec * 5.0 + i * 0.4));
                    d.Scale = new Vector2(pulse);
                    d.Alpha = 0.45f + 0.50f * pulse;
                }
            }
            else if (phase == RunPhase.FboOverdrawBlur && blurBuffers.Count > 0)
            {
                double sec = t * 0.001;

                for (int i = 0; i < blurBuffers.Count; i++)
                {
                    var buf = blurBuffers[i];
                    buf.X = (float)Math.Sin(sec * (1.2 + i * 0.35)) * 45f;
                    buf.Y = (float)Math.Cos(sec * (1.0 + i * 0.28)) * 30f;

                    if (!buf.BypassBuffer)
                    {
                        float sigma = 5f + i * 3.5f + (float)(2.0 * Math.Sin(sec * 2.5 + i));
                        buf.BlurSigma = new Vector2(Math.Max(1f, sigma));
                    }
                }
            }
        }

        private sealed partial class BenchmarkFrameProbe : Drawable
        {
            private readonly Action<double> onDrawFrame;

            public BenchmarkFrameProbe(Action<double> onDrawFrame)
            {
                this.onDrawFrame = onDrawFrame;
                RelativeSizeAxes = Axes.Both;
                AlwaysPresent = true;
            }

            protected override void Update()
            {
                base.Update();
                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new ProbeDrawNode(this, onDrawFrame);

            private sealed class ProbeDrawNode : DrawNode
            {
                private readonly Action<double> callback;
                private static long lastDrawTs;

                public ProbeDrawNode(BenchmarkFrameProbe source, Action<double> callback)
                    : base(source)
                {
                    this.callback = callback;
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    long now = Stopwatch.GetTimestamp();
                    long prev = lastDrawTs;
                    lastDrawTs = now;

                    if (prev > 0)
                    {
                        double deltaMs = Stopwatch.GetElapsedTime(prev, now).TotalMilliseconds;
                        if (deltaMs > 0 && deltaMs < 2000)
                            callback(deltaMs);
                    }
                }
            }
        }
    }
}
