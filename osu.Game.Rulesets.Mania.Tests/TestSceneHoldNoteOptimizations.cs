// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.IO;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Mania.Skinning.Default;
using osu.Game.Rulesets.Mania.Skinning.Legacy;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Timing;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Rulesets.UI.Scrolling.Algorithms;
using osu.Game.Skinning;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Mania.Tests
{
    [HeadlessTest]
    public partial class TestSceneHoldNoteOptimizations : OsuTestScene
    {
        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        [TestCase(ScrollingDirection.Down, false)]
        [TestCase(ScrollingDirection.Up, false)]
        [TestCase(ScrollingDirection.Down, true)]
        [TestCase(ScrollingDirection.Up, true)]
        public void TestDynamicMaskingAndLazySlidingSample(ScrollingDirection direction, bool oldSkin)
        {
            ManualClock clock = null!;
            DrawableHoldNote normalHold = null!;
            DrawableHoldNote shortHold = null!;
            DrawableHoldNote convertedHold = null!;
            Container normalClip = null!;
            Container shortClip = null!;

            AddStep("setup playfield", () =>
            {
                clock = new ManualClock { CurrentTime = 515, IsRunning = true };

                var beatmap = new ManiaBeatmap(new StageDefinition(4))
                {
                    BeatmapInfo =
                    {
                        Ruleset = new ManiaRuleset().RulesetInfo,
                        Difficulty = new BeatmapDifficulty { CircleSize = 4, OverallDifficulty = 5, SliderTickRate = 4 }
                    }
                };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                var n1 = new HoldNote { StartTime = 1000, Duration = 500, Column = 0, PlaySlidingSamples = false };
                var n2 = new HoldNote { StartTime = 1000, Duration = 0, Column = 1, PlaySlidingSamples = false };
                var n3 = new HoldNote { StartTime = 1000, Duration = 500, Column = 2, PlaySlidingSamples = true };

                beatmap.HitObjects.Add(n1);
                beatmap.HitObjects.Add(n2);
                beatmap.HitObjects.Add(n3);

                foreach (var ho in beatmap.HitObjects)
                    ho.ApplyDefaults(beatmap.ControlPointInfo, beatmap.BeatmapInfo.Difficulty);

                var ruleset = new ManiaRuleset();
                var drawableRuleset = (DrawableManiaRuleset)ruleset.CreateDrawableRulesetWith(beatmap);

                var skin = oldSkin ? new AnimatedLegacySkin(skinManager) : new DefaultLegacySkin(skinManager);
                Child = new IsolatedSkinProvidingContainer(skin)
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new RulesetSkinProvidingContainer(ruleset, beatmap, null)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Clock = new FramedClock(clock),
                        Child = drawableRuleset,
                    }
                };

                ((Bindable<ScrollingDirection>)drawableRuleset.ScrollingInfo.Direction).Value = direction;
            });

            AddUntilStep("wait for hold notes alive", () => this.ChildrenOfType<DrawableHoldNote>().Count(h => h.IsAlive) == 3);

            AddStep("locate hold notes", () =>
            {
                var holds = this.ChildrenOfType<DrawableHoldNote>().Where(h => h.IsAlive).ToList();
                normalHold = holds.Single(h => h.HitObject.Column == 0);
                shortHold = holds.Single(h => h.HitObject.Column == 1);
                convertedHold = holds.Single(h => h.HitObject.Column == 2);

                normalClip = normalHold.ChildrenOfType<Container>().First();
                shortClip = shortHold.ChildrenOfType<Container>().First();
            });

            AddAssert("unheld normal hold note is unmasked", () => normalClip.Masking, () => Is.False);
            AddAssert("zero-length hold note enables masking", () => shortClip.Masking, () => Is.True);
            AddAssert("native hold note skips sliding sample", () => normalHold.ChildrenOfType<PausableSkinnableSound>().Any(sound => sound.Looping), () => Is.False);
            AddAssert("converted hold note creates sliding sample", () => convertedHold.ChildrenOfType<PausableSkinnableSound>().Any(sound => sound.Looping), () => Is.True);

            AddAssert("body texture matches skin version", () =>
            {
                var bodyPiece = normalHold.ChildrenOfType<LegacyBodyPiece>().Single();
                var sprite = bodyPiece.ChildrenOfType<Sprite>().First();
                return sprite.Texture.WrapModeS == WrapMode.ClampToEdge
                       && sprite.Texture.WrapModeT == WrapMode.ClampToEdge
                       && sprite.TextureRelativeSizeAxes == (oldSkin ? Axes.Both : Axes.X)
                       && sprite.TextureRectangle.Height == (oldSkin ? 1 : 32800);
            });

            if (oldSkin)
            {
                AddAssert("unheld animation stays on its first frame", () =>
                    normalHold.ChildrenOfType<LegacyBodyPiece>().Single().ChildrenOfType<TextureAnimation>().Single().PlaybackPosition, () => Is.Zero);
            }

            AddStep("advance clock to head start time", () => clock.CurrentTime = 1000);

            AddStep("hit normal hold note head", () =>
            {
                var state = GetContainingInputManager()!.CurrentState;
                normalHold.OnPressed(new KeyBindingPressEvent<ManiaAction>(state, ManiaAction.Key1));
                shortHold.OnPressed(new KeyBindingPressEvent<ManiaAction>(state, ManiaAction.Key2));
                shortHold.OnReleased(new KeyBindingReleaseEvent<ManiaAction>(state, ManiaAction.Key2));
                Assert.That(shortHold.Tail.IsHit, Is.True);
            });

            AddAssert("head judged as hit", () => normalHold.Head.IsHit, () => Is.True);

            AddStep("advance mid-hold", () => clock.CurrentTime = 1200);
            AddAssert("held note enables masking", () => normalClip.Masking, () => Is.True);

            AddAssert("head stays on the hit target while the tail scrolls", () =>
            {
                float headEdge = direction == ScrollingDirection.Down ? normalHold.Head.DrawHeight : 0;
                float tailEdge = direction == ScrollingDirection.Down ? normalHold.Tail.DrawHeight : 0;
                float head = normalHold.ToLocalSpace(normalHold.Head.ToScreenSpace(new Vector2(0, headEdge))).Y;
                float tail = normalHold.ToLocalSpace(normalHold.Tail.ToScreenSpace(new Vector2(0, tailEdge))).Y;
                float origin = direction == ScrollingDirection.Down ? normalHold.DrawHeight : 0;
                return Math.Abs(head - origin + normalHold.Y) < 0.01 && Math.Abs(tail - (normalHold.DrawHeight - origin)) < 0.01;
            });

            AddStep("rewind before start time", () => clock.CurrentTime = 800);
            AddAssert("rewound unheld note disables masking again", () => normalClip.Masking, () => Is.False);
        }

        [Test]
        public void TestSharedColumnLegacyHoldLightLifecycle()
        {
            Column column = null!;
            object owner1 = new object();
            object owner2 = new object();
            SwappableSkinContainer skinContainer = null!;

            AddStep("setup column with legacy skin", () =>
            {
                var beatmap = new ManiaBeatmap(new StageDefinition(4))
                {
                    BeatmapInfo = { Ruleset = new ManiaRuleset().RulesetInfo }
                };
                var ruleset = new ManiaRuleset();

                Child = skinContainer = new SwappableSkinContainer(new DefaultLegacySkin(skinManager))
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new RulesetSkinProvidingContainer(ruleset, beatmap, null)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = new TestScrollingContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = column = new Column(0, false)
                            {
                                Action = { Value = ManiaAction.Key1 }
                            }
                        }
                    }
                };
            });

            int baselineTopLevelCount = 0;

            AddUntilStep("column loaded", () => column.IsLoaded);
            AddStep("record baseline top-level count", () => baselineTopLevelCount = column.TopLevelContainer.Count);
            AddAssert("hold light created lazily (only explosions proxy before hold)", () => baselineTopLevelCount, () => Is.EqualTo(1));

            AddStep("activate owner1", () => column.SetLegacyHoldLight(owner1, true));
            AddAssert("single shared light attached", () => column.TopLevelContainer.Count, () => Is.EqualTo(baselineTopLevelCount + 1));

            AddStep("activate owner2 while owner1 active", () => column.SetLegacyHoldLight(owner2, true));
            AddAssert("still single shared light", () => column.TopLevelContainer.Count, () => Is.EqualTo(baselineTopLevelCount + 1));

            AddStep("deactivate owner1 (owner2 still active)", () => column.SetLegacyHoldLight(owner1, false));
            AddWaitStep("wait past fadeout duration", 5);
            AddAssert("light remains attached while owner2 active", () => column.TopLevelContainer.Count, () => Is.EqualTo(baselineTopLevelCount + 1));

            AddStep("deactivate owner2", () => column.SetLegacyHoldLight(owner2, false));
            AddUntilStep("light detaches after last owner releases", () => column.TopLevelContainer.Count == baselineTopLevelCount);

            AddStep("reactivate owner1 then swap skin", () =>
            {
                column.SetLegacyHoldLight(owner1, true);
                skinContainer.Swap(new DefaultLegacySkin(skinManager));
            });
            AddAssert("light cleared on skin change", () => column.TopLevelContainer.Count, () => Is.EqualTo(baselineTopLevelCount));
        }

        [Test]
        public void TestDefaultBodyPieceReusesForegroundOnRecycle()
        {
            DefaultBodyPiece bodyPiece = null!;
            Drawable? foregroundBefore = null;

            AddStep("create default body piece", () =>
            {
                Child = bodyPiece = new DefaultBodyPiece
                {
                    Size = new Vector2(50, 200),
                };
            });

            AddUntilStep("body piece loaded", () => bodyPiece.IsLoaded);
            AddStep("capture foreground and recycle", () =>
            {
                foregroundBefore = bodyPiece.ChildrenOfType<BufferedContainer>().FirstOrDefault();
                bodyPiece.Recycle();
            });

            AddAssert("same foreground buffered container reused after Recycle", () =>
                foregroundBefore != null && ReferenceEquals(foregroundBefore, bodyPiece.ChildrenOfType<BufferedContainer>().FirstOrDefault()));
        }

        [Test]
        public void TestSequentialScrollAlgorithmCacheParity()
        {
            var controlPoints = new BindableList<MultiplierControlPoint>
            {
                new MultiplierControlPoint(0) { TimingPoint = new TimingControlPoint { BeatLength = 500 }, EffectPoint = new EffectControlPoint { ScrollSpeed = 1.0 } },
                new MultiplierControlPoint(1000) { TimingPoint = new TimingControlPoint { BeatLength = 400 }, EffectPoint = new EffectControlPoint { ScrollSpeed = 1.5 } },
                new MultiplierControlPoint(2500) { TimingPoint = new TimingControlPoint { BeatLength = 600 }, EffectPoint = new EffectControlPoint { ScrollSpeed = 0.75 } },
                new MultiplierControlPoint(4000) { TimingPoint = new TimingControlPoint { BeatLength = 500 }, EffectPoint = new EffectControlPoint { ScrollSpeed = 2.0 } },
            };

            var empty = new SequentialScrollAlgorithm([]);
            Assert.That(empty.TimeAt(empty.PositionAt(1250, 500, 1000, 768), 500, 1000, 768), Is.EqualTo(1250));

            var cached = new SequentialScrollAlgorithm(controlPoints);
            var reference = new SequentialScrollAlgorithm(controlPoints);

            double[] queryTimes = { -500, 0, 500, 1000, 1250, 2499, 2500, 3100, 4000, 5500, 1250, 500 };

            foreach (double currentTime in queryTimes)
            {
                foreach (double objTime in queryTimes)
                {
                    double timeRange = currentTime < 2500 ? 1000 : 1500;
                    reference.Reset();
                    float posCached = cached.PositionAt(objTime, currentTime, timeRange, 768);
                    float posRef = reference.PositionAt(objTime, currentTime, timeRange, 768);
                    Assert.That(posCached, Is.EqualTo(posRef).Within(1e-4f));
                }
            }
        }

        [Test]
        public void TestHitObjectContainerZeroAllocOrderHelpers()
        {
            var container = new HitObjectContainer();
            var h1 = new TestDrawableHitObject(new HoldNote { StartTime = 1000, Duration = 200 });
            var h2 = new TestDrawableHitObject(new Note { StartTime = 1000 });
            var h3 = new TestDrawableHitObject(new Note { StartTime = 1500 });

            AddStep("add hit objects out of order", () =>
            {
                Child = new Container
                {
                    Clock = new FramedClock(new ManualClock { CurrentTime = 1000 }),
                    Child = container,
                };
                container.Add(h3);
                container.Add(h1);
                container.Add(h2);
            });

            AddUntilStep("all alive", () => container.AliveObjects.Count() == 3);

            AddAssert("GetNextAliveObject matches OrderBy(StartTime) sequence", () =>
            {
                var ordered = container.AliveObjects.ToList();
                return ReferenceEquals(container.GetNextAliveObject(ordered[0]), ordered[1])
                       && ReferenceEquals(container.GetNextAliveObject(ordered[1]), ordered[2])
                       && container.GetNextAliveObject(ordered[2]) == null;
            });

            AddAssert("CollectAliveObjectsEndingBefore matches AliveObjects.TakeWhile across boundaries", () =>
            {
                var results = new List<DrawableHitObject>();

                foreach (double targetTime in new[] { 900.0, 1000.0, 1199.0, 1200.0, 1201.0, 1500.0, 1501.0 })
                {
                    var expected = container.AliveObjects.TakeWhile(h => h.HitObject.GetEndTime() < targetTime).ToList();
                    container.CollectAliveObjectsEndingBefore(targetTime, results);

                    if (!results.SequenceEqual(expected))
                        return false;
                }

                return true;
            });
        }

        private class AnimatedLegacySkin : DefaultLegacySkin
        {
            public AnimatedLegacySkin(IStorageResourceProvider resources)
                : base(resources)
            {
                using var stream = new MemoryStream("[General]\nVersion: 2.4\n"u8.ToArray());
                ParseConfigurationStream(new LegacySkinDecoder(), stream);
            }

            public override Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT)
                => base.GetTexture(componentName is "mania-note1L-0" or "mania-note1L-1" ? "mania-note1" : componentName, wrapModeS, wrapModeT);
        }

        private partial class TestDrawableHitObject : DrawableHitObject
        {
            public TestDrawableHitObject(HitObject hitObject)
                : base(hitObject)
            {
            }

            protected override double InitialLifetimeOffset => 1000;

            protected override void UpdateInitialTransforms()
            {
                base.UpdateInitialTransforms();
                LifetimeStart = double.NegativeInfinity;
                LifetimeEnd = double.PositiveInfinity;
            }
        }

        private partial class TestScrollingContainer : Container, IScrollingInfo
        {
            public IBindable<ScrollingDirection> Direction { get; } = new Bindable<ScrollingDirection>(ScrollingDirection.Down);
            public IBindable<double> TimeRange { get; } = new Bindable<double>(1000);
            public IBindable<IScrollAlgorithm> Algorithm { get; } = new Bindable<IScrollAlgorithm>(new ConstantScrollAlgorithm());

            private readonly StageDefinition stageDefinition = new StageDefinition(4);

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var deps = new DependencyContainer(base.CreateChildDependencies(parent));
                deps.CacheAs<IScrollingInfo>(this);
                deps.Cache(stageDefinition);
                return deps;
            }
        }

        private partial class IsolatedSkinProvidingContainer : SkinProvidingContainer
        {
            protected override bool AllowFallingBackToParent => false;

            public IsolatedSkinProvidingContainer(ISkin? skin)
                : base(skin)
            {
            }
        }

        private partial class SwappableSkinContainer : SkinProvidingContainer
        {
            protected override bool AllowFallingBackToParent => false;

            public SwappableSkinContainer(ISkin skin)
                : base(skin)
            {
            }

            public void Swap(ISkin skin)
            {
                SetSources(new[] { skin });
                TriggerSourceChanged();
            }
        }
    }
}
