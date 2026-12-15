// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens;
using osu.Game.Screens.Menu;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Menus
{
    [TestFixture]
    public partial class TestSceneStartupPrecautionsScreen : OsuManualInputManagerTestScene
    {
        private OsuScreenStack stack = null!;
        private StartupPrecautionsScreen precautions = null!;
        private DummyNextScreen nextScreen = null!;

        private void pushPrecautions(bool? forceMobileOrTablet)
        {
            AddStep(forceMobileOrTablet == true ? @"load mobile/tablet precautions" : @"load desktop precautions", () =>
            {
                Child = stack = new OsuScreenStack
                {
                    RelativeSizeAxes = Axes.Both,
                };

                nextScreen = new DummyNextScreen();
                stack.Push(precautions = new StartupPrecautionsScreen(nextScreen, forceMobileOrTablet));
            });
        }

        [Test]
        public void TestAutoAdvanceDesktopAttentionBoard()
        {
            pushPrecautions(forceMobileOrTablet: false);

            AddUntilStep(@"desktop warning loaded", () => precautions.IsLoaded && !precautions.IsMobileOrTablet);

            AddAssert(@"ATTENTION header shown", () =>
                precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"ATTENTION!"));

            AddAssert(@"keypad, mouse and pen panels shown", () =>
                precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"Do NOT smash keys")
                && precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"Do NOT click hard")
                && precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"Do NOT press pen hard"));

            AddAssert(@"light touch & headphones cues shown", () =>
                precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"GO EASY,")
                && precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"Play best with headphones")
                && precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString().StartsWith(@"Eyes dry or sore?", System.StringComparison.Ordinal)));

            AddUntilStep(@"auto-advanced after ~3s", () => nextScreen.IsCurrentScreen());
        }

        [Test]
        public void TestMobileTabletAttentionBoardAndSkip()
        {
            pushPrecautions(forceMobileOrTablet: true);

            AddUntilStep(@"mobile/tablet warning loaded", () => precautions.IsLoaded && precautions.IsMobileOrTablet);

            AddAssert(@"tap and trace panels shown", () =>
                precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"Do NOT hit hard")
                && precautions.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"Do NOT trace hard"));

            AddWaitStep(@"wait past initial skip grace period", 3);

            AddStep(@"quick tap of space", () => InputManager.Key(Key.Space));
            AddAssert(@"a quick tap does not skip", () => precautions.IsCurrentScreen());

            double holdStart = 0;
            AddStep(@"hold space", () =>
            {
                holdStart = Time.Current;
                InputManager.PressKey(Key.Space);
            });

            AddUntilStep(@"arrived at next screen", () => nextScreen.IsCurrentScreen());
            AddAssert(@"skipped by the hold, not the timeout", () =>
                Time.Current - holdStart < StartupPrecautionsScreen.HOLD_TO_SKIP_DURATION + 800);
            AddStep(@"release space", () => InputManager.ReleaseKey(Key.Space));
        }

        [Test]
        public void TestShowStartupWarningSettingDefaultEnabled()
        {
            AddAssert(@"ShowStartupWarning defaults to true", () =>
                Dependencies.Get<OsuConfigManager>().Get<bool>(OsuSetting.ShowStartupWarning));
        }

        private partial class DummyNextScreen : OsuScreen
        {
            public DummyNextScreen()
            {
                InternalChild = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.DarkSlateGray,
                };
            }
        }
    }
}
