// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Diagnostics;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Input.Bindings;
using osu.Game.IO;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.Matchmaking;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Overlays.Volume;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Edit;
using osu.Game.Screens.OnlinePlay.DailyChallenge;
using osu.Game.Screens.OnlinePlay.Matchmaking.Intro;
using osu.Game.Screens.OnlinePlay.Multiplayer;
using osu.Game.Screens.OnlinePlay.Playlists;
using osu.Game.Screens.Select;
using osu.Game.Seasonal;
using osu.Game.Updater;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Menu
{
    public partial class MainMenu : OsuScreen, IHandlePresentBeatmap, IKeyBindingHandler<GlobalAction>, ISamplePlaybackDisabler
    {
        public const float FADE_IN_DURATION = 300;

        public const float FADE_OUT_DURATION = 400;

        public override bool HideOverlaysOnEnter => Buttons == null || Buttons.State == ButtonSystemState.Initial;

        public override bool AllowUserExit => false;

        public override bool AllowExternalScreenChange => true;

        public override bool? AllowGlobalTrackControl => true;

        private MenuSideFlashes sideFlashes;

        protected ButtonSystem Buttons;

        [Resolved]
        private GameHost host { get; set; }

        [Resolved]
        private INotificationOverlay notifications { get; set; }

        [Resolved]
        private MusicController musicController { get; set; }

        [Resolved]
        private IAPIProvider api { get; set; }

        [Resolved]
        private Storage storage { get; set; }

        [Resolved(canBeNull: true)]
        private LoginOverlay login { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay dialogOverlay { get; set; }

        // used to stop kiai fountain samples when navigating to other screens
        IBindable<bool> ISamplePlaybackDisabler.SamplePlaybackDisabled => samplePlaybackDisabled;
        private readonly Bindable<bool> samplePlaybackDisabled = new Bindable<bool>();

        protected override BackgroundScreen CreateBackground() => new BackgroundScreenDefault();

        protected override bool PlayExitSound => false;

        private Bindable<double> holdDelay;
        private Bindable<bool> loginDisplayed;
        private Bindable<bool> showMobileDisclaimer;
        private Bindable<bool> festiveTheming;

        private HoldToExitGameOverlay holdToExitGameOverlay;

        private bool exitConfirmedViaDialog;
        private bool exitConfirmedViaHoldOrClick;

        private ParallaxContainer buttonsContainer;
        private SongTicker songTicker;
        private Container logoTarget;
        private OnlineMenuBanner onlineMenuBanner;
        private MenuTipDisplay menuTipDisplay;
        private FillFlowContainer bottomElementsFlow;
        private SupporterDisplay supporterDisplay;
        private StableMainMenuContent stableMenuContent;
        private Drawable stableButtonsProxy;
        private Bindable<InterfaceTheme> interfaceTheme;

        private Sample reappearSampleSwoosh;

        [Resolved(canBeNull: true)]
        private SkinEditorOverlay skinEditor { get; set; }

        [CanBeNull]
        private IDisposable logoProxy;

        [Resolved(canBeNull: true)]
        [CanBeNull]
        private UpdateManager updateManager { get; set; }

        private Bindable<ReleaseStream> releaseStream;

        [BackgroundDependencyLoader(true)]
        private void load(BeatmapListingOverlay beatmapListing, SettingsOverlay settings, OsuConfigManager config, SessionStatics statics, AudioManager audio)
        {
            holdDelay = config.GetBindable<double>(OsuSetting.UIHoldActivationDelay);
            loginDisplayed = statics.GetBindable<bool>(Static.LoginOverlayDisplayed);
            showMobileDisclaimer = config.GetBindable<bool>(OsuSetting.ShowMobileDisclaimer);
            releaseStream = config.GetBindable<ReleaseStream>(OsuSetting.ReleaseStream);
            interfaceTheme = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);
            festiveTheming = config.GetBindable<bool>(OsuSetting.FestiveTheming);

            if (host.CanExit)
            {
                AddInternal(holdToExitGameOverlay = new HoldToExitGameOverlay
                {
                    Action = () =>
                    {
                        exitConfirmedViaHoldOrClick = holdDelay.Value > 0;
                        this.Exit();
                    }
                });
            }

            AddRangeInternal(new[]
            {
                new ScrollAdjustsVolume(),
                buttonsContainer = new ParallaxContainer
                {
                    ParallaxAmount = 0.01f,
                    Children = new Drawable[]
                    {
                        Buttons = new ButtonSystem
                        {
                            OnEditBeatmap = () =>
                            {
                                Beatmap.SetDefault();
                                this.Push(new EditorLoader());
                            },
                            OnEditSkin = () =>
                            {
                                skinEditor?.Show();
                            },
                            OnSolo = loadSongSelect,
                            OnMultiplayer = () => this.Push(new Multiplayer()),
                            OnQuickPlay = loadQuickPlay,
                            OnRankedPlay = loadRankedPlay,
                            OnPlaylists = () => this.Push(new Playlists()),
                            OnDailyChallenge = room =>
                            {
                                if (statics.Get<bool>(Static.DailyChallengeIntroPlayed))
                                    this.Push(new DailyChallenge(room));
                                else
                                    this.Push(new DailyChallengeIntro(room));
                            },
                            OnExit = e =>
                            {
                                exitConfirmedViaHoldOrClick = e is MouseEvent;
                                this.Exit();
                            }
                        }
                    }
                },
                stableButtonsProxy = (stableMenuContent = new StableMainMenuContent(Buttons)
                {
                    Alpha = 0,
                }).CreateButtonsProxy(),
                logoTarget = new Container { RelativeSizeAxes = Axes.Both, },
                songTicker = new SongTicker
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Margin = new MarginPadding { Right = 15, Top = 5 },
                    Depth = -1,
                },
                stableMenuContent,
                bottomElementsFlow = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Depth = -1,
                    Spacing = new Vector2(5),
                    Children = new Drawable[]
                    {
                        menuTipDisplay = new MenuTipDisplay
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                        },
                        onlineMenuBanner = new OnlineMenuBanner
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                        }
                    }
                },
                supporterDisplay = new SupporterDisplay
                {
                    Margin = new MarginPadding(5),
                    Depth = -1,
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                },
                holdToExitGameOverlay?.CreateProxy() ?? Empty()
            });

            Buttons.OnSettings = () => settings?.ToggleVisibility();
            Buttons.OnBeatmapListing = () => beatmapListing?.ToggleVisibility();

            reappearSampleSwoosh = audio.Samples.Get(@"Menu/reappear-swoosh");
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            GetContainingInputManager();

            Buttons.StateChanged += _ => updateState();

            festiveTheming.BindValueChanged(theming => Scheduler.AddOnce(() =>
            {
                updateState();

                // Necessary elements will be reinitialised, so begin by clearing the slate.
                foreach (var d in InternalChildren)
                {
                    switch (d)
                    {
                        // For now, this is too much alongside the seasonal lighting.
                        case KiaiMenuFountains:
                        case MainMenuSeasonalLighting:
                        case MenuSideFlashes:
                            d.FadeOut(PotatoMode.UltraActive ? 0 : 500).Expire();
                            break;
                    }
                }

                if (SeasonalUIConfig.Enabled && theming.NewValue)
                {
                    if (!PotatoMode.Active)
                        AddInternal(new MainMenuSeasonalLighting { Depth = float.MaxValue });
                    AddInternal(sideFlashes = new SeasonalMenuSideFlashes { Depth = 1 });
                }
                else
                {
                    AddInternal(new KiaiMenuFountains { Depth = 1 });
                    AddInternal(sideFlashes = new MenuSideFlashes { Depth = 1 });
                }
            }), true);

            interfaceTheme.BindValueChanged(t =>
            {
                bool isStable = t.NewValue.IsThemed();
                stableMenuContent.Alpha = isStable ? 1 : 0;
                // SongTicker and SupporterDisplay run their own FadeIn transforms, so Alpha = 0 alone doesn't keep them hidden.
                songTicker.Suppressed = isStable;
                supporterDisplay.Suppressed = isStable;
                if (!isStable)
                    supporterDisplay.Alpha = 1;
                bottomElementsFlow.Alpha = isStable ? 0 : 1;
            }, true);

            void updateState()
            {
                float baseDim = festiveTheming.Value && SeasonalUIConfig.Enabled ? 0.84f : 1;
                double fadeDuration = PotatoMode.UltraActive ? 0 : 500;

                switch (Buttons.State)
                {
                    case ButtonSystemState.Initial:
                    case ButtonSystemState.Exit:
                        ApplyToBackground(b => b.FadeColour(OsuColour.Gray(baseDim), fadeDuration, Easing.OutSine));
                        onlineMenuBanner.State.Value = Visibility.Hidden;
                        break;

                    default:
                        ApplyToBackground(b => b.FadeColour(OsuColour.Gray(baseDim * 0.8f), fadeDuration, Easing.OutSine));
                        onlineMenuBanner.State.Value = Visibility.Visible;
                        break;
                }
            }
        }

        public void ReturnToOsuLogo() => Buttons.State = ButtonSystemState.Initial;

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            Buttons.FadeInFromZero(PotatoMode.UltraActive ? 0 : 500);

            if (e.Last is IntroScreen && musicController.TrackLoaded)
            {
                var track = musicController.CurrentTrack;

                // presume the track is the current beatmap's track. not sure how correct this assumption is but it has worked until now.
                if (!track.IsRunning)
                {
                    Beatmap.Value.PrepareTrackForPreview(false);
                    track.Restart();
                }
            }

            if (storage is OsuStorage osuStorage && osuStorage.Error != OsuStorageError.None)
                dialogOverlay?.Push(new StorageErrorDialog(osuStorage, osuStorage.Error));

            // TumThai!Next: every start, right after the intro, say it isn't guaranteed to be stable. Where the game
            // switches streams itself (not started by the launcher or a package), it can go back to TumThai from here.
            if (e.Last is IntroScreen)
            {
                Action goBack = updateManager?.FixedReleaseStream == null && releaseStream.Value == ReleaseStream.Tachyon
                    ? () => releaseStream.Value = ReleaseStream.Lazer
                    : null;
                Scheduler.AddDelayed(() => dialogOverlay?.Push(new NextWarningDialog(goBack)), 500);
            }
        }

        [CanBeNull]
        private ScheduledDelegate mobileDisclaimerSchedule;

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            Buttons.SetOsuLogo(logo);

            double logoFade = PotatoMode.UltraActive ? 0 : 100;
            logo.FadeColour(Color4.White, logoFade, Easing.OutQuint);
            logo.FadeIn(logoFade, Easing.OutQuint);

            logoProxy = logo.ProxyToContainer(logoTarget);

            if (resuming)
            {
                Buttons.State = ButtonSystemState.TopLevel;

                double fadeIn = PotatoMode.UltraActive ? 0 : FADE_IN_DURATION;
                this.FadeIn(fadeIn, Easing.OutQuint);
                buttonsContainer.MoveTo(new Vector2(0, 0), fadeIn, Easing.OutQuint);

                if (!PotatoMode.UltraActive)
                    sideFlashes?.Delay(FADE_IN_DURATION).FadeIn(64, Easing.InQuint);
            }
            else
            {
                // copy out old action to avoid accidentally capturing logo.Action in closure, causing a self-reference loop.
                var previousAction = logo.Action;

                // we want to hook into logo.Action to display certain overlays, but also preserve the return value of the old action.
                // therefore pass the old action to displayLogin, so that it can return that value.
                // this ensures that the OsuLogo sample does not play when it is not desired.
                logo.Action = () => onLogoClick(previousAction);
            }
        }

        private bool onLogoClick(Func<bool> originalAction)
        {
            if (showMobileDisclaimer.Value)
            {
                mobileDisclaimerSchedule?.Cancel();
                mobileDisclaimerSchedule = Scheduler.AddDelayed(() =>
                {
                    dialogOverlay.Push(new MobileDisclaimerDialog(() =>
                    {
                        showMobileDisclaimer.Value = false;
                        displayLoginIfApplicable();
                    }));
                }, 500);
            }
            else
                displayLoginIfApplicable();

            return originalAction.Invoke();
        }

        private void displayLoginIfApplicable()
        {
            if (loginDisplayed.Value) return;

            if (!api.IsLoggedIn || api.State.Value == APIState.RequiresSecondFactorAuth)
            {
                Scheduler.AddDelayed(() => login?.Show(), 500);
                loginDisplayed.Value = true;
            }
        }

        protected override void LogoSuspending(OsuLogo logo)
        {
            double duration = PotatoMode.UltraActive ? 0 : 300;
            var seq = logo.FadeOut(duration, Easing.InSine)
                          .ScaleTo(0.2f, duration, Easing.InSine);

            logoProxy?.Dispose();
            logoProxy = null;

            seq.OnComplete(_ => Buttons.SetOsuLogo(null));
            seq.OnAbort(_ => Buttons.SetOsuLogo(null));
        }

        protected override void LogoExiting(OsuLogo logo)
        {
            base.LogoExiting(logo);

            logoProxy?.Dispose();
            logoProxy = null;
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            base.OnSuspending(e);

            Buttons.State = ButtonSystemState.EnteringMode;

            double fadeOut = PotatoMode.UltraActive ? 0 : FADE_OUT_DURATION;
            this.FadeOut(fadeOut, Easing.InSine);
            buttonsContainer.MoveTo(new Vector2(-800, 0), fadeOut, Easing.InSine);

            sideFlashes?.FadeOut(PotatoMode.UltraActive ? 0 : 64, Easing.OutQuint);

            bottomElementsFlow
                .ScaleTo(0.9f, PotatoMode.UltraActive ? 0 : 1000, Easing.OutQuint)
                .FadeOut(PotatoMode.UltraActive ? 0 : 500, Easing.OutQuint);

            supporterDisplay
                .FadeOut(PotatoMode.UltraActive ? 0 : 500, Easing.OutQuint);

            samplePlaybackDisabled.Value = true;
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);

            // Ensures any playing `ButtonSystem` samples are stopped when returning to MainMenu (as to not overlap with the 'back' sample)
            Buttons.StopSamplePlayback();
            reappearSampleSwoosh?.Play();

            ApplyToBackground(b => (b as BackgroundScreenDefault)?.Next());

            musicController.EnsurePlayingSomething();

            // Cycle tip on resuming
            if (!interfaceTheme.Value.IsThemed())
            {
                menuTipDisplay.ShowNextTip();

                bottomElementsFlow
                    .ScaleTo(1, PotatoMode.UltraActive ? 0 : 1000, Easing.OutQuint)
                    .FadeIn(PotatoMode.UltraActive ? 0 : 1000, Easing.OutQuint);
            }

            samplePlaybackDisabled.Value = false;
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            bool requiresConfirmation =
                // we need to have a dialog overlay to confirm in the first place.
                dialogOverlay != null
                // if the dialog has already displayed and been accepted by the user, we are good.
                && !exitConfirmedViaDialog
                // Only require confirmation if there is either an ongoing operation or the user exited via a non-hold escape press.
                && (notifications?.HasOngoingOperations == true || !exitConfirmedViaHoldOrClick);

            if (requiresConfirmation)
            {
                if (dialogOverlay.CurrentDialog is ConfirmExitDialog exitDialog)
                {
                    if (exitDialog.Buttons.OfType<PopupDialogOkButton>().FirstOrDefault() != null)
                        exitDialog.PerformOkAction();
                    else
                        exitDialog.Flash();
                }
                else
                {
                    dialogOverlay.Push(new ConfirmExitDialog(() =>
                    {
                        exitConfirmedViaDialog = true;
                        if (this.IsCurrentScreen())
                            this.Exit();
                    }, () =>
                    {
                        holdToExitGameOverlay?.Abort();
                        Game?.CancelRestartOnExit();
                    }));
                }

                return true;
            }

            Buttons.State = ButtonSystemState.Exit;
            OverlayActivationMode.Value = OverlayActivation.Disabled;

            songTicker.Hide();

            this.FadeOut(3000);

            bottomElementsFlow
                .FadeOut(500, Easing.OutQuint);

            supporterDisplay
                .FadeOut(500, Easing.OutQuint);

            stableMenuContent
                .FadeOut(500, Easing.OutQuint);

            stableButtonsProxy
                .FadeOut(500, Easing.OutQuint);

            return base.OnExiting(e);
        }

        internal void ExitFromConfirmedSetting(Action onCommitBeforeExit = null, Action onAborted = null)
        {
            if (dialogOverlay != null && notifications?.HasOngoingOperations == true && !exitConfirmedViaDialog)
            {
                dialogOverlay.Push(new ConfirmExitDialog(() =>
                {
                    exitConfirmedViaDialog = true;
                    onCommitBeforeExit?.Invoke();
                    if (this.IsCurrentScreen())
                        this.Exit();
                }, () =>
                {
                    holdToExitGameOverlay?.Abort();
                    Game?.CancelRestartOnExit();
                    onAborted?.Invoke();
                }));
                return;
            }

            exitConfirmedViaDialog = true;
            onCommitBeforeExit?.Invoke();
            if (this.IsCurrentScreen())
                this.Exit();
        }

        public void PresentBeatmap(WorkingBeatmap beatmap, RulesetInfo ruleset)
        {
            Logger.Log($"{nameof(MainMenu)} completing {nameof(PresentBeatmap)} with beatmap {beatmap} ruleset {ruleset}");

            Beatmap.Value = beatmap;
            Ruleset.Value = ruleset;

            Schedule(loadSongSelect);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat)
                return false;

            switch (e.Action)
            {
                case GlobalAction.Back:
                    // In the case of a host being able to exit, the back action is handled by ExitConfirmOverlay.
                    Debug.Assert(!host.CanExit);

                    return host.SuspendToBackground();
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private void loadSongSelect() => this.Push(new SoloSongSelect());

        private void loadQuickPlay() => this.Push(new ScreenIntro(MatchmakingPoolType.QuickPlay));

        private void loadRankedPlay() => this.Push(new ScreenIntro(MatchmakingPoolType.RankedPlay));

        /// <summary>TumThai!Next: it isn't guaranteed to be stable (its rendering is changed, partly experimental).</summary>
        internal partial class NextWarningDialog : PopupDialog
        {
            public NextWarningDialog([CanBeNull] Action goBackToTumThai)
            {
                HeaderText = ButtonSystemStrings.NextWarningHeader;
                BodyText = ButtonSystemStrings.NextWarningBody;

                Icon = FontAwesome.Solid.ExclamationTriangle;

                var buttons = new System.Collections.Generic.List<PopupDialogButton>
                {
                    new PopupDialogOkButton { Text = ButtonSystemStrings.NextWarningOkButton },
                };

                if (goBackToTumThai != null)
                    buttons.Add(new PopupDialogCancelButton { Text = ButtonSystemStrings.NextWarningBackButton, Action = goBackToTumThai });

                Buttons = buttons;
            }
        }

        private partial class MobileDisclaimerDialog : PopupDialog
        {
            public MobileDisclaimerDialog(Action confirmed)
            {
                HeaderText = ButtonSystemStrings.MobileDisclaimerHeader;
                BodyText = ButtonSystemStrings.MobileDisclaimerBody;

                Icon = FontAwesome.Solid.SmileBeam;

                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogOkButton
                    {
                        Text = ButtonSystemStrings.MobileDisclaimerOkButton,
                        Action = confirmed,
                    },
                };
            }
        }
    }
}
