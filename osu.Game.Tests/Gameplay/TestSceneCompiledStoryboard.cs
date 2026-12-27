// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.IO.Stores;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osu.Game.Storyboards.Drawables;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Tests.Gameplay
{
    [HeadlessTest]
    public partial class TestSceneCompiledStoryboard : OsuTestScene
    {
        [Test]
        public void TestCanCompileGuards()
        {
            var plainSprite = new StoryboardSprite(StoryboardElementSource.Beatmap, "a.png", Anchor.Centre, Vector2.Zero);
            plainSprite.Commands.AddAlpha(Easing.None, 0, 1000, 1, 1);
            Assert.That(StoryboardTimeline.CanCompile(plainSprite), Is.True);

            var animation = new StoryboardAnimation(StoryboardElementSource.Beatmap, "anim.png", Anchor.Centre, Vector2.Zero, 4, 100, AnimationLoopType.LoopForever);
            animation.Commands.AddAlpha(Easing.None, 0, 1000, 1, 1);
            Assert.That(StoryboardTimeline.CanCompile(animation), Is.True);

            var triggered = new StoryboardSprite(StoryboardElementSource.Beatmap, "a.png", Anchor.Centre, Vector2.Zero);
            triggered.Commands.AddAlpha(Easing.None, 0, 1000, 1, 1);
            triggered.AddTriggerGroup("Passing", 0, 1000, 0).AddFlipV(Easing.None, 0, 0, true, true);
            Assert.That(StoryboardTimeline.CanCompile(triggered), Is.False);

            var video = new StoryboardVideo(StoryboardElementSource.Beatmap, "video.mp4", 0);
            Assert.That(StoryboardTimeline.CanCompile(video), Is.False);

            var sample = new StoryboardSampleInfo(StoryboardElementSource.Beatmap, "hit.wav", 0, 100);
            Assert.That(StoryboardTimeline.CanCompile(sample), Is.False);

            var customSubclass = new CustomStoryboardSprite();
            customSubclass.Commands.AddAlpha(Easing.None, 0, 1000, 1, 1);
            Assert.That(StoryboardTimeline.CanCompile(customSubclass), Is.False);

            // Overlapping loops on the same property must fall back.
            var ambiguousLoops = new StoryboardSprite(StoryboardElementSource.Beatmap, "a.png", Anchor.Centre, Vector2.Zero);
            ambiguousLoops.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);
            var loop1 = ambiguousLoops.AddLoopingGroup(0, 5);
            loop1.AddX(Easing.None, 0, 1000, 0, 100);
            var loop2 = ambiguousLoops.AddLoopingGroup(500, 5);
            loop2.AddX(Easing.None, 0, 1000, 200, 300);
            Assert.That(StoryboardTimeline.CanCompile(ambiguousLoops), Is.False);

            // Plain command starting strictly inside a loop on the same property must fall back.
            var plainDuringLoop = new StoryboardSprite(StoryboardElementSource.Beatmap, "a.png", Anchor.Centre, Vector2.Zero);
            plainDuringLoop.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);
            plainDuringLoop.AddLoopingGroup(0, 5).AddX(Easing.None, 0, 1000, 0, 100);
            plainDuringLoop.Commands.AddX(Easing.None, 1500, 2000, 50, 60);
            Assert.That(StoryboardTimeline.CanCompile(plainDuringLoop), Is.False);

            // Strictly overlapping parameter commands must fall back because TransformSequence.TransformAborted depends on load clock time.
            var overlappingStep = new StoryboardSprite(StoryboardElementSource.Beatmap, "a.png", Anchor.Centre, Vector2.Zero);
            overlappingStep.Commands.AddAlpha(Easing.None, 0, 3000, 1, 1);
            overlappingStep.Commands.AddFlipH(Easing.None, 500, 1500, true, false);
            overlappingStep.Commands.AddFlipH(Easing.None, 1000, 2000, true, false);
            Assert.That(StoryboardTimeline.CanCompile(overlappingStep), Is.False);
        }

        [Test]
        public void TestInvalidCommandDataFallsBack()
        {
            var invalidTime = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            invalidTime.Commands.AddAlpha(Easing.None, double.NaN, 100, 0, 1);
            Assert.That(StoryboardTimeline.CanCompile(invalidTime), Is.False);
            Assert.That(StoryboardTimeline.Compile(new[] { invalidTime }).Elements, Is.Empty);

            var invalidValue = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            invalidValue.AddLoopingGroup(100, 3).AddVectorScale(Easing.None, 0, 100, Vector2.One, new Vector2(float.PositiveInfinity, 1));
            Assert.That(StoryboardTimeline.CanCompile(invalidValue), Is.False);

            var animation = new StoryboardAnimation(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero, -1, 100, AnimationLoopType.LoopForever);
            animation.Commands.AddAlpha(Easing.None, 0, 500, 1, 1);
            Assert.That(StoryboardTimeline.CanCompile(animation), Is.False);
            animation.FrameCount = 4;
            animation.FrameDelay = double.NaN;
            Assert.That(StoryboardTimeline.CanCompile(animation), Is.False);
        }

        [Test]
        public void TestAmbiguousLoopCommandsFallBack()
        {
            var interrupted = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            var loop = interrupted.AddLoopingGroup(100, 3);
            loop.AddX(Easing.None, 0, 100, 0, 100);
            loop.AddX(Easing.None, 50, 75, 0, 10);
            Assert.That(StoryboardTimeline.CanCompile(interrupted), Is.False);

            var collapsed = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            collapsed.AddLoopingGroup(100, 3).AddX(Easing.None, 0, 100, 0, 100);
            collapsed.AddLoopingGroup(250, 3).AddX(Easing.None, 0, 0, 20, 20);
            Assert.That(StoryboardTimeline.CanCompile(collapsed), Is.False);

            var tied = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            tied.AddLoopingGroup(100, 3).AddFlipH(Easing.None, 0, 100, true, false);
            Assert.That(StoryboardTimeline.CanCompile(tied), Is.False);

            // A one-shot loop command sorts after the repeating loop's first transform and stops it from scheduling the next iteration.
            var oneShotAtLoopStart = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            oneShotAtLoopStart.AddLoopingGroup(100, 3).AddAlpha(Easing.None, 0, 100, 0, 1);
            oneShotAtLoopStart.AddLoopingGroup(100, 0).AddAlpha(Easing.None, 0, 50, 1, 0);
            Assert.That(StoryboardTimeline.CanCompile(oneShotAtLoopStart), Is.False);
        }

        [Test]
        public void TestFinalLoopBoundary()
        {
            var sprite = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            sprite.AddLoopingGroup(0, 3).AddX(Easing.None, 0, 5, 0, 100);
            var timeline = StoryboardTimeline.Compile(new[] { sprite });

            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, Math.BitDecrement(15)).X, Is.EqualTo(100));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 15).X, Is.Zero);
        }

        [Test]
        public void TestPeakExcludesSimultaneousExits()
        {
            var first = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            first.Commands.AddAlpha(Easing.None, 0, 100, 1, 1);
            var next = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
            next.Commands.AddAlpha(Easing.None, 100, 200, 1, 1);

            Assert.That(StoryboardTimeline.Compile(new[] { first, next }).PeakActiveCount, Is.EqualTo(1));
        }

        [Test]
        public void TestGradientUsesSpritePositionAndOrientation()
        {
            var gradient = ColourInfo.GradientHorizontal(Color4.Black, Color4.White);
            var screenQuad = new Quad(150, 20, -100, 60);
            var inverse = Matrix3.CreateScale(0.5f, 0.5f, 1);
            var colour = CompiledStoryboardSpriteBatch.ApplyParentGradient(gradient, screenQuad, inverse, new Vector2(100), Color4.White);

            Assert.That(colour.TopLeft.SRGB.R, Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(colour.BottomRight.SRGB.R, Is.EqualTo(0.25f).Within(1e-6f));
        }

        [Test]
        public void TestMaskAndSkinChangesWhilePaused()
        {
            var skin = new Mock<ISkinSource>();
            var texture = new DummyRenderer().CreateTexture(10, 10);
            skin.Setup(s => s.GetTexture("anim0", default, default)).Returns(texture);
            DependencyProvidingContainer parent = null!;
            CompiledStoryboardSpriteBatch batch = null!;
            long previousId = 0;

            AddStep("load paused batch", () =>
            {
                var animation = new StoryboardAnimation(StoryboardElementSource.Beatmap, "anim.png", Anchor.Centre, Vector2.Zero, 4, 100, AnimationLoopType.LoopForever);
                animation.Commands.AddAlpha(Easing.None, 0, 1000, 1, 1);
                Child = parent = new DependencyProvidingContainer
                {
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(ISkinSource), skin.Object),
                        (typeof(Storyboard), new TestStoryboard { UseSkinSprites = true }),
                    },
                    Size = new Vector2(100),
                    Masking = true,
                    Clock = new FramedClock(new ManualClock()),
                    Child = batch = new CompiledStoryboardSpriteBatch(new[] { animation }),
                };
            });

            AddStep("change mask without advancing time", () =>
            {
                batch.UpdateSubTreeMasking();
                parent.Width = 50;
                long beforeMasking = batch.InvalidationID;
                batch.UpdateSubTreeMasking();
                Assert.That(batch.InvalidationID, Is.GreaterThan(beforeMasking));
            });

            AddStep("replace skin twice before update", () =>
            {
                previousId = batch.InvalidationID;
                skin.Setup(s => s.GetTexture("anim1", default, default)).Returns(texture);
                skin.Raise(s => s.SourceChanged -= null!);
                skin.Raise(s => s.SourceChanged -= null!);
                skin.Verify(s => s.GetTexture("anim2", default, default), Times.Never);
            });

            AddStep("check single refresh and unsubscribe", () =>
            {
                Assert.That(batch.InvalidationID, Is.GreaterThan(previousId));
                skin.Verify(s => s.GetTexture("anim2", default, default), Times.Once);
                parent.Remove(batch, true);
                skin.VerifyRemove(s => s.SourceChanged -= It.IsAny<Action>(), Times.Once);
            });
        }

        [Test]
        public void TestTerminalInvisibleTailTrimming()
        {
            var fadedSprite = new StoryboardSprite(StoryboardElementSource.Beatmap, "dot.png", Anchor.Centre, Vector2.Zero);
            fadedSprite.Commands.AddAlpha(Easing.None, 1000, 2000, 1, 0);
            var loop = fadedSprite.AddLoopingGroup(1000, 100);
            loop.AddX(Easing.None, 0, 1000, 0, 100);

            var timeline = StoryboardTimeline.Compile(new[] { fadedSprite });
            Assert.That(timeline.Elements.Length, Is.EqualTo(1));
            Assert.That(timeline.Elements[0].RenderStartTime, Is.EqualTo(1000));
            Assert.That(timeline.Elements[0].RenderEndTime, Is.EqualTo(2000));

            // Always-invisible sprite is dropped completely at compile time.
            var invisibleSprite = new StoryboardSprite(StoryboardElementSource.Beatmap, "dot.png", Anchor.Centre, Vector2.Zero);
            invisibleSprite.Commands.AddAlpha(Easing.None, 0, 5000, 0, 0);
            var emptyTimeline = StoryboardTimeline.Compile(new[] { invisibleSprite });
            Assert.That(emptyTimeline.Elements.Length, Is.EqualTo(0));
        }

        [Test]
        public void TestAnimationFrameSelection()
        {
            var loopAnim = new StoryboardAnimation(StoryboardElementSource.Beatmap, "f.png", Anchor.Centre, Vector2.Zero, 4, 100, AnimationLoopType.LoopForever);
            loopAnim.Commands.AddAlpha(Easing.None, 1000, 5000, 1, 1);

            var onceAnim = new StoryboardAnimation(StoryboardElementSource.Beatmap, "f.png", Anchor.Centre, Vector2.Zero, 4, 100, AnimationLoopType.LoopOnce);
            onceAnim.Commands.AddAlpha(Easing.None, 1000, 5000, 1, 1);

            var timeline = StoryboardTimeline.Compile(new StoryboardSprite[] { loopAnim, onceAnim });

            // Negative elapsed clamps to frame 0 for both LoopForever and LoopOnce (matching AnimationClockComposite).
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 850).AnimationFrameIndex, Is.EqualTo(0));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 1, 850).AnimationFrameIndex, Is.EqualTo(0));

            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 1000).AnimationFrameIndex, Is.EqualTo(0));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 1150).AnimationFrameIndex, Is.EqualTo(1));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 1399).AnimationFrameIndex, Is.EqualTo(3));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 1450).AnimationFrameIndex, Is.EqualTo(0));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 1650).AnimationFrameIndex, Is.EqualTo(2));

            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 1, 1150).AnimationFrameIndex, Is.EqualTo(1));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 1, 1450).AnimationFrameIndex, Is.EqualTo(3));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 1, 4500).AnimationFrameIndex, Is.EqualTo(3));

            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, 1250, timeline.Textures[0].WithFrameCount(2)).AnimationFrameIndex, Is.Zero);
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 1, 1450, timeline.Textures[0].WithFrameCount(6)).AnimationFrameIndex, Is.EqualTo(4));
        }

        [Test]
        public void TestFractionalFrameBoundaries()
        {
            var animation = new StoryboardAnimation(StoryboardElementSource.Beatmap, "f.png", Anchor.Centre, Vector2.Zero, 12, 1000.0 / 60, AnimationLoopType.LoopForever);
            animation.Commands.AddAlpha(Easing.None, 0, 1000, 1, 1);
            var timeline = StoryboardTimeline.Compile(new[] { animation });
            double boundary = 0;
            for (int i = 0; i < 10; i++)
                boundary += animation.FrameDelay;

            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, Math.BitDecrement(boundary)).AnimationFrameIndex, Is.EqualTo(9));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, boundary).AnimationFrameIndex, Is.EqualTo(10));
            Assert.That(StoryboardTimelineEvaluator.EvaluateFull(timeline, 0, boundary, timeline.Textures[0].WithFrameCount(10)).AnimationFrameIndex, Is.Zero);
        }

        [Test]
        public void TestDifferentialParityAgainstDrawableStoryboardSprite()
        {
            var manualClock = new ManualClock { IsRunning = false };
            var sprites = createParityTestSprites();
            StoryboardTimeline timeline = null!;
            TestDrawableStoryboard uncompiledStoryboard = null!;

            AddStep("setup uncompiled storyboard and compiled timeline", () =>
            {
                var sb = new TestStoryboard();
                var layer = sb.GetLayer("Background");
                foreach (var s in sprites)
                    layer.Add(s);

                timeline = StoryboardTimeline.Compile(sprites);
                uncompiledStoryboard = new TestDrawableStoryboard(sb, useCompiled: false)
                {
                    Clock = new FramedClock(manualClock),
                };

                Child = uncompiledStoryboard;
            });

            // Exercise forward playback, exact boundaries, large forward jumps, and backward rewinds.
            double[] timestamps =
            {
                -100, 0, 100, 250, 499, 500, 750, 999, 1000, 1100, 1250, 1500, 1750, 1999, 2000,
                2250, 2600, 3000, 3500, 4200, 5000, 9999, 15000,
                2600, 1250, 999, 500, 0, 1800, 1000
            };

            foreach (double t in timestamps)
            {
                AddStep($"seek to {t}ms", () => manualClock.CurrentTime = t);
                AddWaitStep("update transforms", 2);
                AddAssert($"compiled matches DrawableStoryboardSprite at {t}ms", () =>
                {
                    var drawables = uncompiledStoryboard.ChildrenOfType<DrawableStoryboardSprite>().ToList();
                    Assert.That(drawables.Count, Is.EqualTo(sprites.Count));
                    Assert.That(timeline.Elements.Length, Is.EqualTo(sprites.Count));

                    for (int i = 0; i < drawables.Count; i++)
                    {
                        var expected = drawables[i];
                        var actual = StoryboardTimelineEvaluator.EvaluateFull(timeline, i, t);

                        bool expectedVisible = t >= expected.LifetimeStart && t < expected.LifetimeEnd && expected.IsPresent;

                        Assert.That(actual.IsPresent, Is.EqualTo(expectedVisible), $"sprite[{i}] IsPresent mismatch at t={t}");

                        if (!expectedVisible)
                            continue;

                        Assert.That(actual.X, Is.EqualTo(expected.X).Within(1e-3f), $"sprite[{i}] X mismatch at t={t}");
                        Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(1e-3f), $"sprite[{i}] Y mismatch at t={t}");
                        Assert.That(actual.Scale, Is.EqualTo(expected.Scale.X).Within(1e-3f), $"sprite[{i}] Scale mismatch at t={t}");
                        Assert.That(actual.VectorScale.X, Is.EqualTo(expected.VectorScale.X).Within(1e-3f), $"sprite[{i}] VectorScale.X mismatch at t={t}");
                        Assert.That(actual.VectorScale.Y, Is.EqualTo(expected.VectorScale.Y).Within(1e-3f), $"sprite[{i}] VectorScale.Y mismatch at t={t}");
                        Assert.That(actual.Rotation, Is.EqualTo(expected.Rotation).Within(1e-3f), $"sprite[{i}] Rotation mismatch at t={t}");
                        Assert.That(actual.Alpha, Is.EqualTo(expected.Alpha).Within(1e-3f), $"sprite[{i}] Alpha mismatch at t={t}");
                        Assert.That(actual.FlipH, Is.EqualTo(expected.FlipH), $"sprite[{i}] FlipH mismatch at t={t}");
                        Assert.That(actual.FlipV, Is.EqualTo(expected.FlipV), $"sprite[{i}] FlipV mismatch at t={t}");
                        Assert.That(actual.Blending, Is.EqualTo(expected.Blending), $"sprite[{i}] Blending mismatch at t={t}");

                        Color4 expectedCol = ((SRGBColour)expected.Colour).SRGB;
                        Assert.That(actual.ColourSrgb.R, Is.EqualTo(expectedCol.R).Within(2e-3f), $"sprite[{i}] R mismatch at t={t}");
                        Assert.That(actual.ColourSrgb.G, Is.EqualTo(expectedCol.G).Within(2e-3f), $"sprite[{i}] G mismatch at t={t}");
                        Assert.That(actual.ColourSrgb.B, Is.EqualTo(expectedCol.B).Within(2e-3f), $"sprite[{i}] B mismatch at t={t}");
                    }

                    return true;
                });
            }
        }

        [Test]
        public void TestMixedLayerPreservesPainterOrder()
        {
            TestDrawableStoryboard compiledStoryboard = null!;

            AddStep("create mixed layer with compiled runs and triggered sprite", () =>
            {
                var sb = new TestStoryboard();
                var layer = sb.GetLayer("Background");

                var s1 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
                s1.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);

                var s2 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
                s2.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);

                var triggered = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
                triggered.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);
                triggered.AddTriggerGroup("Passing", 0, 5000, 0).AddFlipH(Easing.None, 0, 0, true, true);

                var s3 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, Vector2.Zero);
                s3.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);

                layer.Add(s1);
                layer.Add(s2);
                layer.Add(triggered);
                layer.Add(s3);

                compiledStoryboard = new TestDrawableStoryboard(sb, useCompiled: true);
                Child = compiledStoryboard;
            });

            AddAssert("layer splits into batch, triggered drawable, batch in exact order", () =>
            {
                var bgLayer = compiledStoryboard.Children.Single(l => l.Layer.Name == "Background");
                var elements = bgLayer.ChildrenOfType<DrawableStoryboardLayer.LayerElementContainer>().Single().Elements.ToList();

                Assert.That(elements.Count, Is.EqualTo(3));
                Assert.That(elements[0], Is.InstanceOf<CompiledStoryboardSpriteBatch>());
                Assert.That(elements[1], Is.InstanceOf<DrawableStoryboardSprite>());
                Assert.That(elements[2], Is.InstanceOf<CompiledStoryboardSpriteBatch>());
                return true;
            });
        }

        private static List<StoryboardSprite> createParityTestSprites()
        {
            var list = new List<StoryboardSprite>();

            // 0: Eased position, scale, rotation, colour interpolation, alpha overflow flicker.
            var s0 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.TopLeft, new Vector2(10, 20));
            s0.Commands.AddAlpha(Easing.None, 0, 2000, 0.2f, 1.8f);
            s0.Commands.AddX(Easing.OutBounce, 500, 1500, 100, 500);
            s0.Commands.AddY(Easing.OutQuint, 500, 1500, 50, 300);
            s0.Commands.AddScale(Easing.InOutQuad, 0, 2000, 0.5f, 2.0f);
            s0.Commands.AddRotation(Easing.InCubic, 250, 1750, -0.5f, 1.5f);
            s0.Commands.AddColour(Easing.OutSine, 0, 2000, Color4.Red, Color4.CornflowerBlue);
            list.Add(s0);

            // 1: Multi-iteration loop + plain command before loop on same property.
            var s1 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, new Vector2(320, 240));
            s1.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);
            s1.Commands.AddScale(Easing.None, 0, 500, 0.25f, 1.0f);
            var loop1 = s1.AddLoopingGroup(500, 4);
            loop1.AddScale(Easing.OutQuad, 0, 400, 1.0f, 1.5f);
            loop1.AddScale(Easing.InQuad, 400, 1000, 1.5f, 1.0f);
            loop1.AddY(Easing.None, 0, 500, 100, 240);
            loop1.AddY(Easing.None, 500, 1000, 240, 100);
            list.Add(s1);

            // 2: Zero-duration loop with rewind before start time.
            var s2 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, new Vector2(320, 240));
            s2.Commands.AddAlpha(Easing.None, 0, 4000, 1, 1);
            var zeroLoop = s2.AddLoopingGroup(1000, 10000);
            zeroLoop.AddY(Easing.None, 0, 0, 100, 240);
            list.Add(s2);

            // 3: Temporary, back-to-back, and permanent parameter commands (Blending, FlipH, FlipV) + negative VectorScale.
            var s3 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.TopRight, new Vector2(200, 100));
            s3.Commands.AddAlpha(Easing.None, 0, 4000, 1, 1);
            s3.Commands.AddVectorScale(Easing.None, 0, 2000, new Vector2(-1.5f, 1f), new Vector2(1.5f, -1f));
            s3.Commands.AddFlipH(Easing.None, 500, 1000, true, false);
            s3.Commands.AddFlipH(Easing.None, 1000, 2000, true, false); // touching boundary at t=1000
            s3.Commands.AddFlipV(Easing.None, 1000, 1000, true, true);  // permanent
            s3.Commands.AddBlendingParameters(Easing.None, 750, 1750, BlendingParameters.Additive, BlendingParameters.Inherit);
            list.Add(s3);

            // 4: 10,000-iteration loop evaluated far into the future.
            var s4 = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, new Vector2(0, 0));
            s4.Commands.AddAlpha(Easing.None, 0, 20000, 1, 1);
            var longLoop = s4.AddLoopingGroup(200, 10000);
            longLoop.AddX(Easing.None, 0, 60, 10, 90);
            longLoop.AddX(Easing.None, 60, 120, 90, 10);
            list.Add(s4);

            // A later position command interrupts the previous one, even after the second command ends.
            var overlap = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.BottomLeft, Vector2.Zero);
            overlap.Commands.AddScale(Easing.None, 0, 5000, -2, -1);
            overlap.Commands.AddX(Easing.None, 0, 3000, 10, 100);
            overlap.Commands.AddX(Easing.None, 500, 1000, 200, 350);
            overlap.Commands.AddY(Easing.None, 750, 750, 240, 300);
            Assert.That(StoryboardTimeline.CanCompile(overlap), Is.True);
            list.Add(overlap);

            // Scale transforms interpolate in single precision, so the sprite is hidden before the command ends.
            var easedToZero = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, new Vector2(320, 240));
            easedToZero.Commands.AddScale(Easing.OutQuint, 0, 1000, 1, 0);
            list.Add(easedToZero);

            // The combined draw scale underflows to zero even though neither factor is zero.
            var underflow = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.Centre, new Vector2(320, 240));
            underflow.Commands.AddScale(Easing.None, 0, 5000, 1e-30f, 1e-30f);
            underflow.Commands.AddVectorScale(Easing.None, 0, 5000, new Vector2(1e-30f, 1), new Vector2(1e-30f, 1));
            list.Add(underflow);

            // Parameter commands inside a repeating loop apply on every iteration.
            var loopedParameters = new StoryboardSprite(StoryboardElementSource.Beatmap, "test", Anchor.TopLeft, new Vector2(100, 100));
            loopedParameters.Commands.AddAlpha(Easing.None, 0, 5000, 1, 1);
            var parameterLoop = loopedParameters.AddLoopingGroup(500, 3);
            parameterLoop.AddFlipH(Easing.None, 0, 300, true, false);
            parameterLoop.AddBlendingParameters(Easing.None, 500, 600, BlendingParameters.Additive, BlendingParameters.Inherit);
            parameterLoop.AddX(Easing.None, 0, 800, 0, 100);
            Assert.That(StoryboardTimeline.CanCompile(loopedParameters), Is.True);
            list.Add(loopedParameters);

            return list;
        }

        private class CustomStoryboardSprite : StoryboardSprite
        {
            public CustomStoryboardSprite()
                : base(StoryboardElementSource.Beatmap, "custom.png", Anchor.Centre, Vector2.Zero)
            {
            }
        }

        private partial class TestStoryboard : Storyboard
        {
            public override string GetStoragePathFromStoryboardPath(string path) => path;
        }

        private partial class TestDrawableStoryboard : DrawableStoryboard
        {
            protected override bool UseCompiledRendering { get; }

            public TestDrawableStoryboard(Storyboard storyboard, bool useCompiled)
                : base(storyboard)
            {
                UseCompiledRendering = useCompiled;
            }

            protected override IResourceStore<byte[]> CreateResourceLookupStore() => new AlwaysTextureStore();

            private sealed class AlwaysTextureStore : IResourceStore<byte[]>
            {
                private const string test_image = "Resources/Textures/test-image.png";
                private readonly DllResourceStore store = TestResources.GetStore();

                public void Dispose() => store.Dispose();
                public byte[] Get(string name) => store.Get(test_image);
                public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => store.GetAsync(test_image, cancellationToken);
                public Stream GetStream(string name) => store.GetStream(test_image);
                public IEnumerable<string> GetAvailableResources() => store.GetAvailableResources();
            }
        }
    }
}
