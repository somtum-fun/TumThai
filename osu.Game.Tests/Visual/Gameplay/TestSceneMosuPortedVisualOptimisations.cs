// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Screens.Play;
using osuTK;
using GameBackground = osu.Game.Graphics.Backgrounds.Background;

namespace osu.Game.Tests.Visual.Gameplay
{
    [HeadlessTest]
    public partial class TestSceneMosuPortedVisualOptimisations : OsuTestScene
    {
        [Test]
        public void TestBackgroundUnwrapsBufferedContainerWhenBlurReachesZero()
        {
            GameBackground background = null!;

            AddStep("create background", () =>
            {
                Child = background = new GameBackground();
            });

            AddAssert("starts without BufferedContainer", () => !background.ChildrenOfType<BufferedContainer>().Any());

            AddStep("blur to 16", () => background.BlurTo(new Vector2(16), 20));
            AddUntilStep("BufferedContainer created", () => background.ChildrenOfType<BufferedContainer>().Count() == 1);

            AddStep("blur back to zero", () => background.BlurTo(Vector2.Zero, 40));
            AddUntilStep("BufferedContainer released once blur settles at zero",
                () => !background.ChildrenOfType<BufferedContainer>().Any() && background.Sprite.Parent == background);

            AddStep("re-blur on demand", () => background.BlurTo(new Vector2(10), 0));
            AddUntilStep("BufferedContainer recreated cleanly", () => background.ChildrenOfType<BufferedContainer>().Count() == 1);
        }

        [Test]
        public void TestScrollingMessageQuarterPixelQuantisation()
        {
            Box content = null!;
            ScrollingMessage marquee = null!;

            AddStep("create scrolling message", () =>
            {
                Child = new Container
                {
                    Width = 400,
                    AutoSizeAxes = Axes.Y,
                    Child = marquee = new ScrollingMessage(content = new Box { Size = new Vector2(120, 20) })
                };
            });

            float initialX = 0;
            AddStep("capture initial X", () => initialX = content.X);
            AddWaitStep("scroll several frames", 10);

            AddAssert("content moved left and stayed snapped to 0.25px grid", () =>
            {
                float fractional = MathF.Abs(content.X * 4f - MathF.Round(content.X * 4f));
                return marquee.IsLoaded && content.X < initialX && fractional < 0.001f;
            });
        }

        [Test]
        public void TestNonAnimatedStatusPillAllocatesZeroTransforms()
        {
            BeatmapSetOnlineStatusPill pill = null!;

            AddStep("create non-animated status pill", () =>
            {
                Child = pill = new BeatmapSetOnlineStatusPill
                {
                    Animated = false,
                    Status = BeatmapOnlineStatus.Ranked,
                };
            });

            AddAssert("pill visible with zero active transforms", () => pill.Alpha == 1 && !pill.Transforms.Any());

            AddStep("switch status to graveyard and none", () =>
            {
                pill.Status = BeatmapOnlineStatus.Graveyard;
                Assert.That(pill.Transforms.Any(), Is.False);

                pill.Status = BeatmapOnlineStatus.None;
                Assert.That(pill.Alpha, Is.EqualTo(0));
                Assert.That(pill.Transforms.Any(), Is.False);
            });
        }
    }
}
