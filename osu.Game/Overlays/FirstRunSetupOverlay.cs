// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Sprites;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Database.LazerShare;
using osu.Game.Localisation;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.Settings.Sections.UserInterface;
using osu.Game.Screens;
using osu.Game.Screens.Menu;

namespace osu.Game.Overlays
{
    [Cached]
    public partial class FirstRunSetupOverlay : WizardOverlay
    {
        /// <summary>
        /// TumThai: goes up by one in a release that adds setup steps. Players who already finished setup are then told once
        /// (<see cref="OsuSetting.SetupVersionSeen"/>), and can open just the new steps.
        /// </summary>
        public const int SETUP_VERSION = 3;

        /// <summary>
        /// TumThai's own steps: the <see cref="SETUP_VERSION"/> that added each, and whether this device gets it.
        /// </summary>
        private (Type Step, int AddedIn, Func<bool> Available)[] tumthaiSteps => new (Type, int, Func<bool>)[]
        {
            (typeof(ScreenDroid), 1, () => ScreenDroid.IsAvailable),
            (typeof(ScreenTheme), 1, () => true),
            (typeof(ScreenResultsStyle), 1, () => true),
            (typeof(ScreenLazerShare), 2, lazerShareAvailable),
            (typeof(ScreenPerformance), 3, () => true),
        };

        [Resolved]
        private LazerShareRunner? lazerShare { get; set; }

        // osu!lazer is on this computer (computers only).
        private bool lazerShareAvailable() => lazerShare?.FindInstall() != null;

        private LegacyImportManager? legacyImportManager;
        private readonly Bindable<int> setupVersionSeen = new Bindable<int>();

        // Showing only the steps an update added (from the one-time notice).
        private bool reviewingNewSteps;

        [Resolved]
        private IPerformFromScreenRunner performer { get; set; } = null!;

        [Resolved]
        private INotificationOverlay notificationOverlay { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private readonly Bindable<bool> showFirstRunSetup = new Bindable<bool>();

        [Resolved]
        private OsuGame? game { get; set; }

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        // TumThai: the theme the game started with. Picking another one in setup applies after a restart, offered at the end.
        private Bindable<InterfaceTheme> theme = null!;
        private InterfaceTheme themeAtStart;
        private Bindable<bool> potatoMode = null!;
        private Bindable<bool> ultraPotatoMode = null!;
        private bool potatoAtStart;
        private bool ultraPotatoAtStart;

        public FirstRunSetupOverlay()
            : base(OverlayColourScheme.Purple)
        {
        }

        [BackgroundDependencyLoader(permitNulls: true)]
        private void load(LegacyImportManager? legacyImportManager)
        {
            this.legacyImportManager = legacyImportManager;
            addAllSteps();

            Header.Title = FirstRunSetupOverlayStrings.FirstRunSetupTitle;
            Header.Description = FirstRunSetupOverlayStrings.FirstRunSetupDescription;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            config.BindWith(OsuSetting.ShowFirstRunSetup, showFirstRunSetup);

            theme = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);
            themeAtStart = theme.Value;
            potatoMode = config.GetBindable<bool>(OsuSetting.PotatoMode);
            ultraPotatoMode = config.GetBindable<bool>(OsuSetting.UltraUltimatePotatoMode);
            potatoAtStart = potatoMode.Value;
            ultraPotatoAtStart = ultraPotatoMode.Value;

            config.BindWith(OsuSetting.SetupVersionSeen, setupVersionSeen);

            if (showFirstRunSetup.Value)
                Show();
            else if (setupVersionSeen.Value < SETUP_VERSION)
                announceNewSteps();
        }

        private void addAllSteps()
        {
            AddStep<ScreenWelcome>();
            AddStep<ScreenUIScale>();
            // TumThai: osu!droid (touch devices only), the theme, and the results screen.
            if (ScreenDroid.IsAvailable)
                AddStep<ScreenDroid>();
            AddStep<ScreenTheme>();
            AddStep<ScreenResultsStyle>();
            AddStep<ScreenPerformance>();
            AddStep<ScreenBeatmaps>();
            // TumThai: share osu!lazer's beatmaps and skins, beside importing osu!stable's.
            if (lazerShareAvailable())
                AddStep<ScreenLazerShare>();
            if (legacyImportManager?.SupportsImportFromStable == true)
                AddStep<ScreenImportFromStable>();
            AddStep<ScreenBehaviour>();
        }

        /// <summary>
        /// TumThai: setup was finished before an update added steps. Say so once; the setup opens only if the player clicks.
        /// </summary>
        private void announceNewSteps()
        {
            int seen = setupVersionSeen.Value;
            var newSteps = tumthaiSteps.Where(s => s.AddedIn > seen && s.Available()).Select(s => s.Step).ToArray();

            // Once, whether or not anything applies to this device (a computer gets no osu!droid step).
            setupVersionSeen.Value = SETUP_VERSION;

            if (newSteps.Length == 0)
                return;

            string names = string.Join(", ", newSteps.Select(t => t.GetLocalisableDescription().ToString()));

            notificationOverlay.Post(new SimpleNotification
            {
                Text = FirstRunSetupOverlayStrings.NewSetupOptions(names),
                Icon = FontAwesome.Solid.Magic,
                Activated = () =>
                {
                    ShowNewSteps(newSteps);
                    return true;
                },
            });
        }

        /// <summary>
        /// Opens setup with only <paramref name="newSteps"/>; afterwards the full setup is back for next time.
        /// </summary>
        public void ShowNewSteps(Type[] newSteps)
        {
            // Setup already part-way through: carry on with it instead.
            if (CurrentStepIndex == null)
            {
                ClearSteps();

                foreach (var step in newSteps)
                    AddStep(step);

                reviewingNewSteps = true;
            }

            Show();
        }

        public override void Show()
        {
            // if we are valid for display, only do so after reaching the main menu.
            performer.PerformFromScreen(screen =>
            {
                // Hides the toolbar for us.
                if (screen is MainMenu menu)
                    menu.ReturnToOsuLogo();

                base.Show();
            }, new[] { typeof(MainMenu) });
        }

        protected override void PopOut()
        {
            base.PopOut();

            if (CurrentStepIndex != null)
            {
                notificationOverlay.Post(new SimpleNotification
                {
                    Text = FirstRunSetupOverlayStrings.ClickToResumeFirstRunSetupAtAnyPoint,
                    Icon = FontAwesome.Solid.Redo,
                    Activated = () =>
                    {
                        Show();
                        return true;
                    },
                });
            }
        }

        protected override void ShowNextStep()
        {
            base.ShowNextStep();

            if (CurrentStepIndex == null)
            {
                showFirstRunSetup.Value = false;
                setupVersionSeen.Value = SETUP_VERSION;

                if (reviewingNewSteps)
                {
                    reviewingNewSteps = false;
                    ClearSteps();
                    addAllSteps();
                }

                // TumThai: a theme or potato mode picked in setup needs one restart. Saying no keeps what the game is running with.
                bool needsRestart = theme.Value != themeAtStart
                                    || potatoMode.Value != potatoAtStart
                                    || ultraPotatoMode.Value != ultraPotatoAtStart;

                if (needsRestart && dialogOverlay != null)
                {
                    InterfaceThemeRestartCoordinator.PromptRestart(game, dialogOverlay, config, () =>
                    {
                        InterfaceThemeRestartCoordinator.SetWithoutPrompt(theme, themeAtStart);
                        Overlays.Settings.PotatoModeRestartCoordinator.SetWithoutPrompt(potatoMode, potatoAtStart, ultraPotatoMode, ultraPotatoAtStart);
                        config.Save();
                    });
                }
            }
        }
    }
}
