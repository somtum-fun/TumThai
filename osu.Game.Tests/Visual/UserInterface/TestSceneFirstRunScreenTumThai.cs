// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Configuration;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Input;
using osu.Game.Overlays;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Settings;
using osu.Game.Screens.Ranking;

namespace osu.Game.Tests.Visual.UserInterface
{
    /// <summary>
    /// TumThai's first-run setup steps: osu!droid by default, the theme, and the results screen (with its live preview).
    /// </summary>
    public partial class TestSceneFirstRunScreenTumThai : OsuManualInputManagerTestScene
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
                LocalConfig.SetValue(OsuSetting.ResultsScreenStyle, ResultsScreenStyle.Auto);
                LocalConfig.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai);
                LocalConfig.SetValue(OsuSetting.DroidByDefault, false);
            });
        }

        [Test]
        public void TestResultsPreviewShowsEveryStyle()
        {
            AddStep("load screen", () => Child = new ScreenStack(new ScreenResultsStyle()));
            AddUntilStep("preview loaded", () => preview?.CurrentLayout != null);

            foreach (var style in Enum.GetValues<ResultsScreenStyle>())
            {
                Type expected = expectedLayout(ResultsStylePreview.Resolve(style, InterfaceTheme.TumThai));

                AddStep($"pick {style}", () => LocalConfig.SetValue(OsuSetting.ResultsScreenStyle, style));
                AddUntilStep($"{style} shows {expected.Name}", () => preview?.CurrentLayout?.GetType() == expected);
                AddWaitStep("let it animate", 5);
            }
        }

        [Test]
        public void TestResultsPreviewAutoFollowsTheme()
        {
            AddStep("load screen", () => Child = new ScreenStack(new ScreenResultsStyle()));
            AddUntilStep("auto = lazer panel", () => preview?.CurrentLayout is ScorePanel);
            AddStep("stable theme", () => LocalConfig.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable));
            AddUntilStep("auto = stable results", () => preview?.CurrentLayout is StableResultsContent);
        }

        [Test]
        public void TestThemePickedWithoutRestartPrompt()
        {
            AddStep("load screen", () => Child = new ScreenStack(new ScreenTheme()));
            AddUntilStep("cards loaded", () => this.ChildrenOfType<ChoiceCard>().Count() == 2);
            AddStep("pick osu!stable", () => this.ChildrenOfType<ChoiceCard>().Last().TriggerClick());
            AddAssert("theme is osu!stable", () => LocalConfig.Get<InterfaceTheme>(OsuSetting.InterfaceTheme) == InterfaceTheme.OsuStable);
            AddAssert("osu!stable card selected", () => this.ChildrenOfType<ChoiceCard>().Last().Selected);
            AddStep("pick TumThai", () => this.ChildrenOfType<ChoiceCard>().First().TriggerClick());
            AddAssert("theme is TumThai", () => LocalConfig.Get<InterfaceTheme>(OsuSetting.InterfaceTheme) == InterfaceTheme.TumThai);
        }

        [Test]
        public void TestCustomPerformanceSurvivesOpeningAndCancellingBenchmark()
        {
            ScreenStack stack = null!;
            PerformancePresetProfile original = default;

            AddStep("set custom render scales", () =>
            {
                LocalConfig.SetValue(OsuSetting.PerformancePreset, PerformancePreset.Custom);
                LocalConfig.SetValue(OsuSetting.MenuFrameRate, MenuFrameRateMode.SameAsGameplay);
                LocalConfig.SetValue(OsuSetting.IdleFrameRateDrop, true);
                LocalConfig.SetValue(OsuSetting.MenuRenderScale, 0.80f);
                LocalConfig.SetValue(OsuSetting.GameplayRenderScale, 0.95f);
                LocalConfig.SetValue(OsuSetting.PotatoMode, false);
                LocalConfig.SetValue(OsuSetting.UltraUltimatePotatoMode, false);
                original = readProfile();
            });
            AddStep("open performance", () => Child = stack = new ScreenStack(new ScreenPerformance()));
            AddUntilStep("performance loaded", () => stack.CurrentScreen is ScreenPerformance { IsLoaded: true });
            AddAssert("opening preserves custom settings", unchanged);
            AddStep("start benchmark and leave immediately", () =>
            {
                var host = Dependencies.Get<GameHost>();
                var framework = Dependencies.Get<FrameworkConfigManager>();
                var sync = framework.Get<FrameSync>(FrameworkSetting.FrameSync);
                var executionMode = framework.Get<ExecutionMode>(FrameworkSetting.ExecutionMode);
                int drawCap = host.DrawFrameRateCap.Value;
                double inactiveHz = host.MaximumInactiveHz;
                bool unlimited = host.AllowBenchmarkUnlimitedFrames;

                try
                {
                    this.ChildrenOfType<SettingsButton>().Single().TriggerClick();
                    Assert.That(readProfile(), Is.Not.EqualTo(original));
                }
                finally
                {
                    stack.Exit();
                }

                Assert.That(framework.Get<FrameSync>(FrameworkSetting.FrameSync), Is.EqualTo(sync));
                Assert.That(framework.Get<ExecutionMode>(FrameworkSetting.ExecutionMode), Is.EqualTo(executionMode));
                Assert.That(host.DrawFrameRateCap.Value, Is.EqualTo(drawCap));
                Assert.That(host.MaximumInactiveHz, Is.EqualTo(inactiveHz));
                Assert.That(host.AllowBenchmarkUnlimitedFrames, Is.EqualTo(unlimited));
            });
            AddAssert("cancelling restores custom settings", unchanged);

            bool unchanged() => LocalConfig.Get<PerformancePreset>(OsuSetting.PerformancePreset) == PerformancePreset.Custom
                                && readProfile() == original;

            PerformancePresetProfile readProfile() => new PerformancePresetProfile(
                LocalConfig.Get<MenuFrameRateMode>(OsuSetting.MenuFrameRate),
                LocalConfig.Get<bool>(OsuSetting.IdleFrameRateDrop),
                LocalConfig.Get<float>(OsuSetting.MenuRenderScale),
                LocalConfig.Get<float>(OsuSetting.GameplayRenderScale),
                LocalConfig.Get<bool>(OsuSetting.PotatoMode),
                LocalConfig.Get<bool>(OsuSetting.UltraUltimatePotatoMode));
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

        private ResultsStylePreview? preview => this.ChildrenOfType<ResultsStylePreview>().FirstOrDefault();

        private static Type expectedLayout(ResultsScreenStyle style) => style switch
        {
            ResultsScreenStyle.V2 => typeof(V2ResultsPanel),
            ResultsScreenStyle.Spotlight => typeof(SpotlightResultsPanel),
            ResultsScreenStyle.Rev11 => typeof(Rev11ResultsPanel),
            ResultsScreenStyle.Stable => typeof(StableResultsContent),
            _ => typeof(ScorePanel),
        };
    }
}
