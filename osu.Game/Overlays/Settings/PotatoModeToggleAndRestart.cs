// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings
{
    /// <summary>
    /// Potato Mode toggle for Settings -> Graphics -> Renderer. Potato Mode is
    /// an extreme-performance preset for weak PCs and phones; it's read once at
    /// startup (see <see cref="osu.Game.Performance.PotatoMode"/>) and
    /// gates heavy-visual subsystems at construction, so flipping it
    /// mid-run would leave a torn mix of cheap and expensive surfaces.
    /// Changing it therefore prompts for a restart.
    /// </summary>
    public partial class PotatoModeToggleAndRestart : Container
    {
        // Resolved optionally because the test-scene host doesn't register
        // OsuGame / IDialogOverlay. In that case the checkbox binds without
        // the restart prompt — the test can flip the setting freely.
        [Resolved(CanBeNull = true)]
        private OsuGame? game { get; set; }

        [Resolved(CanBeNull = true)]
        private IDialogOverlay? dialogOverlay { get; set; }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            var potatoBindable = config.GetBindable<bool>(OsuSetting.PotatoMode);

            InternalChild = new SettingsItemV2(new FormCheckBox
            {
                Caption = "Potato mode (extreme performance)",
                HintText = "For weak PCs and phones. Strips almost all motion and effects: no animated triangles, "
                           + "no beat-synced pulsing anywhere (carousel cards, logo, menu buttons), no "
                           + "logo visualiser, no storyboards, no background blur, no hit lighting, no "
                           + "star fountains, no menu parallax, no seasonal backgrounds, and no live "
                           + "star-rating recalculation while scrolling song select. Fully dims "
                           + "gameplay backgrounds and switches to the legacy audio engine to avoid stutters. "
                           + "Frees up GPU, CPU and memory for max FPS. Your own graphics settings are left untouched. "
                           + "Changing this option restarts the game.",
                Current = potatoBindable,
            })
            {
                Keywords = new[] { @"potato", @"extreme", @"mode", @"performance", @"fps", @"low end", @"weak", @"lag", @"stutter", @"perf", @"quality", @"battery" },
            };

            PotatoModeRestartCoordinator.EnsureRegistered(potatoBindable, game, dialogOverlay, config);
        }
    }

    /// <summary>
    /// Ultra Ultimate Potato Mode toggle for Settings -> Graphics -> Renderer.
    /// Includes all standard Potato Mode visual cuts plus aggressive gameplay,
    /// slider, HUD, memory, and hardware surface scaling optimisations for devices
    /// with 2 GB of RAM and very weak CPUs/GPUs.
    /// </summary>
    public partial class UltraUltimatePotatoModeToggleAndRestart : Container
    {
        [Resolved(CanBeNull = true)]
        private OsuGame? game { get; set; }

        [Resolved(CanBeNull = true)]
        private IDialogOverlay? dialogOverlay { get; set; }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            var ultraBindable = config.GetBindable<bool>(OsuSetting.UltraUltimatePotatoMode);

            InternalChild = new SettingsItemV2(new FormCheckBox
            {
                Caption = "ultra ultimate potato mode turn this on if you have 2gb of ram and a mediatek cpu from 2007",
                HintText = "potato",
                Current = ultraBindable,
            })
            {
                Keywords = new[] { @"ultra", @"ultimate", @"potato", @"2gb", @"ram", @"mediatek", @"2007", @"extreme", @"mode", @"performance", @"fps", @"low end", @"weak", @"lag", @"stutter" },
            };

            PotatoModeRestartCoordinator.EnsureUltraRegistered(ultraBindable, game, dialogOverlay, config);
        }
    }

    /// <summary>
    /// Process-wide one-shot subscription that owns the restart-confirm
    /// flow for <see cref="OsuSetting.PotatoMode"/> and <see cref="OsuSetting.UltraUltimatePotatoMode"/>.
    /// </summary>
    internal static class PotatoModeRestartCoordinator
    {
        private static readonly object register_lock = new object();
        private static WeakReference<Bindable<bool>>? registeredPotato;
        private static WeakReference<Bindable<bool>>? registeredUltra;
        private static bool activePotatoBaseline;
        private static bool activeUltraBaseline;
        private static ConfirmDialog? activeDialog;
        private static bool suppress;

        public static void EnsureRegistered(Bindable<bool> potatoBindable, OsuGame? game, IDialogOverlay? dialogOverlay, OsuConfigManager? config = null)
        {
            if (dialogOverlay == null)
                return;

            lock (register_lock)
            {
                if (registeredPotato != null && registeredPotato.TryGetTarget(out var existing) && ReferenceEquals(existing, potatoBindable))
                    return;

                registeredPotato = new WeakReference<Bindable<bool>>(potatoBindable);
                activePotatoBaseline = potatoBindable.Value;

                potatoBindable.BindValueChanged(change =>
                {
                    if (suppress || change.NewValue == change.OldValue)
                        return;

                    PromptIfRestartNeeded(game, dialogOverlay, config, ultraRequested: false);
                });
            }
        }

        public static void EnsureUltraRegistered(Bindable<bool> ultraBindable, OsuGame? game, IDialogOverlay? dialogOverlay, OsuConfigManager? config = null)
        {
            if (dialogOverlay == null)
                return;

            lock (register_lock)
            {
                if (registeredUltra != null && registeredUltra.TryGetTarget(out var existing) && ReferenceEquals(existing, ultraBindable))
                    return;

                registeredUltra = new WeakReference<Bindable<bool>>(ultraBindable);
                activeUltraBaseline = ultraBindable.Value;

                ultraBindable.BindValueChanged(change =>
                {
                    if (suppress || change.NewValue == change.OldValue)
                        return;

                    PromptIfRestartNeeded(game, dialogOverlay, config, ultraRequested: true);
                });
            }
        }

        public static void SetWithoutPrompt(Bindable<bool>? potatoBindable, bool potatoValue, Bindable<bool>? ultraBindable, bool ultraValue)
        {
            suppress = true;

            try
            {
                if (potatoBindable != null)
                    potatoBindable.Value = potatoValue;

                if (ultraBindable != null)
                    ultraBindable.Value = ultraValue;
            }
            finally
            {
                suppress = false;
            }
        }

        public static void PromptIfRestartNeeded(OsuGame? game, IDialogOverlay? dialogOverlay, OsuConfigManager? config, bool ultraRequested, Action? onDeclined = null)
        {
            if (dialogOverlay == null)
                return;

            Bindable<bool>? potatoBindable = null;
            Bindable<bool>? ultraBindable = null;
            registeredPotato?.TryGetTarget(out potatoBindable);
            registeredUltra?.TryGetTarget(out ultraBindable);

            bool potatoChanged = potatoBindable != null && potatoBindable.Value != activePotatoBaseline;
            bool ultraChanged = ultraBindable != null && ultraBindable.Value != activeUltraBaseline;

            if (!potatoChanged && !ultraChanged)
            {
                var dialogToDismiss = activeDialog;
                activeDialog = null;
                dialogToDismiss?.DismissWithoutAction();
                game?.CancelRestartOnExit();
                config?.Save();
                return;
            }

            if (activeDialog != null && activeDialog.State.Value == Visibility.Visible)
            {
                config?.Save();
                return;
            }

            config?.Save();
            bool reopens = game?.RestartAppWhenExited() == true;
            bool declined = false;
            ConfirmDialog? dialog = null;

            void declineOnce()
            {
                if (declined)
                    return;

                declined = true;
                if (ReferenceEquals(activeDialog, dialog))
                    activeDialog = null;

                game?.CancelRestartOnExit();
                SetWithoutPrompt(potatoBindable, activePotatoBaseline, ultraBindable, activeUltraBaseline);
                onDeclined?.Invoke();
                config?.Save();
            }

            string message = (ultraChanged || ultraRequested)
                ? (reopens
                    ? "Ultra ultimate potato mode reconfigures gameplay rendering, memory, and audio, so the game needs to restart. Restart now?"
                    : "Ultra ultimate potato mode reconfigures gameplay rendering, memory, and audio, so the game needs to restart. It will close now, please open it again.")
                : (reopens
                    ? "Potato mode changes a lot of visuals, so the game needs to restart. Restart now?"
                    : "Potato mode changes a lot of visuals, so the game needs to restart. It will close now, please open it again.");

            dialog = new ConfirmDialog(
                message,
                () =>
                {
                    if (ReferenceEquals(activeDialog, dialog))
                        activeDialog = null;

                    config?.Save();

                    if (game != null)
                        game.ExitForConfirmedSetting(onAborted: declineOnce);
                },
                declineOnce);

            activeDialog = dialog;
            dialogOverlay.Push(dialog);
        }
    }
}
