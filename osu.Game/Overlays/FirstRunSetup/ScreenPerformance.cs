// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings;
using osu.Game.Performance;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai!Next: recommends a performance preset (High / Balanced / Battery / Potato / Extreme Potato)
    /// from device signals and an optional ~5-second uncapped, multi-threaded live GPU/CPU benchmark.
    /// Never forced; changeable anytime in Settings.
    /// </summary>
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.Performance))]
    public partial class ScreenPerformance : WizardScreen
    {
        private const double warmup_duration_ms = 500;
        private const double stage_duration_ms = 2500;
        private const int dense_object_count = 240;

        private enum BenchmarkPhase
        {
            Idle,
            Warmup,
            GameplayDense,
            FboOverdrawBlur,
        }

        private Bindable<PerformancePreset> presetBindable = null!;
        private Bindable<MenuFrameRateMode> menuFrameRate = null!;
        private Bindable<bool> idleFrameRateDrop = null!;
        private Bindable<float> menuRenderScale = null!;
        private Bindable<float> gameplayRenderScale = null!;
        private Bindable<bool> potatoMode = null!;
        private Bindable<bool> ultraPotatoMode = null!;

        private readonly Dictionary<PerformancePreset, PresetRow> presetRows = new Dictionary<PerformancePreset, PresetRow>();
        private readonly SomtumStageSampleCollector collector = new SomtumStageSampleCollector(16384);
        private readonly List<SomtumBenchmarkStageResult> benchmarkStages = new List<SomtumBenchmarkStageResult>(2);
        private readonly List<BufferedContainer> blurBuffers = new List<BufferedContainer>(2);

        private OsuSpriteText deviceInfoText = null!;
        private OsuSpriteText recommendationText = null!;
        private SettingsButton benchmarkButton = null!;
        private Container benchmarkStage = null!;
        private Container denseLayer = null!;
        private Container blurLayer = null!;
        private Drawable[] denseObjects = Array.Empty<Drawable>();
        private OsuSpriteText benchmarkStatusText = null!;

        private BenchmarkPhase phase = BenchmarkPhase.Idle;
        private double phaseStartTime;
        private double benchmarkStartTime;
        private double lastHudUpdateTime;
        private volatile bool recordingDrawFrames;
        private volatile int settleFramesRemaining;

        private bool uncappedApplied;
        private ExecutionMode savedExecutionMode;
        private FrameSync savedFrameSync;
        private double savedInactiveHz;
        private double? savedAudioInactiveHz;
        private double? savedInputInactiveHz;
        private int savedDrawCap;
        private bool savedUnlimitedFrames;
        private PerformancePreset savedPresetBeforeRun;
        private PerformancePresetProfile savedProfile;
        private readonly Bindable<Visibility> setupVisibility = new Bindable<Visibility>();

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Resolved]
        private FrameworkConfigManager frameworkConfig { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [BackgroundDependencyLoader(permitNulls: true)]
        private void load(OsuConfigManager config, FirstRunSetupOverlay? setup)
        {
            if (setup != null)
                setupVisibility.BindTo(setup.State);

            presetBindable = config.GetBindable<PerformancePreset>(OsuSetting.PerformancePreset);
            menuFrameRate = config.GetBindable<MenuFrameRateMode>(OsuSetting.MenuFrameRate);
            idleFrameRateDrop = config.GetBindable<bool>(OsuSetting.IdleFrameRateDrop);
            menuRenderScale = config.GetBindable<float>(OsuSetting.MenuRenderScale);
            gameplayRenderScale = config.GetBindable<float>(OsuSetting.GameplayRenderScale);
            potatoMode = config.GetBindable<bool>(OsuSetting.PotatoMode);
            ultraPotatoMode = config.GetBindable<bool>(OsuSetting.UltraUltimatePotatoMode);

            var (recommended, reason) = PerformancePresetHelper.RecommendForCurrentDevice(host.Renderer.GpuAdapterDescription);

            long totalRamBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            double ramGb = totalRamBytes > 0 ? totalRamBytes / (1024.0 * 1024 * 1024) : 0;
            string ramText = ramGb > 0 ? $"{ramGb:0.#} GB RAM" : "RAM unknown";
            string batteryText = host.IsLowPowerMode.Value ? " · Battery saver ON" : string.Empty;

            var presetFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6),
            };

            addPresetRow(presetFlow, PerformancePreset.High, "Full menu & gameplay rate, 100% scale, all effects on.");
            addPresetRow(presetFlow, PerformancePreset.Balanced, "60 Hz menus + idle drop, full-rate gameplay at 100% scale.");
            addPresetRow(presetFlow, PerformancePreset.Battery, "60 Hz menus + idle drop, 85% menu / 90% gameplay render scale.");
            addPresetRow(presetFlow, PerformancePreset.Potato, "Potato mode (lighter UI & effects), 60 Hz menus, 80% / 85% scale. Restart to fully apply.");
            addPresetRow(presetFlow, PerformancePreset.ExtremePotato, "Extreme Potato mode (minimum CPU/GPU), 30 Hz menus, 70% / 75% scale. Restart to fully apply.");

            benchmarkStage = new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 130,
                Masking = true,
                CornerRadius = 8,
                Alpha = 0,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background5,
                    },
                    denseLayer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    blurLayer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0,
                    },
                    new BenchmarkDrawProbe(onDrawFrameRendered),
                    new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 6,
                        Depth = -1,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = new Color4(12, 15, 22, 200),
                            },
                            benchmarkStatusText = new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Margin = new MarginPadding { Horizontal = 12, Vertical = 6 },
                                Font = OsuFont.Default.With(size: 15, weight: FontWeight.SemiBold),
                                Text = "Running uncapped multi-core performance check...",
                            },
                        },
                    },
                },
            };

            var objects = new Drawable[dense_object_count];
            for (int i = 0; i < objects.Length; i++)
            {
                byte r = (byte)(90 + (i * 23) % 160);
                byte g = (byte)(110 + (i * 41) % 140);
                byte b = (byte)(160 + (i * 17) % 95);
                bool additive = i % 3 == 0;

                objects[i] = new CircularContainer
                {
                    RelativePositionAxes = Axes.Both,
                    Origin = Anchor.Centre,
                    Size = new Vector2(18 + (i % 5) * 5),
                    Masking = true,
                    BorderThickness = 2.2f,
                    BorderColour = Color4.White,
                    Blending = additive ? BlendingParameters.Additive : BlendingParameters.Mixture,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(r, g, b, (byte)(additive ? 130 : 190)),
                    },
                };
                denseLayer.Add(objects[i]);
            }
            denseObjects = objects;

            for (int layer = 0; layer < 2; layer++)
            {
                var buffer = new BufferedContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    BlurSigma = new Vector2(6 + layer * 5),
                    FrameBufferScale = new Vector2(0.75f),
                    Blending = BlendingParameters.Additive,
                    BypassBuffer = false,
                };

                for (int j = 0; j < 18; j++)
                {
                    int idx = layer * 18 + j;
                    buffer.Add(new CircularContainer
                    {
                        RelativePositionAxes = Axes.Both,
                        Origin = Anchor.Centre,
                        Size = new Vector2(46 + (j % 4) * 18),
                        Position = new Vector2(0.08f + ((idx * 17) % 84) * 0.01f, 0.14f + ((idx * 29) % 72) * 0.01f),
                        Masking = true,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4((byte)(75 + (idx * 29) % 155), (byte)(100 + (idx * 19) % 135), (byte)235, (byte)100),
                        },
                    });
                }

                blurBuffers.Add(buffer);
                blurLayer.Add(buffer);
            }

            Content.Children = new Drawable[]
            {
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Text = "Pick how TumThai!Next balances smoothness, battery life, and heat. You can change this or tune individual sliders anytime in Settings → Graphics.",
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                deviceInfoText = new OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 14),
                    Colour = colourProvider.Content2,
                    Text = $"Detected: {RuntimeInfo.OS} · {host.ResolvedRenderer.GetDescription()} · {Environment.ProcessorCount} cores · {ramText}{batteryText}",
                },
                recommendationText = new OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 16, weight: FontWeight.SemiBold),
                    Colour = colourProvider.Light1,
                    Text = $"Suggested for this device: {recommended.GetDescription()} ({reason})",
                },
                benchmarkButton = new SettingsButton
                {
                    Text = "Run 5-second uncapped benchmark to refine suggestion",
                    Action = startBenchmark,
                },
                benchmarkStage,
                presetFlow,
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Browsing the recommendation should leave the player's current settings intact.
            updateSelection();

            // Closing setup to resume later hides its stack without exiting this screen.
            setupVisibility.BindValueChanged(v =>
            {
                if (v.NewValue == Visibility.Hidden)
                    cancelBenchmarkIfRunning();
            });
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            cancelBenchmarkIfRunning();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            cancelBenchmarkIfRunning();
            return base.OnExiting(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (uncappedApplied)
            {
                restoreProfile();
                restoreHostCaps();
            }

            base.Dispose(isDisposing);
        }

        private void addPresetRow(FillFlowContainer flow, PerformancePreset preset, string description)
        {
            var row = new PresetRow(preset.GetDescription(), description, () => applyPreset(preset));
            presetRows[preset] = row;
            flow.Add(row);
        }

        private void applyPreset(PerformancePreset preset)
        {
            presetBindable.Value = preset;
            setProfile(PerformancePresetHelper.GetProfile(preset));
            updateSelection();
        }

        private void setProfile(PerformancePresetProfile profile)
        {
            menuFrameRate.Value = profile.MenuFrameRate;
            idleFrameRateDrop.Value = profile.IdleFrameRateDrop;
            menuRenderScale.Value = profile.MenuRenderScale;
            gameplayRenderScale.Value = profile.GameplayRenderScale;
            potatoMode.Value = profile.PotatoMode;
            ultraPotatoMode.Value = profile.UltraPotatoMode;
        }

        private void restoreProfile()
        {
            // The individual options can mark the preset as Custom, so restore its name last.
            setProfile(savedProfile);
            presetBindable.Value = savedPresetBeforeRun;
        }

        private void updateSelection()
        {
            foreach (var (preset, row) in presetRows)
                row.Selected = presetBindable.Value == preset;
        }

        private void applyUncappedHostCaps()
        {
            restoreHostCaps();

            savedExecutionMode = frameworkConfig.Get<ExecutionMode>(FrameworkSetting.ExecutionMode);
            savedFrameSync = frameworkConfig.Get<FrameSync>(FrameworkSetting.FrameSync);
            savedInactiveHz = host.MaximumInactiveHz;
            savedAudioInactiveHz = host.AudioThread?.InactiveHz;
            savedInputInactiveHz = host.InputThread?.InactiveHz;
            savedDrawCap = host.DrawFrameRateCap.Value;
            savedUnlimitedFrames = host.AllowBenchmarkUnlimitedFrames;
            savedPresetBeforeRun = presetBindable.Value;
            savedProfile = new PerformancePresetProfile(menuFrameRate.Value, idleFrameRateDrop.Value,
                menuRenderScale.Value, gameplayRenderScale.Value, potatoMode.Value, ultraPotatoMode.Value);

            // Temporarily unlock multi-core + unlimited frame rate + 100% scale & full effects so 60 Hz menu caps
            // or VSync never artificially clamp the benchmark.
            menuFrameRate.Value = MenuFrameRateMode.SameAsGameplay;
            idleFrameRateDrop.Value = false;
            menuRenderScale.Value = 1.0f;
            gameplayRenderScale.Value = 1.0f;
            potatoMode.Value = false;
            ultraPotatoMode.Value = false;

            frameworkConfig.SetValue(FrameworkSetting.ExecutionMode, ExecutionMode.MultiThreaded);
            host.AllowBenchmarkUnlimitedFrames = true;
            host.DrawFrameRateCap.Value = 0;
            frameworkConfig.SetValue(FrameworkSetting.FrameSync, FrameSync.UnlimitedNoCap);
            host.MaximumInactiveHz = double.MaxValue;

            if (host.AudioThread != null)
                host.AudioThread.InactiveHz = host.AudioThread.ActiveHz;
            if (host.InputThread != null)
                host.InputThread.InactiveHz = host.InputThread.ActiveHz;

            uncappedApplied = true;
        }

        private void restoreHostCaps()
        {
            recordingDrawFrames = false;

            if (!uncappedApplied)
                return;

            host.AllowBenchmarkUnlimitedFrames = savedUnlimitedFrames;
            frameworkConfig.SetValue(FrameworkSetting.ExecutionMode, savedExecutionMode);
            frameworkConfig.SetValue(FrameworkSetting.FrameSync, savedFrameSync);
            host.DrawFrameRateCap.Value = savedDrawCap;
            host.MaximumInactiveHz = savedInactiveHz;

            // The frame limiter can reset both thread rates when the cap or sync mode changes.
            if (savedAudioInactiveHz.HasValue && host.AudioThread != null)
                host.AudioThread.InactiveHz = savedAudioInactiveHz.Value;
            if (savedInputInactiveHz.HasValue && host.InputThread != null)
                host.InputThread.InactiveHz = savedInputInactiveHz.Value;

            uncappedApplied = false;
        }

        private void cancelBenchmarkIfRunning()
        {
            if (phase == BenchmarkPhase.Idle)
                return;

            phase = BenchmarkPhase.Idle;
            restoreProfile();
            restoreHostCaps();
            blurLayer.FadeOut();
            benchmarkStage.FadeOut();
            benchmarkButton.Enabled.Value = true;
            updateSelection();
        }

        private void startBenchmark()
        {
            if (phase != BenchmarkPhase.Idle)
                return;

            benchmarkStages.Clear();
            applyUncappedHostCaps();

            benchmarkStartTime = Time.Current;
            lastHudUpdateTime = 0;
            blurLayer.Alpha = 0;

            benchmarkButton.Enabled.Value = false;
            benchmarkStage.FadeIn(150, Easing.OutQuint);
            enterPhase(BenchmarkPhase.Warmup);
        }

        private void enterPhase(BenchmarkPhase next)
        {
            recordingDrawFrames = false;
            phase = next;
            phaseStartTime = Time.Current;

            switch (next)
            {
                case BenchmarkPhase.Warmup:
                    blurLayer.Alpha = 0;
                    benchmarkStatusText.Text = "Warming up multi-core threads & GPU pipeline...";
                    break;

                case BenchmarkPhase.GameplayDense:
                    blurLayer.Alpha = 0;
                    settleFramesRemaining = 4;
                    recordingDrawFrames = true;
                    break;

                case BenchmarkPhase.FboOverdrawBlur:
                    blurLayer.FadeIn(120, Easing.OutQuint);
                    settleFramesRemaining = 4;
                    recordingDrawFrames = true;
                    break;
            }
        }

        private void onDrawFrameRendered(double drawDeltaMs)
        {
            if (!recordingDrawFrames)
                return;

            int settle = Interlocked.Decrement(ref settleFramesRemaining);
            if (settle >= 0)
            {
                if (settle == 0)
                    collector.Begin();
                return;
            }

            double drawHz = host.DrawThread?.Clock.FramesPerSecond ?? 0;
            double updateHz = host.UpdateThread?.Clock.FramesPerSecond ?? 0;
            collector.RecordFrame(drawDeltaMs, drawHz, updateHz);
        }

        protected override void Update()
        {
            base.Update();

            if (phase == BenchmarkPhase.Idle)
                return;

            double totalElapsed = Time.Current - benchmarkStartTime;
            double phaseElapsed = Time.Current - phaseStartTime;
            float t = (float)(totalElapsed * 0.001);

            for (int i = 0; i < denseObjects.Length; i++)
            {
                var d = denseObjects[i];
                float angle = t * (1.35f + (i % 7) * 0.22f) + i * 0.31f;
                d.X = 0.5f + 0.44f * MathF.Cos(angle);
                d.Y = 0.5f + 0.36f * MathF.Sin(angle * 1.13f);
                float pulse = 0.78f + 0.28f * (0.5f + 0.5f * MathF.Sin(t * 4.5f + i * 0.4f));
                d.Scale = new Vector2(pulse);
            }

            if (phase == BenchmarkPhase.FboOverdrawBlur)
            {
                for (int i = 0; i < blurBuffers.Count; i++)
                {
                    var buf = blurBuffers[i];
                    buf.X = MathF.Sin(t * (1.2f + i * 0.35f)) * 22f;
                    buf.Y = MathF.Cos(t * (1.0f + i * 0.28f)) * 12f;
                    float sigma = 5f + i * 4f + 1.8f * MathF.Sin(t * 2.4f + i);
                    buf.BlurSigma = new Vector2(Math.Max(1f, sigma));
                }
            }

            if (Time.Current - lastHudUpdateTime >= 200)
            {
                lastHudUpdateTime = Time.Current;
                double totalTargetMs = warmup_duration_ms + stage_duration_ms * 2;
                double remaining = Math.Max(0, (totalTargetMs - totalElapsed) / 1000.0);
                double drawFps = host.DrawThread?.Clock.FramesPerSecond ?? 0;
                double updateHz = host.UpdateThread?.Clock.FramesPerSecond ?? 0;
                string stageLabel = phase switch
                {
                    BenchmarkPhase.Warmup => "Warmup",
                    BenchmarkPhase.GameplayDense => "Stage 1/2 Dense",
                    BenchmarkPhase.FboOverdrawBlur => "Stage 2/2 FBO Blur",
                    _ => "Benchmark",
                };
                benchmarkStatusText.Text = $"{stageLabel} · {remaining:0.0}s left · Draw {drawFps:0} fps · Update {updateHz:0} Hz";
            }

            double targetMs = phase == BenchmarkPhase.Warmup ? warmup_duration_ms : stage_duration_ms;
            if (phaseElapsed < targetMs)
                return;

            switch (phase)
            {
                case BenchmarkPhase.Warmup:
                    enterPhase(BenchmarkPhase.GameplayDense);
                    break;

                case BenchmarkPhase.GameplayDense:
                    recordingDrawFrames = false;
                    benchmarkStages.Add(collector.Finish("gameplay_dense", captureGlobalStatistics: false));
                    enterPhase(BenchmarkPhase.FboOverdrawBlur);
                    break;

                case BenchmarkPhase.FboOverdrawBlur:
                    recordingDrawFrames = false;
                    benchmarkStages.Add(collector.Finish("fbo_overdraw_blur", captureGlobalStatistics: false));
                    finishBenchmark();
                    break;
            }
        }

        private void finishBenchmark()
        {
            phase = BenchmarkPhase.Idle;
            restoreHostCaps();
            blurLayer.FadeOut(200, Easing.OutQuint);
            benchmarkStage.FadeOut(250, Easing.OutQuint);
            benchmarkButton.Enabled.Value = true;
            benchmarkButton.Text = "Re-run 5-second uncapped benchmark";

            var (suggested, reason) = SomtumBenchmarkAnalyzer.RecommendPreset(benchmarkStages);
            recommendationText.Text = $"Benchmark result: {suggested.GetDescription()} ({reason})";
            applyPreset(suggested);
        }

        private sealed partial class BenchmarkDrawProbe : Drawable
        {
            private readonly Action<double> onDrawFrame;
            private readonly ProbeSharedClock clock = new ProbeSharedClock();

            public BenchmarkDrawProbe(Action<double> onDrawFrame)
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

            protected override DrawNode CreateDrawNode() => new ProbeDrawNode(this, onDrawFrame, clock);

            private sealed class ProbeSharedClock
            {
                public long LastDrawTimestamp;
            }

            private sealed class ProbeDrawNode : DrawNode
            {
                private readonly Action<double> callback;
                private readonly ProbeSharedClock clock;

                public ProbeDrawNode(BenchmarkDrawProbe source, Action<double> callback, ProbeSharedClock clock)
                    : base(source)
                {
                    this.callback = callback;
                    this.clock = clock;
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    long now = Stopwatch.GetTimestamp();
                    long prev = clock.LastDrawTimestamp;
                    clock.LastDrawTimestamp = now;

                    if (prev > 0)
                    {
                        double deltaMs = Stopwatch.GetElapsedTime(prev, now).TotalMilliseconds;
                        if (deltaMs > 0 && deltaMs < 2000)
                            callback(deltaMs);
                    }
                }
            }
        }

        private partial class PresetRow : OsuClickableContainer
        {
            private readonly string title;
            private readonly string description;
            private Box background = null!;
            private Box indicator = null!;

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            private bool selected;

            public bool Selected
            {
                get => selected;
                set
                {
                    selected = value;
                    if (IsLoaded)
                        updateState();
                }
            }

            public PresetRow(string title, string description, Action onSelect)
            {
                this.title = title;
                this.description = description;
                Action = onSelect;
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Masking = true;
                CornerRadius = 8;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background4,
                    },
                    indicator = new Box
                    {
                        RelativeSizeAxes = Axes.Y,
                        Width = 5,
                        Colour = colourProvider.Highlight1,
                        Alpha = 0,
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Padding = new MarginPadding { Horizontal = 16, Vertical = 10 },
                        Spacing = new Vector2(0, 2),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = title,
                                Font = OsuFont.Default.With(size: 16, weight: FontWeight.SemiBold),
                            },
                            new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: 13))
                            {
                                Text = description,
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Colour = colourProvider.Content2,
                            },
                        },
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                updateState();
            }

            private void updateState()
            {
                background.FadeColour(selected ? colourProvider.Background2 : colourProvider.Background4, 150, Easing.OutQuint);
                indicator.FadeTo(selected ? 1 : 0, 150, Easing.OutQuint);
            }
        }
    }
}
