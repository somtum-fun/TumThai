// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Online.API;
using osu.Game.Overlays.FirstRunSetup;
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
