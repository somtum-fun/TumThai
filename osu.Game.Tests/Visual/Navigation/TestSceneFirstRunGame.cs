// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Login;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens.Menu;

namespace osu.Game.Tests.Visual.Navigation
{
    [System.ComponentModel.Description("game with first-run setup overlay")]
    public partial class TestSceneFirstRunGame : OsuGameTestScene
    {
        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AcknowledgeNextWarning();
            AddUntilStep("Wait for first-run setup", () => Game.FirstRunOverlay.State.Value == Visibility.Visible);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestGreetingBeforeDone(bool quick)
        {
            AddUntilStep("welcome ready", () => Game.FirstRunOverlay.CurrentScreen is ScreenWelcome { IsLoaded: true }
                                                && Game.FirstRunOverlay.NextButton?.IsLoaded == true);
            if (quick)
                AddStep("select quick setup", () => ((ScreenWelcome)Game.FirstRunOverlay.CurrentScreen).QuickChoice.TriggerClick());

            AddStep("continue", () => Game.FirstRunOverlay.NextButton.TriggerClick());
            AddUntilStep("library ready", () => Game.FirstRunOverlay.CurrentScreen is ScreenBeatmaps { IsLoaded: true });
            if (!quick)
            {
                AddStep("continue", () => Game.FirstRunOverlay.NextButton.TriggerClick());
                AddUntilStep("preferences ready", () => Game.FirstRunOverlay.CurrentScreen is ScreenPersonalise { IsLoaded: true });
            }

            AddStep("continue", () => Game.FirstRunOverlay.NextButton.TriggerClick());
            AddUntilStep("greeting in wizard", () => Game.FirstRunOverlay.CurrentScreen is ScreenComplete { IsLoaded: true } complete
                                                    && complete.ChildrenOfType<SpriteText>().Count(t => t.Text.ToString() == "Enjoy Somtum!") == 1);
            AddAssert("waiting for Done", () => Game.FirstRunOverlay.State.Value == Visibility.Visible && !Game.FirstRunOverlay.Completed);
            AddStep("done", () => Game.FirstRunOverlay.NextButton.TriggerClick());
            AddAssert("setup completed", () => Game.FirstRunOverlay.Completed && Game.FirstRunOverlay.State.Value == Visibility.Hidden);
            AddAssert("directly at the menu without another greeting", () => Game.ScreenStack.CurrentScreen is MainMenu menu
                                                                          && menu.ChildrenOfType<SpriteText>().All(t => t.Text.ToString() != "Enjoy Somtum!"));
        }

        [Test]
        public void TestCustomRulesetSignInDoesNotInstall()
        {
            var choice = SetupRulesetCatalogue.All[1];
            var entry = new APISomtumCustomRuleset
            {
                ID = 11,
                Slug = choice.Slug,
                Name = choice.Name,
                Assembly = "osu.Game.Rulesets.FirstRunTest",
                Size = 128 * 1024,
                Sha256 = new string('0', 64),
            };

            SomtumCustomRulesets rulesets = null;
            ScreenCustomRulesets browser = null;
            AddUntilStep("welcome ready", () => Game.FirstRunOverlay.CurrentScreen is ScreenWelcome { IsLoaded: true }
                                                && Game.FirstRunOverlay.NextButton?.IsLoaded == true);
            AddStep("go offline with a cached server list", () =>
            {
                rulesets = Game.Dependencies.Get<SomtumCustomRulesets>();
                rulesets.LoadRulesetsForTest(new[] { entry });
                ((DummyAPIAccess)API).SetState(APIState.Offline);
            });
            AddStep("continue", () => Game.FirstRunOverlay.NextButton.TriggerClick());
            AddUntilStep("library ready", () => Game.FirstRunOverlay.CurrentScreen is ScreenBeatmaps { IsLoaded: true });
            AddStep("explore rulesets", () => ((ScreenBeatmaps)Game.FirstRunOverlay.CurrentScreen).ExploreRulesets.TriggerClick());
            AddUntilStep("browser ready", () => Game.FirstRunOverlay.CurrentScreen is ScreenCustomRulesets { IsLoaded: true });
            AddStep("choose a ruleset", () =>
            {
                browser = (ScreenCustomRulesets)Game.FirstRunOverlay.CurrentScreen;
                browser.ChildrenOfType<ClickableContainer>().Single(row => row.Name == choice.Slug).TriggerClick();
            });
            AddAssert("cached entry cannot install offline", () => browser.SignInButton.Enabled.Value && !browser.InstallButton.Enabled.Value);

            openLogin();
            AddStep("cancel sign-in", () => browser.ChildrenOfType<ClickableContainer>().Single(c => c.Name == "close-ruleset-login").TriggerClick());
            AddUntilStep("selection retained", () => !browser.ChildrenOfType<LoginPanel>().Any() && browser.Selected == choice);

            openLogin();
            AddStep("finish sign-in", () => ((DummyAPIAccess)API).SetState(APIState.Online));
            AddUntilStep("install offered with download size", () => !browser.ChildrenOfType<LoginPanel>().Any()
                && !browser.SignInButton.Enabled.Value && browser.InstallButton.Enabled.Value
                && browser.InstallButton.ChildrenOfType<SpriteText>().Any(t => t.Text.ToString().Contains("128 KB")));
            AddAssert("still browsing the selected ruleset", () => Game.FirstRunOverlay.CurrentScreen == browser
                && Game.FirstRunOverlay.State.Value == Visibility.Visible && browser.Selected == choice);
            AddAssert("no automatic download", () => !rulesets.IsInstalling(entry) && rulesets.StateOf(entry) == CustomRulesetState.NotInstalled
                && !Game.Storage.Exists($"rulesets/{entry.Assembly}.dll.download"));
            AddStep("done browsing", () => Game.FirstRunOverlay.NextButton.TriggerClick());
            AddUntilStep("return to library", () => Game.FirstRunOverlay.CurrentScreen is ScreenBeatmaps { IsLoaded: true });

            void openLogin()
            {
                AddStep("open sign-in", () => browser.SignInButton.TriggerClick());
                AddUntilStep("login inside setup", () => browser.ChildrenOfType<LoginForm>().Any(f => f.IsLoaded));
            }
        }

        [Test]
        public void TestImportantNotificationDoesntInterruptSetup()
        {
            AddStep("post important notification", () => Game.Notifications.Post(new SimpleNotification { Text = "Important notification" }));
            AddAssert("first-run setup still visible", () => Game.FirstRunOverlay.State.Value == Visibility.Visible);
            AddAssert("notification posted", () => Game.Notifications.UnreadCount.Value == 1);
        }

        protected override TestOsuGame CreateTestGame() => new FirstRunGame(LocalStorage, API);

        private partial class FirstRunGame : TestOsuGame
        {
            public FirstRunGame(Storage storage, IAPIProvider api, string[] args = null)
                : base(storage, api, args)
            {
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                LocalConfig.SetValue(OsuSetting.ShowFirstRunSetup, true);
            }
        }
    }
}
