// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Dialog;
using osu.Game.Screens.Utility;

namespace osu.Game.Overlays.Settings.Sections.Graphics
{
    public partial class RendererSettings : SettingsSubsection
    {
        protected override LocalisableString Header => GraphicsSettingsStrings.RendererHeader;

        private bool automaticRendererInUse;

        private FormCheckBox? dangerousUnlimitedCheckbox;
        private readonly Bindable<SettingsNote.Data?> dangerousUnlimitedNote = new Bindable<SettingsNote.Data?>();
        private readonly Bindable<SettingsNote.Data?> rendererNote = new Bindable<SettingsNote.Data?>();
        private readonly Bindable<SettingsNote.Data?> inputAudioHzNote = new Bindable<SettingsNote.Data?>();
        private readonly Bindable<SettingsNote.Data?> frameSyncNote = new Bindable<SettingsNote.Data?>();
        private readonly Bindable<SettingsNote.Data?> presetNote = new Bindable<SettingsNote.Data?>();
        private readonly Bindable<SettingsNote.Data?> androidSustainedNote = new Bindable<SettingsNote.Data?>();
        private readonly BindableBool inputAudioHzCustomCanBeShown = new BindableBool();
        private bool applyingPreset;

        [BackgroundDependencyLoader]
        private void load(FrameworkConfigManager config, OsuConfigManager osuConfig, IDialogOverlay? dialogOverlay, OsuGame? game, GameHost host)
        {
            var renderer = config.GetBindable<RendererType>(FrameworkSetting.Renderer);
            automaticRendererInUse = renderer.Value == RendererType.Automatic;

            var dangerousUnlimitedNoCap = config.GetBindable<bool>(FrameworkSetting.AllowDangerousUnlimitedNoCap);
            var frameSync = config.GetBindable<FrameSync>(FrameworkSetting.FrameSync);
            var inputAudioHz = osuConfig.GetBindable<InputAudioHzMode>(OsuSetting.InputAudioHz);
            var displayRefreshRate = osuConfig.GetBindable<DisplayRefreshRateMode>(OsuSetting.DisplayRefreshRate);
            var performancePreset = osuConfig.GetBindable<PerformancePreset>(OsuSetting.PerformancePreset);
            var menuFrameRate = osuConfig.GetBindable<MenuFrameRateMode>(OsuSetting.MenuFrameRate);
            var idleFrameRateDrop = osuConfig.GetBindable<bool>(OsuSetting.IdleFrameRateDrop);
            var menuRenderScale = osuConfig.GetBindable<float>(OsuSetting.MenuRenderScale);
            var gameplayRenderScale = osuConfig.GetBindable<float>(OsuSetting.GameplayRenderScale);
            var thermalProtection = osuConfig.GetBindable<bool>(OsuSetting.ThermalProtection);
            var potatoMode = osuConfig.GetBindable<bool>(OsuSetting.PotatoMode);
            var ultraPotatoMode = osuConfig.GetBindable<bool>(OsuSetting.UltraUltimatePotatoMode);

            IEnumerable<RendererType> availableRenderers = host.GetPreferredRenderersForCurrentPlatform().Order();

            // Keep Deferred_Vulkan hidden unless already active; standard Veldrid Vulkan is exposed on Windows and Linux.
            if (renderer.Value != RendererType.Deferred_Vulkan)
                availableRenderers = availableRenderers.Where(t => t != RendererType.Deferred_Vulkan);

            var children = new List<Drawable>
            {
                new SettingsItemV2(new RendererDropdown
                {
                    Caption = GraphicsSettingsStrings.Renderer,
                    Current = renderer,
                    Items = availableRenderers,
                })
                {
                    Keywords = new[] { @"compatibility", @"directx", @"vulkan", @"opengl", @"metal" },
                    Note = { BindTarget = rendererNote },
                },
                // TODO: this needs to be a custom dropdown at some point
                new SettingsItemV2(new FormEnumDropdown<FrameSync>
                {
                    Caption = GraphicsSettingsStrings.FrameLimiter,
                    Current = frameSync,
                })
                {
                    Keywords = new[] { @"fps", @"framerate" },
                    Note = { BindTarget = frameSyncNote },
                },
                new SettingsItemV2(new FormEnumDropdown<DisplayRefreshRateMode>
                {
                    Caption = "Display refresh rate",
                    HintText = "Selects the target screen refresh rate (60 / 90 / 120 / 144 / 165 / 240 Hz) on Android and for 2x / 4x / 8x frame limiter multipliers.",
                    Current = displayRefreshRate,
                })
                {
                    Keywords = new[] { @"hz", @"refresh", @"display", @"60", @"90", @"120", @"144", @"165", @"240", @"fps" },
                },
                new SettingsItemV2(new FormEnumDropdown<PerformancePreset>
                {
                    Caption = "Performance preset",
                    HintText = "Adjusts menu frame rate, idle drop, render scale, and potato mode together. Changing any item below switches this to Custom.",
                    Current = performancePreset,
                })
                {
                    Keywords = new[] { @"preset", @"high", @"balanced", @"battery", @"potato", @"extreme", @"performance", @"power", @"heat" },
                    Note = { BindTarget = presetNote },
                },
                new SettingsButtonV2
                {
                    Text = "Run performance benchmark...",
                    Keywords = new[] { @"benchmark", @"perf", @"fps", @"frame", @"gc", @"stress", @"preset" },
                    Action = () => game?.PerformFromScreen(menu => menu.Push(new SomtumBenchmarkScreen())),
                },
                new SettingsItemV2(new FormEnumDropdown<MenuFrameRateMode>
                {
                    Caption = "Menu frame rate",
                    HintText = "Caps the draw frame rate on menus, song select, and results to reduce heat and battery drain. Gameplay, replays, and spectating always run at full rate.",
                    Current = menuFrameRate,
                })
                {
                    Keywords = new[] { @"fps", @"hz", @"menu", @"battery", @"heat", @"power", @"cap", @"limit", @"30", @"60", @"90", @"120" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Drop menu frame rate when idle",
                    HintText = "Drops the menu draw rate to 30 Hz after 30 seconds without input. Wakes up immediately on any input and never activates during gameplay.",
                    Current = idleFrameRateDrop,
                })
                {
                    Keywords = new[] { @"idle", @"fps", @"battery", @"heat", @"power", @"menu", @"30" },
                },
                new SettingsItemV2(new FormSliderBar<float>
                {
                    Caption = "Menu render scale",
                    HintText = "Scales rendering resolution on menus, song select, and results. Lowering below 100% cuts GPU load on high-DPI phones and 4K screens.",
                    Current = menuRenderScale,
                    KeyboardStep = 0.05f,
                    DisplayAsPercentage = true,
                })
                {
                    Keywords = new[] { @"render", @"scale", @"resolution", @"menu", @"dpi", @"4k", @"gpu", @"battery" },
                },
                new SettingsItemV2(new FormSliderBar<float>
                {
                    Caption = "Gameplay render scale",
                    HintText = "Scales rendering resolution during gameplay without affecting touch, mouse, or tablet coordinates.",
                    Current = gameplayRenderScale,
                    KeyboardStep = 0.05f,
                    DisplayAsPercentage = true,
                })
                {
                    Keywords = new[] { @"render", @"scale", @"resolution", @"gameplay", @"dpi", @"4k", @"gpu", @"fps" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Thermal / battery awareness",
                    HintText = "Automatically lowers menu frame rate (and gameplay render scale under severe heat) when the OS reports thermal throttling or battery saver. Never caps gameplay FPS.",
                    Current = thermalProtection,
                })
                {
                    Keywords = new[] { @"thermal", @"heat", @"battery", @"power", @"throttle", @"android" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Timestamped gameplay input (experimental)",
                    HintText = "Use event capture times for live input. Leave off for the original timing path.",
                    Current = osuConfig.GetBindable<bool>(OsuSetting.PerformanceExperimentTimestampedInput),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Limit audio visualisation updates",
                    HintText = "Read audio levels and frequency data at most 60 times per second. Playback is unaffected.",
                    Current = osuConfig.GetBindable<bool>(OsuSetting.ThrottleAudioAnalysis),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Pause audio device scans during gameplay",
                    HintText = "Avoid periodic device scans. New audio devices may not appear until gameplay ends.",
                    Current = osuConfig.GetBindable<bool>(OsuSetting.PauseAudioDevicePolling),
                }),
                new SettingsItemV2(new FormEnumDropdown<InputAudioHzMode>
                {
                    Caption = "Input / audio rate",
                    HintText = "Controls how frequently input, audio, and multi-threaded gameplay updates run.",
                    Current = inputAudioHz,
                })
                {
                    Keywords = new[] { @"hz", @"polling", @"input", @"audio", @"update", @"latency", @"1000", @"2000", @"4000", @"8000", @"custom" },
                    Note = { BindTarget = inputAudioHzNote },
                },
                // TumThai!Next: the player's own rate, typed in or slid, when the rate above is Custom.
                new SettingsItemV2(new FormSliderBar<int>
                {
                    Caption = "Custom input / audio rate",
                    HintText = "Any rate from 250 to 16000 Hz. Click the number to type an exact value.",
                    Current = osuConfig.GetBindable<int>(OsuSetting.InputAudioHzCustom),
                    KeyboardStep = 50,
                    TransferValueOnCommit = true,
                    LabelFormat = v => $@"{v} Hz",
                })
                {
                    Keywords = new[] { @"hz", @"polling", @"input", @"audio", @"custom" },
                    CanBeShown = { BindTarget = inputAudioHzCustomCanBeShown },
                },
                new SettingsItemV2(dangerousUnlimitedCheckbox = new FormCheckBox
                {
                    Caption = "Uncap all threads in Unlimited mode (experimental)",
                    HintText = "Allows the experimental Unlimited mode to uncap update, input, and audio scheduling too. This can cause audio pops, stutters, and extra heat.",
                    Current = dangerousUnlimitedNoCap,
                })
                {
                    Keywords = new[] { @"fps", @"unlimited", @"no cap", @"danger", @"audio" },
                    Note = { BindTarget = dangerousUnlimitedNote },
                },
                new SettingsItemV2(new FormEnumDropdown<ExecutionMode>
                {
                    Caption = GraphicsSettingsStrings.ThreadingMode,
                    Current = config.GetBindable<ExecutionMode>(FrameworkSetting.ExecutionMode)
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GraphicsSettingsStrings.ShowFPS,
                    Current = osuConfig.GetBindable<bool>(OsuSetting.ShowFpsDisplay),
                })
                {
                    Keywords = new[] { @"framerate", @"counter" },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Show latency counter (Audio / Input / Draw ms)",
                    HintText = "Displays a compact real-time breakdown of audio output latency, input interval, and draw frame time.",
                    Current = osuConfig.GetBindable<bool>(OsuSetting.ShowLatencyCounter),
                })
                {
                    Keywords = new[] { @"latency", @"ms", @"fps", @"counter", @"performance", @"audio" },
                },
            };

            if (RuntimeInfo.OS == RuntimeInfo.Platform.Android)
            {
                var androidSustained = osuConfig.GetBindable<bool>(OsuSetting.AndroidSustainedPerformance);

                children.Add(new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Sustained performance mode (thermal clock cap)",
                    HintText = "Caps peak CPU/GPU boost frequencies to limit heat on older phones. Leave off on Android 12+ where ADPF boosts gameplay dynamically.",
                    Current = androidSustained,
                })
                {
                    Keywords = new[] { @"android", @"thermal", @"sustained", @"performance", @"throttling", @"one ui", @"gos", @"adpf" },
                    Note = { BindTarget = androidSustainedNote },
                });

                androidSustained.BindValueChanged(v =>
                {
                    androidSustainedNote.Value = v.NewValue
                        ? new SettingsNote.Data(
                            "Active: Android will cap peak CPU and GPU boost clocks from startup. Turn this off if you want maximum refresh rate and lowest input latency.",
                            SettingsNote.Type.Warning)
                        : new SettingsNote.Data(
                            "Recommended: leave off (ADPF dynamic thread boosting runs automatically during gameplay). "
                            + "On Samsung One UI, also enable Gaming Hub → Game Booster → Labs → 'Alternate game performance management' and 120 Hz Game motion smoothness.",
                            SettingsNote.Type.Informational);
                }, true);
            }

            children.Add(new PotatoModeToggleAndRestart());
            children.Add(new UltraUltimatePotatoModeToggleAndRestart());
            children.Add(new SettingsItemV2(new FormCheckBox
            {
                Caption = "Live pp in ultra ultimate potato mode",
                HintText = "Keeps the pp counter (skins, osu!droid theme) and the leaderboard's live pp working in ultra ultimate potato mode. "
                           + "Uses some CPU when a map starts. Takes effect from the next play.",
                Current = osuConfig.GetBindable<bool>(OsuSetting.UltraPotatoLivePerformance),
            })
            {
                Keywords = new[] { @"pp", @"performance", @"counter", @"potato", @"ultra", @"live", @"droid", @"skin" },
            });

            Children = children;

            if (PerformancePresetHelper.DetectLinuxX11XfceCompositorWarning() is string xfceWarning)
                rendererNote.Value = new SettingsNote.Data(xfceWarning, SettingsNote.Type.Warning);

            var (recommendedPreset, recommendedReason) = PerformancePresetHelper.RecommendForCurrentDevice(host.Renderer.GpuAdapterDescription);

            void updatePresetNote()
            {
                bool restartNeeded = potatoMode.Value != Performance.PotatoMode.Active || ultraPotatoMode.Value != Performance.PotatoMode.UltraActive;
                if (restartNeeded)
                {
                    presetNote.Value = new SettingsNote.Data(
                        "Potato / Extreme Potato mode changes take full effect after restarting the game.",
                        SettingsNote.Type.Warning);
                }
                else
                {
                    presetNote.Value = new SettingsNote.Data(
                        $"Suggested for this device: {recommendedPreset.GetDescription()} ({recommendedReason}).",
                        SettingsNote.Type.Informational);
                }
            }

            performancePreset.BindValueChanged(v =>
            {
                if (v.NewValue == PerformancePreset.Custom)
                {
                    updatePresetNote();
                    return;
                }

                applyingPreset = true;
                try
                {
                    var profile = PerformancePresetHelper.GetProfile(v.NewValue);
                    menuFrameRate.Value = profile.MenuFrameRate;
                    idleFrameRateDrop.Value = profile.IdleFrameRateDrop;
                    menuRenderScale.Value = profile.MenuRenderScale;
                    gameplayRenderScale.Value = profile.GameplayRenderScale;
                    PotatoModeRestartCoordinator.SetWithoutPrompt(potatoMode, profile.PotatoMode, ultraPotatoMode, profile.UltraPotatoMode);
                }
                finally
                {
                    applyingPreset = false;
                }

                updatePresetNote();
                PotatoModeRestartCoordinator.PromptIfRestartNeeded(
                    game,
                    dialogOverlay,
                    osuConfig,
                    ultraRequested: ultraPotatoMode.Value,
                    onDeclined: () =>
                    {
                        if (performancePreset.Value != PerformancePreset.Custom)
                            performancePreset.Value = PerformancePreset.Custom;

                        updatePresetNote();
                    });
            });

            void markCustom()
            {
                if (applyingPreset)
                    return;

                if (performancePreset.Value != PerformancePreset.Custom)
                    performancePreset.Value = PerformancePreset.Custom;

                updatePresetNote();
            }

            menuFrameRate.BindValueChanged(_ => markCustom());
            idleFrameRateDrop.BindValueChanged(_ => markCustom());
            menuRenderScale.BindValueChanged(_ => markCustom());
            gameplayRenderScale.BindValueChanged(_ => markCustom());
            potatoMode.BindValueChanged(_ => markCustom());
            ultraPotatoMode.BindValueChanged(_ => markCustom());
            updatePresetNote();

            inputAudioHz.BindValueChanged(v =>
            {
                inputAudioHzCustomCanBeShown.Value = v.NewValue == InputAudioHzMode.Custom;

                if (Performance.PotatoMode.UltraActive)
                {
                    inputAudioHzNote.Value = new SettingsNote.Data(
                        "Ultra ultimate potato mode is active and caps the input/audio/update rate at 250 Hz for minimum CPU usage.",
                        SettingsNote.Type.Informational);
                    return;
                }

                if (Performance.PotatoMode.Active)
                {
                    inputAudioHzNote.Value = new SettingsNote.Data(
                        "Potato mode is active and caps the input/audio/update rate at 500 Hz to save CPU. Pick Custom to go lower (down to 250 Hz).",
                        SettingsNote.Type.Informational);
                    return;
                }

                inputAudioHzNote.Value = v.NewValue switch
                {
                    InputAudioHzMode.Hz500 => new SettingsNote.Data(
                        "500 Hz reduces CPU usage and battery drain on weaker laptops and mobile devices.",
                        SettingsNote.Type.Informational),
                    InputAudioHzMode.Hz1000 => new SettingsNote.Data(
                        "1000 Hz is the standard rate and works well for most 125-1000 Hz mice, tablets, and keyboards.",
                        SettingsNote.Type.Informational),
                    InputAudioHzMode.Hz2000 => new SettingsNote.Data(
                        "2000 Hz gives lower input/update quantization for competitive play and high-polling peripherals.",
                        SettingsNote.Type.Informational),
                    InputAudioHzMode.Hz4000 => new SettingsNote.Data(
                        "4000 Hz is intended for 2000-4000 Hz mice/keyboards on fast multi-core desktop CPUs.",
                        SettingsNote.Type.Warning),
                    InputAudioHzMode.Hz8000 => new SettingsNote.Data(
                        "8000 Hz uses significant CPU time. Lower this to 2000 or 4000 Hz if you notice frame drops or audio crackles.",
                        SettingsNote.Type.Warning),
                    InputAudioHzMode.Custom => new SettingsNote.Data(
                        "Set your own rate below. Above 4000 Hz uses a lot of CPU: lower it if you notice frame drops or audio crackles.",
                        SettingsNote.Type.Informational),
                    _ => null
                };
            }, true);

            // TumThai!Next: "Unlimited" (UnlimitedNoCap) has no cap at all, unlike "Basically unlimited" (osu!'s, capped at
            // 1000 fps), so say what it costs.
            frameSync.BindValueChanged(v =>
            {
                frameSyncNote.Value = v.NewValue == FrameSync.UnlimitedNoCap
                    ? new SettingsNote.Data(
                        "Unlimited has no frame cap at all (\"Basically unlimited\" stops at 1000 fps): your graphics card runs flat out, "
                        + "with more heat, power use and fan noise, and on some systems stutters or crashes. It's experimental. "
                        + "Basically unlimited, or 2x, 4x or 8x refresh rate, is usually just as smooth.",
                        SettingsNote.Type.Warning)
                    : null;
            }, true);

            dangerousUnlimitedNoCap.BindValueChanged(v =>
            {
                dangerousUnlimitedNote.Value = v.NewValue
                    ? new SettingsNote.Data("Unsafe mode enabled: Unlimited can now uncap input and audio scheduling too. Disable this first if audio starts doubling, popping, or stuttering.", SettingsNote.Type.Warning)
                    : new SettingsNote.Data("Recommended: leave this off. Unlimited uncapped rendering still keeps input and audio scheduling protected.", SettingsNote.Type.Informational);
            }, true);

            bool isDeferredRenderer(RendererType t) =>
                t == RendererType.Deferred_Direct3D11
                || t == RendererType.Deferred_Metal
                || t == RendererType.Deferred_OpenGL
                || t == RendererType.Deferred_Vulkan;

            void applyDangerousUnlimitedGate(RendererType resolvedRenderer)
            {
                if (isDeferredRenderer(resolvedRenderer))
                {
                    if (dangerousUnlimitedNoCap.Value)
                        dangerousUnlimitedNoCap.Value = false;

                    dangerousUnlimitedNoCap.Disabled = true;
                    if (dangerousUnlimitedCheckbox != null)
                        dangerousUnlimitedCheckbox.Current.Disabled = true;

                    dangerousUnlimitedNote.Value = new SettingsNote.Data(
                        "Disabled on the Deferred renderer: uncapped update + Deferred = unbounded memory growth + crash. Switch to a non-deferred renderer if you really want this.",
                        SettingsNote.Type.Warning);
                }
                else
                {
                    dangerousUnlimitedNoCap.Disabled = false;
                    if (dangerousUnlimitedCheckbox != null)
                        dangerousUnlimitedCheckbox.Current.Disabled = false;
                }
            }

            applyDangerousUnlimitedGate(host.ResolvedRenderer);

            RendererType baselineRenderer = automaticRendererInUse ? RendererType.Automatic : host.ResolvedRenderer;
            bool suppressRendererPrompt = false;
            ConfirmDialog? activeRendererDialog = null;

            void revertRenderer()
            {
                suppressRendererPrompt = true;

                try
                {
                    renderer.Value = baselineRenderer;
                    config.Save();
                }
                finally
                {
                    suppressRendererPrompt = false;
                }
            }

            renderer.BindValueChanged(r =>
            {
                if (suppressRendererPrompt)
                    return;

                bool matchesActiveRenderer = r.NewValue == baselineRenderer
                                             || (r.NewValue == host.ResolvedRenderer && !automaticRendererInUse);

                if (matchesActiveRenderer)
                {
                    var dialogToDismiss = activeRendererDialog;
                    activeRendererDialog = null;
                    dialogToDismiss?.DismissWithoutAction();
                    game?.CancelRestartOnExit();
                    return;
                }

                if (activeRendererDialog != null && activeRendererDialog.State.Value == osu.Framework.Graphics.Containers.Visibility.Visible)
                {
                    config.Save();
                    return;
                }

                if (dialogOverlay == null)
                {
                    if (game?.RestartAppWhenExited() == true)
                        game.ExitForConfirmedSetting(onAborted: revertRenderer);

                    return;
                }

                bool declined = false;
                ConfirmDialog? dialog = null;

                void declineOnce()
                {
                    if (declined)
                        return;

                    declined = true;
                    if (ReferenceEquals(activeRendererDialog, dialog))
                        activeRendererDialog = null;

                    game?.CancelRestartOnExit();
                    revertRenderer();
                }

                dialog = new ConfirmDialog(GraphicsSettingsStrings.ChangeRendererConfirmation, () =>
                {
                    if (ReferenceEquals(activeRendererDialog, dialog))
                        activeRendererDialog = null;

                    config.Save();

                    if (game != null)
                    {
                        game.RestartAppWhenExited();
                        game.ExitForConfirmedSetting(onAborted: declineOnce);
                    }
                }, declineOnce);

                activeRendererDialog = dialog;
                dialogOverlay.Push(dialog);
            });
        }

        private partial class RendererDropdown : FormEnumDropdown<RendererType>
        {
            private RendererType hostResolvedRenderer;
            private bool automaticRendererInUse;

            [BackgroundDependencyLoader]
            private void load(FrameworkConfigManager config, GameHost host)
            {
                var renderer = config.GetBindable<RendererType>(FrameworkSetting.Renderer);
                automaticRendererInUse = renderer.Value == RendererType.Automatic;
                hostResolvedRenderer = host.ResolvedRenderer;
            }

            protected override LocalisableString GenerateItemText(RendererType item)
            {
                if (item == RendererType.Automatic && automaticRendererInUse)
                    return LocalisableString.Interpolate($"{base.GenerateItemText(item)} ({hostResolvedRenderer.GetDescription()})");

                return base.GenerateItemText(item);
            }
        }
    }
}
