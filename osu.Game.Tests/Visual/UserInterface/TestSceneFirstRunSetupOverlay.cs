// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using Moq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.Settings.Sections.Maintenance;
using osu.Game.Rulesets;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Tests.Beatmaps;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneFirstRunSetupOverlay : ScreenTestScene
    {
        private TestFirstRunSetupOverlayScreen screen = null!;
        private FirstRunSetupOverlay overlay => screen.Overlay;

        private readonly Mock<TestPerformerFromScreenRunner> performer = new Mock<TestPerformerFromScreenRunner>();

        private readonly Mock<TestNotificationOverlay> notificationOverlay = new Mock<TestNotificationOverlay>();

        private Notification lastNotification;

        protected OsuConfigManager LocalConfig;

        [Resolved]
        private RulesetStore rulesets { get; set; }

        [BackgroundDependencyLoader]
        private void load()
        {
            Dependencies.Cache(LocalConfig = new OsuConfigManager(LocalStorage));
            Dependencies.CacheAs<IPerformFromScreenRunner>(performer.Object);
            Dependencies.CacheAs<INotificationOverlay>(notificationOverlay.Object);
            Dependencies.CacheAs<BeatmapStore>(new TestBeatmapStore());
        }

        [SetUpSteps]
        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("setup dependencies", () =>
            {
                performer.Reset();
                notificationOverlay.Reset();

                performer.Setup(g => g.PerformFromScreen(It.IsAny<Action<IScreen>>(), It.IsAny<IEnumerable<Type>>()))
                         .Callback((Action<IScreen> action, IEnumerable<Type> _) => action(null));

                notificationOverlay.Setup(n => n.Post(It.IsAny<Notification>()))
                                   .Callback((Notification n) => lastNotification = n);
            });

            AddStep("reset first run", () => LocalConfig.SetValue(OsuSetting.ShowFirstRunSetup, true));

            createScreen();
        }

        [Test]
        public void TestBasic()
        {
            AddAssert("overlay visible", () => overlay.State.Value == Visibility.Visible);
            AddAssert("footer visible", () => ScreenFooter.State.Value == Visibility.Visible);
        }

        [Test]
        public void TestDoesntOpenOnSecondRun()
        {
            AddStep("set first run", () => LocalConfig.SetValue(OsuSetting.ShowFirstRunSetup, true));

            advanceToPersonalise();
            finishSetup();

            AddAssert("first run false", () => !LocalConfig.Get<bool>(OsuSetting.ShowFirstRunSetup));

            AddStep("exit screen", () => Stack.Exit());
            createScreen();

            AddWaitStep("wait some", 5);

            AddAssert("overlay didn't show", () => overlay.State.Value == Visibility.Hidden);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestOverlayRunsToFinish(bool keyboard)
        {
            advanceToPersonalise(keyboard);
            finishSetup(keyboard);
            AddUntilStep("wait for screens removed", () => !overlay.ChildrenOfType<Screen>().Any());

            AddStep("no notifications", () => notificationOverlay.VerifyNoOtherCalls());

            AddStep("display again on demand", () => overlay.Show());

            AddUntilStep("back at start", () => overlay.CurrentScreen is ScreenWelcome);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestBackButton(bool keyboard)
        {
            advanceToPersonalise();

            back(keyboard);
            waitForScreen<ScreenBeatmaps>();
            back(keyboard);
            waitForScreen<ScreenWelcome>();
            back(keyboard);
            AddAssert("overlay dismissed", () => overlay.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestFirstRunIntroductionAndArtwork()
        {
            waitForScreen<ScreenWelcome>();
            AddUntilStep("first-time setup and client explained", () =>
            {
                var labels = overlay.CurrentScreen.ChildrenOfType<IHasText>().Select(t => t.Text.ToString()).ToList();
                return labels.Any(t => t.Contains("FIRST-TIME SETUP", StringComparison.Ordinal))
                       && labels.Any(t => t.Contains("TumThai!Next", StringComparison.Ordinal))
                       && labels.Any(t => t.Contains("osu!lazer", StringComparison.Ordinal));
            });
            AddAssert("first hit circle", () => artwork().ChildrenOfType<SmoothPath>().Any(p => p.Name == "Hit circle 1" && p.DrawHeight > 0));
            AddAssert("pink circle", () => artwork().ChildrenOfType<Box>().Any(b => b.Name == "Hit circle fill" && b.Colour == SetupPalette.Pink));
            AddAssert("approach ring", () => artwork().ChildrenOfType<CircularContainer>().Any(c => c.Name == "Approach ring" && c.BorderThickness > 0));
            checkGreetingHidden();
            next();
            waitForScreen<ScreenBeatmaps>();
            AddAssert("slider strokes centred on track", () =>
            {
                var strokes = artwork().ChildrenOfType<SmoothPath>().Where(p => p.Name == "Slider track").ToList();
                return strokes.Count == 2 && strokes.All(p =>
                    (p.PositionInBoundingBox(p.Vertices[p.Vertices.Count / 2]) - p.DrawSize / 2).Length < 0.01f);
            });
            AddAssert("slider ball", () => artwork().ChildrenOfType<CircularContainer>().Any(c => c.Name == "Slider ball" && c.BorderThickness > 0));
            checkGreetingHidden();
            next();
            waitForScreen<ScreenPersonalise>();
            AddAssert("mixer loaded", () => artwork().ChildrenOfType<Sprite>().Any(s => s.Texture?.Width > 1));
            checkGreetingHidden();
            finishSetup();

            SetupArtwork artwork() => overlay.CurrentScreen.ChildrenOfType<SetupArtwork>().Single();

            void checkGreetingHidden()
            {
                AddAssert("no greeting during setup", () => overlay.ChildrenOfType<IHasText>().All(t => t.Text.ToString() != "Enjoy Somtum!"));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestBackFromGreeting(bool quick)
        {
            if (quick)
            {
                waitForScreen<ScreenWelcome>();
                AddStep("select quick setup", () => ((ScreenWelcome)overlay.CurrentScreen).QuickChoice.TriggerClick());
                next();
                waitForScreen<ScreenBeatmaps>();
            }
            else
                advanceToPersonalise();

            next();
            waitForScreen<ScreenComplete>();
            back();
            if (quick)
                waitForScreen<ScreenBeatmaps>();
            else
                waitForScreen<ScreenPersonalise>();

            finishSetup();
        }

        [Test]
        public void TestQuickSetup()
        {
            waitForScreen<ScreenWelcome>();
            AddStep("seen nothing", () => LocalConfig.SetValue(OsuSetting.SetupVersionSeen, 0));
            AddStep("select quick setup", () => ((ScreenWelcome)overlay.CurrentScreen).QuickChoice.TriggerClick());
            next();
            waitForScreen<ScreenBeatmaps>();
            finishSetup();
            AddAssert("first run false", () => !LocalConfig.Get<bool>(OsuSetting.ShowFirstRunSetup));
            AddAssert("setup version seen", () => LocalConfig.Get<int>(OsuSetting.SetupVersionSeen), () => Is.EqualTo(FirstRunSetupOverlay.SETUP_VERSION));
            AddStep("no notifications", () => notificationOverlay.VerifyNoOtherCalls());

            AddUntilStep("wait for screens removed", () => !overlay.ChildrenOfType<Screen>().Any());
            AddStep("open full setup", () => overlay.Show());
            advanceToPersonalise();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestOptionalDetailsReturnToMainPage(bool useBack)
        {
            waitForScreen<ScreenWelcome>();
            openAndReturn<ScreenUIScale>();
            next();
            waitForScreen<ScreenBeatmaps>();
            next();
            waitForScreen<ScreenPersonalise>();
            openAndReturn<ScreenTheme>();
            finishSetup();

            void openAndReturn<T>() where T : WizardScreen, new()
            {
                WizardScreen original = null;
                AddStep($"open {typeof(T).Name}", () =>
                {
                    original = overlay.CurrentScreen;
                    overlay.OpenDetail<T>();
                });
                waitForScreen<T>();

                if (useBack)
                    back();
                else
                    next();

                AddUntilStep("original page resumed", () => overlay.CurrentScreen == original && overlay.State.Value == Visibility.Visible);
                AddAssert("setup still in progress", () => !overlay.Completed && LocalConfig.Get<bool>(OsuSetting.ShowFirstRunSetup));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestExploreCustomRulesetsSignedOut(bool quick)
        {
            ScreenBeatmaps library = null;
            ScreenCustomRulesets browser = null;
            WorkingBeatmap beatmap = null;
            RulesetInfo ruleset = null;
            string[] files = null;
            APIState previousState = default;

            waitForScreen<ScreenWelcome>();
            AddStep("go offline", () =>
            {
                previousState = API.State.Value;
                ((DummyAPIAccess)API).SetState(APIState.Offline);
            });

            if (quick)
                AddStep("select quick setup", () => ((ScreenWelcome)overlay.CurrentScreen).QuickChoice.TriggerClick());

            next();
            waitForScreen<ScreenBeatmaps>();
            checkProgress();
            AddStep("explore custom rulesets", () =>
            {
                library = (ScreenBeatmaps)overlay.CurrentScreen;
                beatmap = Beatmap.Value;
                ruleset = Ruleset.Value;
                files = rulesetFiles();
                library.ExploreRulesets.TriggerClick();
            });

            waitForScreen<ScreenCustomRulesets>();
            AddStep("find browser", () => browser = (ScreenCustomRulesets)overlay.CurrentScreen);
            AddAssert("catalogue available offline", () => SetupRulesetCatalogue.All.All(entry =>
                browser.ChildrenOfType<ClickableContainer>().Any(row => row.Name == entry.Slug)));
            checkSelection(SetupRulesetCatalogue.All[0]);
            var other = SetupRulesetCatalogue.All[1];
            AddStep("select another ruleset", () => browser.ChildrenOfType<ClickableContainer>().Single(row => row.Name == other.Slug).TriggerClick());
            checkSelection(other);

            if (quick)
                back();
            else
                next();

            AddUntilStep("resume the same library page", () => overlay.CurrentScreen == library);
            checkProgress();
            AddAssert("no beatmap download", () => !library.ChildrenOfType<BundledBeatmapDownloader>().Any());
            AddAssert("no ruleset files added", rulesetFiles, () => Is.EquivalentTo(files));
            AddAssert("song and mode unchanged", () => Beatmap.Value == beatmap && Ruleset.Value == ruleset);
            AddStep("restore connection state", () => ((DummyAPIAccess)API).SetState(previousState));

            if (!quick)
            {
                next();
                waitForScreen<ScreenPersonalise>();
            }

            finishSetup();

            void checkSelection(SetupRulesetInfo entry)
            {
                AddUntilStep($"preview ready for {entry.Name}", () => browser.Selected == entry
                    && browser.ChildrenOfType<SetupRulesetPreview>().Single().SelectedSlug == entry.Slug);
                AddAssert("preview waits for a click", () => !browser.ChildrenOfType<SetupRulesetPreview>().Single().IsPlaying);
                AddAssert("install disabled while signed out", () => !API.IsLoggedIn && !browser.InstallButton.Enabled.Value);
            }

            void checkProgress() => AddAssert("beatmaps step count", () => overlay.CurrentScreen.ChildrenOfType<IHasText>()
                .Any(label => label.Text.ToString() == SetupStrings.Progress(2, quick ? 2 : 3).ToString()));

            string[] rulesetFiles()
            {
                var storage = Dependencies.Get<Storage>();
                return storage.ExistsDirectory("rulesets") ? storage.GetFiles("rulesets").ToArray() : Array.Empty<string>();
            }
        }

        [Test]
        public void TestClickAwayToExit()
        {
            AddStep("click inside content", () =>
            {
                InputManager.MoveMouseTo(overlay.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("overlay not dismissed", () => overlay.State.Value == Visibility.Visible);

            AddStep("click outside content", () =>
            {
                InputManager.MoveMouseTo(new Vector2(overlay.ScreenSpaceDrawQuad.TopLeft.X, overlay.ScreenSpaceDrawQuad.Centre.Y));
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("overlay dismissed", () => overlay.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestFinishingMarksSetupVersionSeen()
        {
            AddStep("seen nothing", () => LocalConfig.SetValue(OsuSetting.SetupVersionSeen, 0));
            advanceToPersonalise();
            finishSetup();
            AddAssert("setup version seen", () => LocalConfig.Get<int>(OsuSetting.SetupVersionSeen), () => Is.EqualTo(FirstRunSetupOverlay.SETUP_VERSION));
            AddStep("no notifications", () => notificationOverlay.VerifyNoOtherCalls());
        }

        [Test]
        public void TestNewStepsAnnouncedOnceToExistingPlayers()
        {
            AddStep("setup finished before the update", () =>
            {
                LocalConfig.SetValue(OsuSetting.ShowFirstRunSetup, false);
                LocalConfig.SetValue(OsuSetting.SetupVersionSeen, 0);
                notificationOverlay.Invocations.Clear();
            });
            AddStep("exit screen", () => Stack.Exit());
            createScreen();

            AddAssert("setup not opened by itself", () => overlay.State.Value, () => Is.EqualTo(Visibility.Hidden));
            AddStep("one notice", () => notificationOverlay.Verify(n => n.Post(It.IsAny<Notification>()), Times.Once));
            AddAssert("notice uses readable names, not class names", () => !lastNotification.Text.ToString().Contains("osu.Game.") && lastNotification.Text.ToString().Contains("Performance"));
            AddAssert("marked seen", () => LocalConfig.Get<int>(OsuSetting.SetupVersionSeen), () => Is.EqualTo(FirstRunSetupOverlay.SETUP_VERSION));

            // Reproduce SettingsOverlay already having a loaded drawable mutating transforms on IdleFrameRateDrop change when setup loads async.
            AddStep("bind loaded drawable to IdleFrameRateDrop", () =>
            {
                var box = new osu.Framework.Graphics.Shapes.Box { Alpha = 0 };
                Add(box);
                LocalConfig.GetBindable<bool>(OsuSetting.IdleFrameRateDrop).BindValueChanged(_ => osu.Framework.Graphics.TransformableExtensions.FadeTo(box, 0, 100));
            });

            AddStep("click the notice", () => lastNotification.Activated?.Invoke());
            AddUntilStep("opens at the first new step", () => overlay.CurrentScreen is ScreenTheme or ScreenDroid);
            AddUntilStep("step through the new steps", () =>
            {
                if (overlay.State.Value == Visibility.Visible && overlay.CurrentScreen?.IsLoaded == true)
                {
                    Assert.That(overlay.CurrentScreen, Is.InstanceOf<ScreenTheme>()
                                                       .Or.InstanceOf<ScreenResultsStyle>()
                                                       .Or.InstanceOf<ScreenPerformance>()
                                                       .Or.InstanceOf<ScreenDroid>()
                                                       .Or.InstanceOf<ScreenLazerShare>());
                    overlay.NextButton.AsNonNull().TriggerClick();
                }

                return overlay.State.Value == Visibility.Hidden;
            });
            AddUntilStep("wait for screens removed", () => !overlay.ChildrenOfType<Screen>().Any());

            AddStep("open setup again", () => overlay.Show());
            AddUntilStep("full setup is back", () => overlay.CurrentScreen is ScreenWelcome);

            AddStep("hide", () => overlay.Hide());
            AddStep("exit screen", () => Stack.Exit());
            AddStep("forget calls", () => notificationOverlay.Invocations.Clear());
            createScreen();
            AddStep("no second notice", () => notificationOverlay.Verify(n => n.Post(It.Is<Notification>(x => x is SimpleNotification && x.Text.ToString().Contains("added setup options"))), Times.Never));
        }

        [Test]
        public void TestResumeViaNotification()
        {
            waitForScreen<ScreenWelcome>();
            next();
            waitForScreen<ScreenBeatmaps>();

            AddStep("hide", () => overlay.Hide());
            AddAssert("overlay hidden", () => overlay.State.Value == Visibility.Hidden);

            AddStep("notification arrived", () => notificationOverlay.Verify(n => n.Post(It.IsAny<Notification>()), Times.Once));

            AddStep("run notification action", () => lastNotification.Activated?.Invoke());

            AddAssert("overlay shown", () => overlay.State.Value == Visibility.Visible);
            AddAssert("is resumed", () => overlay.CurrentScreen is ScreenBeatmaps);
        }

        [Test]
        public void TestSetupWizardUsesTumThaiBranding()
        {
            // Names of other clients, modes and themes are fine (TumThai's theme and results choices name them).
            string[] allowedNames = { "osu!(stable)", "osu!stable", "osu!lazer", "osu!droid", "osu!taiko", "osu!catch", "osu!mania" };

            bool isModeOrImportLabel(IHasText label)
            {
                if (label is not Drawable drawable)
                    return false;

                string text = label.Text.ToString();

                // Text flow splits "lazer-based" inside the description of other clients in the import picker.
                if (text == "lazer-" && drawable.FindClosestParent<LazerShareSettings>() != null)
                    return true;

                // The scale preview stays attached during transitions and displays installed custom mode names.
                return drawable.FindClosestParent<ScreenUIScale>() != null && rulesets.AvailableRulesets.Any(mode => mode.Name == text);
            }

            checkBranding<ScreenWelcome>();
            checkBranding<ScreenUIScale>(detail: true);
            next();
            checkBranding<ScreenBeatmaps>();
            next();
            checkBranding<ScreenPersonalise>();
            checkBranding<ScreenTheme>(detail: true);
            checkBranding<ScreenResultsStyle>(detail: true);
            checkBranding<ScreenPerformance>(detail: true);
            checkBranding<ScreenBehaviour>(detail: true);

            void checkBranding<T>(bool detail = false) where T : WizardScreen, new()
            {
                if (detail)
                    AddStep($"open {typeof(T).Name}", () => overlay.OpenDetail<T>());

                waitForScreen<T>();
                AddAssert($"{typeof(T).Name} has no osu! or lazer text", () =>
                {
                    return overlay.ChildrenOfType<IHasText>()
                                  .Where(t => !isModeOrImportLabel(t))
                                  .Select(t => t.Text.ToString())
                                  // "osu!" as a word on its own: the osu! ruleset's name (the mode menu in the scaled preview) and the classic
                                  // game the osu!stable theme is described by. Text flows hand these out one word at a time.
                                  .Where(s => s.Trim().TrimEnd(',', '.') != "osu!")
                                  .Select(s => allowedNames.Aggregate(s, (text, name) => text.Replace(name, string.Empty, StringComparison.OrdinalIgnoreCase)))
                                  .Where(s => s.Contains("osu!", StringComparison.OrdinalIgnoreCase)
                                              || s.Contains("lazer", StringComparison.OrdinalIgnoreCase))
                                  .ToList();
                }, () => Is.Empty);

                if (detail)
                    next();
            }

            ScreenImportFromStable importScreen = null;
            AddStep("load ScreenImportFromStable directly", () =>
            {
                Add(new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(OverlayColourProvider), new OverlayColourProvider(OverlayColourScheme.Purple)),
                        (typeof(LegacyImportManager), new Mock<LegacyImportManager>().Object),
                    },
                    Child = new ScreenStack(importScreen = new ScreenImportFromStable()),
                });
            });
            AddUntilStep("wait for ScreenImportFromStable", () => importScreen?.IsLoaded == true);
            AddAssert("ScreenImportFromStable names only the source client", () =>
            {
                return importScreen.ChildrenOfType<IHasText>()
                                   .Select(t => t.Text.ToString().Replace("osu!(stable)", string.Empty, StringComparison.OrdinalIgnoreCase))
                                   .Where(s => s.Contains("osu!", StringComparison.OrdinalIgnoreCase)
                                               || s.Contains("lazer", StringComparison.OrdinalIgnoreCase))
                                   .ToList();
            }, () => Is.Empty);
        }

        private void waitForScreen<T>() where T : WizardScreen
        {
            AddUntilStep($"wait for {typeof(T).Name}", () => overlay.State.Value == Visibility.Visible
                                                            && overlay.CurrentScreen is T { IsLoaded: true }
                                                            && overlay.NextButton?.IsLoaded == true);
        }

        private void next(bool keyboard = false)
        {
            if (keyboard)
                AddStep("press enter", () => InputManager.Key(Key.Enter));
            else
                AddStep("press next", () => overlay.NextButton.AsNonNull().TriggerClick());
        }

        private void back(bool keyboard = false)
        {
            if (keyboard)
                AddStep("press escape", () => InputManager.Key(Key.Escape));
            else
                AddStep("press back", () => ScreenFooter.BackButton.TriggerClick());
        }

        private void advanceToPersonalise(bool keyboard = false)
        {
            waitForScreen<ScreenWelcome>();
            next(keyboard);
            waitForScreen<ScreenBeatmaps>();
            next(keyboard);
            waitForScreen<ScreenPersonalise>();
        }

        private void finishSetup(bool keyboard = false)
        {
            AddAssert("settings lead to the greeting", () => overlay.NextButton.AsNonNull().Text.ToString(), () => Is.EqualTo("Continue"));
            next(keyboard);
            waitForScreen<ScreenComplete>();
            AddAssert("Somtum logo loaded", () => ((ScreenComplete)overlay.CurrentScreen).LogoSprite.Texture?.Width > 1);
            AddAssert("no record on greeting", () => !overlay.CurrentScreen.ChildrenOfType<SetupArtwork>().Any());
            AddAssert("Done finishes setup", () => overlay.NextButton.AsNonNull().Text.ToString(), () => Is.EqualTo("Done"));
            AddAssert("setup still in progress", () => !overlay.Completed && LocalConfig.Get<bool>(OsuSetting.ShowFirstRunSetup));
            next(keyboard);
            AddUntilStep("setup complete", () => overlay.Completed && overlay.State.Value == Visibility.Hidden);
        }

        private void createScreen()
        {
            AddStep("push screen", () => LoadScreen(screen = new TestFirstRunSetupOverlayScreen()));
            AddUntilStep("wait until screen is loaded", () => screen.IsLoaded, () => Is.True);
        }

        private partial class TestFirstRunSetupOverlayScreen : OsuScreen
        {
            public FirstRunSetupOverlay Overlay = null!;

            [CanBeNull]
            private IDisposable overlayRegistration;

            [CanBeNull]
            [Resolved]
            private IOverlayManager overlayManager { get; set; }

            [Cached]
            private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

            public TestFirstRunSetupOverlayScreen()
            {
                FooterContent.Value = ScreenFooterContent.Argon();
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                LoadComponent(Overlay = new FirstRunSetupOverlay());
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                overlayRegistration = overlayManager?.RegisterBlockingOverlay(Overlay);
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);
                overlayRegistration?.Dispose();
            }
        }

        // interface mocks break hot reload, mocking this stub implementation instead works around it.
        // see: https://github.com/moq/moq4/issues/1252
        [UsedImplicitly]
        public class TestNotificationOverlay : INotificationOverlay
        {
            public virtual void Post(Notification notification)
            {
            }

            public virtual void Hide()
            {
            }

            public virtual IBindable<int> UnreadCount { get; } = new Bindable<int>();

            public IEnumerable<Notification> AllNotifications => Enumerable.Empty<Notification>();
        }

        // interface mocks break hot reload, mocking this stub implementation instead works around it.
        // see: https://github.com/moq/moq4/issues/1252
        [UsedImplicitly]
        public class TestPerformerFromScreenRunner : IPerformFromScreenRunner
        {
            public virtual void PerformFromScreen(Action<IScreen> action, IEnumerable<Type> validScreens = null)
            {
            }
        }
    }
}
