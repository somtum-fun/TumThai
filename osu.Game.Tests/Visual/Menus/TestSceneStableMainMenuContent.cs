// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Graphics.Containers;
using osu.Game.Screens.Menu;
using osuTK;

namespace osu.Game.Tests.Visual.Menus
{
    public partial class TestSceneStableMainMenuContent : OsuManualInputManagerTestScene
    {
        private ButtonSystem buttonSystem = null!;
        private StableMainMenuContent menuContent = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create stable main menu content", () =>
            {
                Children = new Drawable[]
                {
                    buttonSystem = new ButtonSystem
                    {
                        Alpha = 0,
                        State = ButtonSystemState.TopLevel,
                    },
                    menuContent = new StableMainMenuContent(buttonSystem),
                };
            });

            AddUntilStep("wait for loaded", () => menuContent.IsLoaded);
            AddStep("expand top-level menu", () => buttonSystem.State = ButtonSystemState.TopLevel);
            AddWaitStep("wait for stack fade-in", 3);
        }

        [Test]
        public void TestOsuDirectTabHitboxDoesNotOscillateOnHover()
        {
            OsuClickableContainer directTab = null!;
            float initialWidth = 0;
            float initialLeft = 0;

            AddStep("locate osu!direct tab", () =>
            {
                directTab = menuContent.ChildrenOfType<OsuClickableContainer>().Last(c => c.Anchor == Anchor.CentreRight);
                initialWidth = directTab.DrawWidth;
                initialLeft = directTab.ScreenSpaceDrawQuad.TopLeft.X;
            });

            AddStep("hover 4px inside left edge of osu!direct tab", () =>
                InputManager.MoveMouseTo(directTab, new Vector2(-directTab.DrawWidth / 2f + 4f, 0)));

            AddWaitStep("wait for slide animation", 5);

            AddStep("assert osu!direct tab stays hovered and stationary", () =>
            {
                Assert.That(directTab.IsHovered, Is.True);
                Assert.That(directTab.DrawWidth, Is.EqualTo(initialWidth).Within(0.01f));
                Assert.That(directTab.ScreenSpaceDrawQuad.TopLeft.X, Is.EqualTo(initialLeft).Within(0.1f));
            });
        }

        [Test]
        public void TestMenuPillHitboxDoesNotOscillateOnHover()
        {
            OsuClickableContainer playPill = null!;
            float initialWidth = 0;
            float initialRight = 0;

            AddStep("locate Play pill button", () =>
            {
                playPill = menuContent.ChildrenOfType<OsuClickableContainer>().First(c => c.DrawHeight >= 60 && c.Anchor != Anchor.CentreRight);
                initialWidth = playPill.DrawWidth;
                initialRight = playPill.ScreenSpaceDrawQuad.TopRight.X;
            });

            AddStep("hover near right edge of Play pill", () =>
                InputManager.MoveMouseTo(playPill, new Vector2(playPill.DrawWidth / 2f - 4f, 0)));

            AddWaitStep("wait for slide animation", 5);

            AddStep("assert Play pill stays hovered and stationary", () =>
            {
                Assert.That(playPill.IsHovered, Is.True);
                Assert.That(playPill.DrawWidth, Is.EqualTo(initialWidth).Within(0.01f));
                Assert.That(playPill.ScreenSpaceDrawQuad.TopRight.X, Is.EqualTo(initialRight).Within(0.1f));
            });
        }
    }
}
