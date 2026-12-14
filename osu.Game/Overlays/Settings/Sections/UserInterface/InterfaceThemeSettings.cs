// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.UserInterface
{
    public partial class InterfaceThemeSettings : SettingsSubsection
    {
        protected override LocalisableString Header => UserInterfaceStrings.InterfaceThemeHeader;

        [Resolved(CanBeNull = true)]
        private OsuGame? game { get; set; }

        [Resolved(CanBeNull = true)]
        private IDialogOverlay? dialogOverlay { get; set; }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            // TumThai!Next: the osu!droid theme is gone; a setting still saying so is osu!stable.
            InterfaceTheme[] items = Enum.GetValues<InterfaceTheme>().Where(t => t != InterfaceTheme.OsuDroid).ToArray();

            var themeBindable = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);
            if (themeBindable.Value == InterfaceTheme.OsuDroid)
                themeBindable.Value = InterfaceTheme.OsuStable;

            Children = new Drawable[]
            {
                new SettingsItemV2(new FormEnumDropdown<InterfaceTheme>
                {
                    Caption = UserInterfaceStrings.InterfaceThemeHeader,
                    HintText = UserInterfaceStrings.InterfaceThemeDescription,
                    Items = items,
                    Current = themeBindable,
                })
                {
                    Keywords = new[] { "theme", "interface", "ui", "stable", "skin" },
                },
            };

            InterfaceThemeRestartCoordinator.EnsureRegistered(themeBindable, game, dialogOverlay, config);
        }
    }

    /// <summary>
    /// Prompts the user to restart/reload the game when <see cref="OsuSetting.InterfaceTheme"/> is changed
    /// so that all screens, overlays, and skin caches initialize cleanly under the selected theme without overlap.
    /// </summary>
    internal static class InterfaceThemeRestartCoordinator
    {
        private static readonly object register_lock = new object();
        private static WeakReference<Bindable<InterfaceTheme>>? registeredBindable;
        private static InterfaceTheme activeTheme;
        private static ConfirmDialog? activeDialog;
        private static bool suppress;

        public static void EnsureRegistered(Bindable<InterfaceTheme> themeBindable, OsuGame? game, IDialogOverlay? dialogOverlay, OsuConfigManager config)
        {
            if (dialogOverlay == null)
                return;

            lock (register_lock)
            {
                if (registeredBindable != null && registeredBindable.TryGetTarget(out var existing) && ReferenceEquals(existing, themeBindable))
                    return;

                registeredBindable = new WeakReference<Bindable<InterfaceTheme>>(themeBindable);
                activeTheme = themeBindable.Value;
                activeDialog = null;

                themeBindable.BindValueChanged(change =>
                {
                    if (suppress || change.NewValue == change.OldValue)
                        return;

                    // If the user clicked back to the theme the running client booted with, cancel any pending restart dialog cleanly.
                    if (change.NewValue == activeTheme)
                    {
                        var dialogToDismiss = activeDialog;
                        activeDialog = null;
                        dialogToDismiss?.DismissWithoutAction();
                        game?.CancelRestartOnExit();
                        config.Save();
                        return;
                    }

                    // If a restart dialog is already queued or open, coalesce extra clicks so activeTheme isn't overwritten.
                    if (activeDialog != null && activeDialog.State.Value == osu.Framework.Graphics.Containers.Visibility.Visible)
                    {
                        config.Save();
                        return;
                    }

                    activeDialog = PromptRestart(game, dialogOverlay, config, () =>
                    {
                        SetWithoutPrompt(themeBindable, activeTheme);
                        config.Save();
                    });
                });
            }
        }

        /// <summary>
        /// Sets the theme without asking for a restart now (first-run setup asks once, when it finishes).
        /// </summary>
        public static void SetWithoutPrompt(Bindable<InterfaceTheme> themeBindable, InterfaceTheme theme)
        {
            suppress = true;

            try
            {
                themeBindable.Value = theme;
            }
            finally
            {
                suppress = false;
            }
        }

        /// <summary>
        /// Asks to restart (or close, where the game can't reopen itself) so a changed theme applies everywhere.
        /// <paramref name="onDecline"/> runs if the player says no or if an exit blocker cancels the restart.
        /// </summary>
        public static ConfirmDialog PromptRestart(OsuGame? game, IDialogOverlay dialogOverlay, OsuConfigManager config, Action onDecline)
        {
            config.Save();

            // Where the game can't open itself again (a local build, or Linux outside the AppImage), say so up front.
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
                onDecline();
            }

            dialog = new ConfirmDialog(
                reopens
                    ? "Switching the interface theme requires restarting the game so all screens and skin caches reload cleanly without overlap. Restart now?"
                    : "Switching the interface theme requires restarting the game so all screens and skin caches reload cleanly without overlap. TumThai will close: open it again afterwards. Close now?",
                () =>
                {
                    if (ReferenceEquals(activeDialog, dialog))
                        activeDialog = null;

                    config.Save();

                    if (game != null)
                        game.ExitForConfirmedSetting(onAborted: declineOnce);
                },
                declineOnce);

            dialogOverlay.Push(dialog);
            return dialog;
        }
    }
}
