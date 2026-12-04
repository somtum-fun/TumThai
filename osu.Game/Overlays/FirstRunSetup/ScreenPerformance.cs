// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai!Next: recommends a performance preset (High / Balanced / Battery / Potato / Extreme Potato)
    /// from device signals and an optional 5-second live benchmark. Never forced; changeable anytime in Settings.
    /// </summary>
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.Performance))]
    public partial class ScreenPerformance : WizardScreen
    {
        private const double benchmark_duration_ms = 5000;
        private const int benchmark_particle_count = 160;

        private Bindable<PerformancePreset> presetBindable = null!;
        private Bindable<MenuFrameRateMode> menuFrameRate = null!;
        private Bindable<bool> idleFrameRateDrop = null!;
        private Bindable<float> menuRenderScale = null!;
        private Bindable<float> gameplayRenderScale = null!;
        private Bindable<bool> potatoMode = null!;
        private Bindable<bool> ultraPotatoMode = null!;

        private readonly Dictionary<PerformancePreset, PresetRow> presetRows = new Dictionary<PerformancePreset, PresetRow>();

        private OsuSpriteText deviceInfoText = null!;
        private OsuSpriteText recommendationText = null!;
        private SettingsButton benchmarkButton = null!;
        private Container benchmarkStage = null!;
        private Circle[] benchmarkParticles = Array.Empty<Circle>();
        private OsuSpriteText benchmarkStatusText = null!;

        private bool benchmarkRunning;
        private double benchmarkStartTime;
        private int benchmarkFrames;
        private double benchmarkElapsedSum;
        private PerformancePreset initialRecommendation;

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            presetBindable = config.GetBindable<PerformancePreset>(OsuSetting.PerformancePreset);
            menuFrameRate = config.GetBindable<MenuFrameRateMode>(OsuSetting.MenuFrameRate);
            idleFrameRateDrop = config.GetBindable<bool>(OsuSetting.IdleFrameRateDrop);
            menuRenderScale = config.GetBindable<float>(OsuSetting.MenuRenderScale);
            gameplayRenderScale = config.GetBindable<float>(OsuSetting.GameplayRenderScale);
            potatoMode = config.GetBindable<bool>(OsuSetting.PotatoMode);
            ultraPotatoMode = config.GetBindable<bool>(OsuSetting.UltraUltimatePotatoMode);

            var (recommended, reason) = PerformancePresetHelper.RecommendForCurrentDevice();
            initialRecommendation = recommended;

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
                Height = 90,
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
                    benchmarkStatusText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Depth = -1,
                        Font = OsuFont.Default.With(size: 16, weight: FontWeight.SemiBold),
                        Text = "Running 5-second performance check...",
                    },
                },
            };

            var particles = new Circle[benchmark_particle_count];
            var rng = new Random(1337);
            for (int i = 0; i < particles.Length; i++)
            {
                particles[i] = new Circle
                {
                    RelativePositionAxes = Axes.Both,
                    Origin = Anchor.Centre,
                    Position = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble()),
                    Size = new Vector2(8 + (i % 14)),
                    Colour = new Color4(0.4f + (i % 6) * 0.1f, 0.5f + (i % 5) * 0.1f, 0.95f, 0.45f),
                };
                benchmarkStage.Add(particles[i]);
            }
            benchmarkParticles = particles;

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
                    Text = "Run 5-second benchmark to refine suggestion",
                    Action = startBenchmark,
                },
                benchmarkStage,
                presetFlow,
            };
        }

        private double benchmarkMaxFrameMs;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Preselect on the update thread (never inside BDL load, since SettingsOverlay's SwitchButtons may already be bound).
            if (presetBindable.Value == PerformancePreset.Custom && !potatoMode.Value && !ultraPotatoMode.Value && menuFrameRate.Value == MenuFrameRateMode.SameAsGameplay)
                applyPreset(initialRecommendation);
            else
                updateSelection();
        }

        private void addPresetRow(FillFlowContainer flow, PerformancePreset preset, string description)
        {
            var row = new PresetRow(preset.GetDescription(), description, () => applyPreset(preset));
            presetRows[preset] = row;
            flow.Add(row);
        }

        private void applyPreset(PerformancePreset preset)
        {
            var profile = PerformancePresetHelper.GetProfile(preset);
            presetBindable.Value = preset;
            menuFrameRate.Value = profile.MenuFrameRate;
            idleFrameRateDrop.Value = profile.IdleFrameRateDrop;
            menuRenderScale.Value = profile.MenuRenderScale;
            gameplayRenderScale.Value = profile.GameplayRenderScale;
            potatoMode.Value = profile.PotatoMode;
            ultraPotatoMode.Value = profile.UltraPotatoMode;

            updateSelection();
        }

        private void updateSelection()
        {
            foreach (var (preset, row) in presetRows)
                row.Selected = presetBindable.Value == preset;
        }

        private void startBenchmark()
        {
            if (benchmarkRunning)
                return;

            benchmarkRunning = true;
            benchmarkStartTime = Time.Current;
            benchmarkFrames = 0;
            benchmarkElapsedSum = 0;
            benchmarkMaxFrameMs = 0;

            benchmarkButton.Enabled.Value = false;
            benchmarkStage.FadeIn(150, Easing.OutQuint);
        }

        protected override void Update()
        {
            base.Update();

            if (!benchmarkRunning)
                return;

            double elapsed = Time.Current - benchmarkStartTime;
            double frameMs = Time.Elapsed;

            if (frameMs > 0 && frameMs < 1000)
            {
                benchmarkFrames++;
                benchmarkElapsedSum += frameMs;
                if (frameMs > benchmarkMaxFrameMs)
                    benchmarkMaxFrameMs = frameMs;
            }

            float t = (float)(elapsed / 1000.0);
            for (int i = 0; i < benchmarkParticles.Length; i++)
            {
                var p = benchmarkParticles[i];
                float phase = i * 0.37f;
                p.X = 0.5f + 0.44f * MathF.Sin(t * (1.2f + (i % 5) * 0.3f) + phase);
                p.Y = 0.5f + 0.38f * MathF.Cos(t * (1.5f + (i % 4) * 0.4f) + phase);
                p.Rotation = t * 90f + i * 10f;
            }

            double remaining = Math.Max(0, (benchmark_duration_ms - elapsed) / 1000.0);
            double liveFps = benchmarkElapsedSum > 0 ? (benchmarkFrames * 1000.0 / benchmarkElapsedSum) : 0;
            benchmarkStatusText.Text = $"Benchmarking... {remaining:0.0}s left ({liveFps:0} fps)";

            if (elapsed >= benchmark_duration_ms)
                finishBenchmark(liveFps);
        }

        private void finishBenchmark(double avgFps)
        {
            benchmarkRunning = false;
            benchmarkButton.Enabled.Value = true;
            benchmarkStage.FadeOut(250, Easing.OutQuint);

            PerformancePreset suggested;
            string reason;

            if (avgFps < 45)
            {
                suggested = PerformancePreset.ExtremePotato;
                reason = $"benchmark {avgFps:0} fps — Extreme Potato recommended";
            }
            else if (avgFps < 75)
            {
                suggested = PerformancePreset.Potato;
                reason = $"benchmark {avgFps:0} fps — Potato recommended";
            }
            else if (RuntimeInfo.OS == RuntimeInfo.Platform.Android || RuntimeInfo.OS == RuntimeInfo.Platform.iOS || avgFps < 110)
            {
                suggested = PerformancePreset.Balanced;
                reason = $"benchmark {avgFps:0} fps — Balanced recommended";
            }
            else
            {
                suggested = PerformancePreset.High;
                reason = $"benchmark {avgFps:0} fps — High recommended";
            }

            recommendationText.Text = $"Benchmark result: {suggested.GetDescription()} ({reason}, worst frame {benchmarkMaxFrameMs:0.#} ms)";
            applyPreset(suggested);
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
