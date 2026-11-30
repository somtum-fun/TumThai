// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Input;
using osu.Game.Overlays;
using osu.Game.Overlays.FirstRunSetup;

namespace osu.Game.Tests.Visual.UserInterface
{
    /// <summary>
    /// TumThai's first-run setup step: osu!droid by default (touch devices only).
    /// </summary>
    public partial class TestSceneFirstRunScreenDroid : OsuManualInputManagerTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

        private OsuConfigManager LocalConfig = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            Dependencies.Cache(LocalConfig = new OsuConfigManager(LocalStorage));
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset settings", () =>
            {
                LocalConfig.SetValue(OsuSetting.DroidByDefault, false);
            });
        }

        [Test]
        public void TestDroidChoice()
        {
            AddStep("touch screen", () => TouchScreen.Detected = true);
            AddAssert("step offered", () => ScreenDroid.IsAvailable);
            AddStep("load screen", () => Child = new ScreenStack(new ScreenDroid()));
            AddUntilStep("cards loaded", () => this.ChildrenOfType<ChoiceCard>().Count() == 2);
            AddAssert("no is picked", () => this.ChildrenOfType<ChoiceCard>().Last().Selected);
            AddStep("pick yes", () => this.ChildrenOfType<ChoiceCard>().First().TriggerClick());
            AddAssert("droid by default on", () => LocalConfig.Get<bool>(OsuSetting.DroidByDefault));
            AddStep("pick no", () => this.ChildrenOfType<ChoiceCard>().Last().TriggerClick());
            AddAssert("droid by default off", () => !LocalConfig.Get<bool>(OsuSetting.DroidByDefault));
            AddStep("no touch screen", () => TouchScreen.Detected = false);
            AddAssert("step not offered on a computer", () => !ScreenDroid.IsAvailable);
        }
    }
}
