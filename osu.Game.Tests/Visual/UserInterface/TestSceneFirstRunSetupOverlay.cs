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
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Notifications;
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

            AddUntilStep("step through", () =>
            {
                if (overlay.CurrentScreen?.IsLoaded != false) overlay.NextButton.AsNonNull().TriggerClick();
                return overlay.State.Value == Visibility.Hidden;
            });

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
            AddUntilStep("step through", () =>
            {
                if (overlay.CurrentScreen?.IsLoaded != false)
                {
                    if (keyboard)
                        InputManager.Key(Key.Enter);
                    else
                        overlay.NextButton.AsNonNull().TriggerClick();
                }

                return overlay.State.Value == Visibility.Hidden;
            });

            AddUntilStep("wait for screens removed", () => !overlay.ChildrenOfType<Screen>().Any());

            AddStep("no notifications", () => notificationOverlay.VerifyNoOtherCalls());

            AddStep("display again on demand", () => overlay.Show());

            AddUntilStep("back at start", () => overlay.CurrentScreen is ScreenWelcome);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestBackButton(bool keyboard)
        {
            AddUntilStep("step to last", () =>
            {
                var nextButton = overlay.NextButton.AsNonNull();

                if (overlay.CurrentScreen?.IsLoaded != false)
                    nextButton.TriggerClick();

                return nextButton.Text == CommonStrings.Finish;
            });

            AddUntilStep("step back to start", () =>
            {
                if (overlay.CurrentScreen?.IsLoaded != false && !(overlay.CurrentScreen is ScreenWelcome))
                {
                    if (keyboard)
                        InputManager.Key(Key.Escape);
                    else
                        ScreenFooter.BackButton.TriggerClick();
                }

                return overlay.CurrentScreen is ScreenWelcome;
            });

            AddAssert("overlay not dismissed", () => overlay.State.Value == Visibility.Visible);

            if (keyboard)
            {
                AddStep("exit via keyboard", () => InputManager.Key(Key.Escape));
                AddAssert("overlay dismissed", () => overlay.State.Value == Visibility.Hidden);
            }
            else
            {
                AddStep("press back button", () => ScreenFooter.BackButton.TriggerClick());
                AddAssert("overlay dismissed", () => overlay.State.Value == Visibility.Hidden);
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
            AddUntilStep("step through", () =>
            {
                if (overlay.CurrentScreen?.IsLoaded != false)
                    overlay.NextButton.AsNonNull().TriggerClick();
                return overlay.State.Value == Visibility.Hidden;
            });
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
                if (overlay.State.Value == Visibility.Visible && overlay.CurrentScreen?.IsLoaded != false)
                {
                    Assert.That(overlay.CurrentScreen, Is.Null.Or.InstanceOf<ScreenTheme>().Or.InstanceOf<ScreenResultsStyle>().Or.InstanceOf<ScreenPerformance>().Or.InstanceOf<ScreenDroid>());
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
            AddStep("step to next", () => overlay.NextButton.AsNonNull().TriggerClick());

            AddAssert("is at known screen", () => overlay.CurrentScreen is ScreenUIScale);

            AddStep("hide", () => overlay.Hide());
            AddAssert("overlay hidden", () => overlay.State.Value == Visibility.Hidden);

            AddStep("notification arrived", () => notificationOverlay.Verify(n => n.Post(It.IsAny<Notification>()), Times.Once));

            AddStep("run notification action", () => lastNotification.Activated?.Invoke());

            AddAssert("overlay shown", () => overlay.State.Value == Visibility.Visible);
            AddAssert("is resumed", () => overlay.CurrentScreen is ScreenUIScale);
        }

        [Test]
        public void TestSetupWizardUsesTumThaiBranding()
        {
            Type[] expectedScreens =
            {
                typeof(ScreenWelcome),
                typeof(ScreenUIScale),
                typeof(ScreenTheme),
                typeof(ScreenResultsStyle),
                typeof(ScreenPerformance),
                typeof(ScreenBeatmaps),
                typeof(ScreenBehaviour),
            };

            // Names of other clients, modes and themes are fine (TumThai's theme and results choices name them).
            string[] allowedNames = { "osu!(stable)", "osu!stable", "osu!lazer", "osu!droid", "osu!taiko", "osu!catch", "osu!mania" };

            for (int i = 0; i < expectedScreens.Length; i++)
            {
                Type expected = expectedScreens[i];
                AddUntilStep($"wait for {expected.Name}", () => overlay.CurrentScreen?.GetType() == expected && overlay.CurrentScreen.IsLoaded);
                AddAssert($"{expected.Name} has no osu! or lazer text", () =>
                {
                    return overlay.ChildrenOfType<IHasText>()
                                  .Select(t => t.Text.ToString())
                                  // "osu!" as a word on its own: the osu! ruleset's name (the mode menu in the scaled preview) and the classic
                                  // game the osu!stable theme is described by. Text flows hand these out one word at a time.
                                  .Where(s => s.Trim().TrimEnd(',', '.') != "osu!")
                                  .Select(s => allowedNames.Aggregate(s, (text, name) => text.Replace(name, string.Empty, StringComparison.OrdinalIgnoreCase)))
                                  .Where(s => s.Contains("osu!", StringComparison.OrdinalIgnoreCase)
                                              || s.Contains("lazer", StringComparison.OrdinalIgnoreCase))
                                  .ToList();
                }, () => Is.Empty);

                if (i < expectedScreens.Length - 1)
                    AddStep("advance wizard", () => overlay.NextButton.AsNonNull().TriggerClick());
            }

            ScreenImportFromStable importScreen = null;
            AddStep("load ScreenImportFromStable directly", () =>
            {
                Add(new DependencyProvidingContainer
                {
                    RelativeSizeAxes = osu.Framework.Graphics.Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(OverlayColourProvider), new OverlayColourProvider(OverlayColourScheme.Purple)),
                        (typeof(LegacyImportManager), new Mock<LegacyImportManager>().Object),
                    },
                    Child = new ScreenStack(importScreen = new ScreenImportFromStable()),
                });
            });
            AddUntilStep("wait for ScreenImportFromStable", () => importScreen?.IsLoaded == true);
            AddAssert("ScreenImportFromStable has no osu! or lazer text", () =>
            {
                return importScreen.ChildrenOfType<IHasText>()
                                   .Select(t => t.Text.ToString())
                                   .Where(s => s.Contains("osu!", StringComparison.OrdinalIgnoreCase)
                                               || s.Contains("lazer", StringComparison.OrdinalIgnoreCase))
                                   .ToList();
            }, () => Is.Empty);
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
