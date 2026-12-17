// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Game.Online;
using osu.Game.Screens.Menu;
using osu.Game.Seasonal;

namespace osu.Game.Tests.Visual.Menus
{
    [TestFixture]
    public partial class TestSceneIntroChristmas : IntroTestScene
    {
        private bool? forceSomtumServer;

        [Resolved]
        private OsuGameBase gameBase { get; set; } = null!;

        protected override bool IntroReliesOnTrack => true;
        protected override IntroScreen CreateScreen() => new IntroChristmas(forceSomtumServer: forceSomtumServer);

        [SetUp]
        public void SetUp()
        {
            forceSomtumServer = null;
        }

        [Test]
        public void TestSomtumServerDetection()
        {
            AddAssert("empty url is somtum", () => SomtumEndpointConfiguration.IsSomtumServer(string.Empty));
            AddAssert("somtum.fun is somtum", () => SomtumEndpointConfiguration.IsSomtumServer(@"https://osu.somtum.fun"));
            AddAssert("blueskychan.dev is somtum", () => SomtumEndpointConfiguration.IsSomtumServer(@"https://osu.blueskychan.dev"));
            AddAssert("freedomdive.dev is somtum", () => SomtumEndpointConfiguration.IsSomtumServer(@"https://osu.freedomdive.dev"));
            AddAssert("custom domain is not somtum", () => !SomtumEndpointConfiguration.IsSomtumServer(@"https://osu.example.org"));
            AddAssert("localhost is not somtum", () => !SomtumEndpointConfiguration.IsSomtumServer(@"http://localhost:8080"));
        }

        [Test]
        public void TestWelcomeToSomtumGreeting()
        {
            AddStep("force somtum server", () => forceSomtumServer = true);
            RestartIntro();
            AddAssert("greeting is Welcome to Somtum!", () => ((IntroChristmas)Intro).WelcomeGreeting == @"Welcome to Somtum!");
            WaitForMenu();
        }

        [Test]
        public void TestWelcomeToTumThaiOnExternalServer()
        {
            AddStep("force external server", () => forceSomtumServer = false);
            RestartIntro();
            AddAssert("greeting is Welcome to TumThai!", () => ((IntroChristmas)Intro).WelcomeGreeting == @"Welcome to TumThai!");
            WaitForMenu();
        }

        [Test]
        public void TestSkipDuringFlashDoesNotCrash()
        {
            RestartIntro();
            AddUntilStep("wait for flash spawned", () => System.Linq.Enumerable.Any(gameBase.Children, c => c.GetType().Name == @"GameWideFlash") || Intro.DidLoadMenu);
            AddStep("expire intro stack while flash active", () => IntroStack?.Expire());
            AddWaitStep("wait past flash fade-in completion", 10);
        }
    }
}
