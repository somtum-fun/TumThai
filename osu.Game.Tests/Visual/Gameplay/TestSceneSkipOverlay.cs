// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Gameplay
{
    [TestFixture]
    public partial class TestSceneSkipOverlay : OsuManualInputManagerTestScene
    {
        [Resolved]
        private OsuConfigManager config { get; set; }

        private TestSkipOverlay skip;
        private int requestCount;

        private double increment;

        private GameplayClockContainer gameplayClockContainer;
        private IFrameBasedClock gameplayClock;

        private const double skip_time = 6000;

        private void createTest(double skipTime = skip_time) => AddStep("create test", () =>
        {
            requestCount = 0;
            increment = skip_time;

            var working = CreateWorkingBeatmap(CreateBeatmap(new OsuRuleset().RulesetInfo));

            Child = gameplayClockContainer = new MasterGameplayClockContainer(working, 0)
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    skip = new TestSkipOverlay(skipTime)
                    {
                        RequestSkip = () =>
                        {
                            requestCount++;
                            gameplayClockContainer.Seek(gameplayClock.CurrentTime + increment);
                        }
                    }
                },
            };

            gameplayClockContainer.Start();
            gameplayClock = gameplayClockContainer;
        });

        [Test]
        public void TestSkipTimeZero()
        {
            createTest(0);
            AddUntilStep("wait for skip overlay expired", () => !skip.IsAlive);
        }

        [Test]
        public void TestSkipTimeEqualToSkip()
        {
            createTest(MasterGameplayClockContainer.MINIMUM_SKIP_TIME);
            AddUntilStep("wait for skip overlay expired", () => !skip.IsAlive);
        }

        [Test]
        [FlakyTest]
        public void TestFadeOnIdle()
        {
            createTest();

            AddStep("move mouse", () => InputManager.MoveMouseTo(Vector2.Zero));
            AddUntilStep("fully visible", () => skip.FadingContent.Alpha == 1);
            AddUntilStep("wait for fade", () => skip.FadingContent.Alpha < 1);

            AddStep("move mouse", () => InputManager.MoveMouseTo(skip.ScreenSpaceDrawQuad.Centre));
            AddUntilStep("fully visible", () => skip.FadingContent.Alpha == 1);
            AddUntilStep("wait for fade", () => skip.FadingContent.Alpha < 1);
        }

        [Test]
        public void TestClickableAfterFade()
        {
            createTest();

            AddStep("move mouse", () => InputManager.MoveMouseTo(skip.ScreenSpaceDrawQuad.Centre));
            AddUntilStep("wait for fade", () => skip.FadingContent.Alpha == 0);
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            checkRequestCount(1);
        }

        [Test]
        public void TestAutomaticSkipActuatesOnce()
        {
            createTest();
            AddStep("start automated skip", () => skip.SkipWhenReady());
            AddUntilStep("wait for button disabled", () => !skip.IsButtonVisible);
            checkRequestCount(1);
        }

        [Test]
        public void TestClickOnlyActuatesOnce()
        {
            createTest();

            AddStep("move mouse", () => InputManager.MoveMouseTo(skip.ScreenSpaceDrawQuad.Centre));
            AddStep("click", () =>
            {
                increment = skip_time - gameplayClock.CurrentTime - MasterGameplayClockContainer.MINIMUM_SKIP_TIME / 2;
                InputManager.Click(MouseButton.Left);
            });
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            checkRequestCount(1);
        }

        [Test]
        public void TestAutomaticSkipActuatesMultipleTimes()
        {
            createTest();
            AddStep("set increment lower", () => increment = 3000);
            AddStep("start automated skip", () => skip.SkipWhenReady());
            AddUntilStep("wait for button disabled", () => !skip.IsButtonVisible);
            checkRequestCount(2);
        }

        [Test]
        public void TestClickOnlyActuatesMultipleTimes()
        {
            createTest();

            AddStep("set increment lower", () => increment = 3000);
            AddStep("move mouse", () => InputManager.MoveMouseTo(skip.ScreenSpaceDrawQuad.Centre));
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            AddStep("click", () => InputManager.Click(MouseButton.Left));
            checkRequestCount(2);
        }

        [Test]
        [FlakyTest]
        public void TestDoesNotFadeOnMouseDown()
        {
            createTest();

            AddStep("move mouse", () => InputManager.MoveMouseTo(skip.ScreenSpaceDrawQuad.Centre));
            AddStep("button down", () => InputManager.PressButton(MouseButton.Left));
            AddUntilStep("wait for overlay disappear", () => !skip.OverlayContent.IsPresent);
            AddAssert("ensure button didn't disappear", () => skip.FadingContent.Alpha > 0);
            AddStep("button up", () => InputManager.ReleaseButton(MouseButton.Left));
            checkRequestCount(0);
        }

        [Test]
        public void TestClassicThemedSkipOverlayLayoutAndHover()
        {
            Drawable classicDrawable = null;

            AddStep("set osu!(stable) theme", () => config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable));
            createTest();

            AddStep("move mouse away", () => InputManager.MoveMouseTo(Vector2.Zero));

            AddStep("verify flush bottom-right layout, hidden bar, 1.0x scale, and 0.6 idle alpha", () =>
            {
                Assert.That(skip.Anchor, Is.EqualTo(Anchor.BottomRight));
                Assert.That(skip.Origin, Is.EqualTo(Anchor.BottomRight));
                Assert.That(skip.RemainingTimeBox.Alpha, Is.EqualTo(0f));
                Assert.That(skip.DrawWidth, Is.GreaterThan(0));
                Assert.That(skip.DrawHeight, Is.GreaterThan(0));

                var parentBottomRight = gameplayClockContainer.ScreenSpaceDrawQuad.BottomRight;
                var skipBottomRight = skip.ScreenSpaceDrawQuad.BottomRight;
                Assert.That(skipBottomRight.X, Is.EqualTo(parentBottomRight.X).Within(0.5f));
                Assert.That(skipBottomRight.Y, Is.EqualTo(parentBottomRight.Y).Within(0.5f));

                var button = skip.ChildrenOfType<OsuClickableContainer>().Single();
                classicDrawable = button.Children.Single();
                Assert.That(classicDrawable.Scale, Is.EqualTo(Vector2.One));
                Assert.That(Precision.AlmostEquals(classicDrawable.Alpha, 0.6f, 0.01f), Is.True);
            });

            AddStep("hover play-skip", () => InputManager.MoveMouseTo(skip.ScreenSpaceDrawQuad.Centre));
            AddUntilStep("fades to 1.0 alpha without scaling", () =>
                Precision.AlmostEquals(classicDrawable.Alpha, 1f, 0.01f) && classicDrawable.Scale == Vector2.One);

            AddStep("unhover play-skip", () => InputManager.MoveMouseTo(Vector2.Zero));
            AddUntilStep("fades back to 0.6 alpha without scaling", () =>
                Precision.AlmostEquals(classicDrawable.Alpha, 0.6f, 0.01f) && classicDrawable.Scale == Vector2.One);

            AddStep("hover and click play-skip", () =>
            {
                InputManager.MoveMouseTo(skip.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(MouseButton.Left);
            });
            checkRequestCount(1);

            AddStep("restore TumThai theme", () => config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai));
        }

        private void checkRequestCount(int expected)
        {
            AddAssert($"skip count is {expected}", () => skip.SkipCount, () => Is.EqualTo(expected));
            AddAssert($"request count is {expected}", () => requestCount, () => Is.EqualTo(expected));
        }

        private partial class TestSkipOverlay : SkipOverlay
        {
            public TestSkipOverlay(double startTime)
                : base(startTime)
            {
            }

            public Drawable OverlayContent => InternalChild;

            public new Drawable FadingContent => (OverlayContent as Container)?.Child;

            public new Circle RemainingTimeBox => base.RemainingTimeBox;
        }
    }
}
