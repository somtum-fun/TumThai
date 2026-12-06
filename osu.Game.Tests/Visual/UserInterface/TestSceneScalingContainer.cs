// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Tests.Visual.UserInterface
{
    [TestFixture]
    public partial class TestSceneScalingContainer : OsuTestScene
    {
        private OsuConfigManager osuConfigManager { get; set; }

        private ScalingContainer scaling1;
        private ScalingContainer scaling2;
        private Box scaleTarget;

        [BackgroundDependencyLoader]
        private void load()
        {
            osuConfigManager = new OsuConfigManager(LocalStorage);

            Dependencies.CacheAs(osuConfigManager);

            Children = new Drawable[]
            {
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        scaling1 = new ScalingContainer(ScalingMode.Everything)
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Scale = new Vector2(0.8f),
                            Children = new Drawable[]
                            {
                                scaling2 = new ScalingContainer(ScalingMode.Everything)
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Scale = new Vector2(0.8f),
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            Colour = Color4.Purple,
                                            RelativeSizeAxes = Axes.Both,
                                        },
                                        scaleTarget = new Box
                                        {
                                            Anchor = Anchor.Centre,
                                            Origin = Anchor.Centre,
                                            Colour = Color4.White,
                                            Size = new Vector2(100),
                                        },
                                    }
                                }
                            }
                        }
                    }
                },
            };
        }

        [Test]
        public void TestScaling()
        {
            AddStep("adjust scale", () => osuConfigManager.SetValue(OsuSetting.UIScale, 2f));

            checkForCorrectness();

            AddStep("adjust scale", () => osuConfigManager.SetValue(OsuSetting.UIScale, 0.5f));

            checkForCorrectness();
        }

        private Container themedHost;

        [TestCase(1280, 800)]
        [TestCase(2048, 1332)]
        public void TestThemeScaleLock16By10(float width, float height)
        {
            ScalingContainer themedScaling = null;
            ScalingContainer.ScalingDrawSizePreservingFillContainer fillContainer = null;
            Box innerBox = null;

            AddStep($"create {width}x{height} themed scaling container", () =>
            {
                if (themedHost != null)
                    Remove(themedHost, true);

                osuConfigManager.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable);
                osuConfigManager.SetValue(OsuSetting.UIScale, 0.85f);

                Add(themedHost = new Container
                {
                    Size = new Vector2(width, height),
                    Child = themedScaling = new ScalingContainer(ScalingMode.Everything)
                    {
                        Child = innerBox = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                        }
                    }
                });

                fillContainer = themedScaling.ChildrenOfType<ScalingContainer.ScalingDrawSizePreservingFillContainer>().Single();
            });

            AddUntilStep("wait for themed scaling container load", () => themedScaling.IsLoaded);

            AddUntilStep("strategy Minimum, UIScale ignored, inner DrawHeight == 768", () =>
                fillContainer.Strategy == DrawSizePreservationStrategy.Minimum
                && Precision.AlmostEquals(fillContainer.Scale.X, 1f, 0.001f)
                && Precision.AlmostEquals(innerBox.DrawHeight, 768f, 0.1f));

            AddStep("change UIScale while themed", () => osuConfigManager.SetValue(OsuSetting.UIScale, 0.7f));
            AddAssert("UIScale still ignored while themed", () => Precision.AlmostEquals(fillContainer.Scale.X, 1f, 0.001f));
            AddStep("restore UIScale 0.85 while themed", () => osuConfigManager.SetValue(OsuSetting.UIScale, 0.85f));

            AddStep("switch back to TumThai theme", () => osuConfigManager.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai));

            AddUntilStep("UIScale 0.85 applied", () =>
                Precision.AlmostEquals(fillContainer.Scale.X, 0.85f, 0.001f)
                && Precision.AlmostEquals(innerBox.DrawHeight, 768f / 0.85f, 0.5f));

            AddStep("cleanup themed scaling container", () =>
            {
                osuConfigManager.SetValue(OsuSetting.UIScale, 1f);
                Remove(themedHost, true);
                themedHost = null;
            });
        }

        private void checkForCorrectness()
        {
            Quad? scaling1LastQuad = null;
            Quad? scaling2LastQuad = null;
            Quad? scalingTargetLastQuad = null;

            AddUntilStep("ensure dimensions don't change", () =>
            {
                if (scaling1LastQuad.HasValue && scaling2LastQuad.HasValue)
                {
                    // check inter-frame changes to make sure they match expectations.
                    Assert.That(scaling1.ScreenSpaceDrawQuad.AlmostEquals(scaling1LastQuad.Value), Is.True);
                    Assert.That(scaling2.ScreenSpaceDrawQuad.AlmostEquals(scaling2LastQuad.Value), Is.True);
                }

                scaling1LastQuad = scaling1.ScreenSpaceDrawQuad;
                scaling2LastQuad = scaling2.ScreenSpaceDrawQuad;

                // wait for scaling to stop.
                bool scalingFinished = scalingTargetLastQuad.HasValue && scaleTarget.ScreenSpaceDrawQuad.AlmostEquals(scalingTargetLastQuad.Value);

                scalingTargetLastQuad = scaleTarget.ScreenSpaceDrawQuad;

                return scalingFinished;
            });
        }
    }
}
