// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Skinning.Argon;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Osu.Tests
{
    [HeadlessTest]
    public partial class TestSceneHitCircleKiaiOptimisation : OsuTestScene
    {
        [Test]
        public void TestKiaiFlashOmittedWhenBeatmapHasNoKiai()
        {
            BeatmapHostContainer host = null!;

            AddStep("create hitcircle pieces under non-kiai beatmap", () =>
            {
                var nonKiaiBeatmap = new Beatmap();
                nonKiaiBeatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                Child = host = new BeatmapHostContainer(nonKiaiBeatmap);
            });

            AddUntilStep("pieces loaded", () => host.ArgonPiece.IsLoaded && host.DefaultPiece.IsLoaded && host.ApproachCircle.IsLoaded);
            AddAssert("Argon piece skipped KiaiFlash and masking",
                () => !host.ArgonPiece.ChildrenOfType<KiaiFlash>().Any()
                      && host.ArgonPiece.ChildrenOfType<CircularContainer>().All(c => c is Circle || c is RingPiece || !c.Masking));
            AddAssert("Default piece skipped KiaiFlash", () => !host.DefaultPiece.ChildrenOfType<KiaiFlash>().Any());
        }

        [Test]
        public void TestKiaiFlashCreatedWhenBeatmapHasKiai()
        {
            BeatmapHostContainer host = null!;

            AddStep("create hitcircle pieces under kiai beatmap", () =>
            {
                var kiaiBeatmap = new Beatmap();
                kiaiBeatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                kiaiBeatmap.ControlPointInfo.Add(1000, new EffectControlPoint { KiaiMode = true });

                Child = host = new BeatmapHostContainer(kiaiBeatmap);
            });

            AddUntilStep("pieces loaded", () => host.ArgonPiece.IsLoaded && host.DefaultPiece.IsLoaded);
            AddAssert("Argon piece created KiaiFlash", () => host.ArgonPiece.ChildrenOfType<KiaiFlash>().Count() == 1);
            AddAssert("Default piece created KiaiFlash", () => host.DefaultPiece.ChildrenOfType<KiaiFlash>().Count() == 1);
        }

        private partial class BeatmapHostContainer : Container
        {
            [Cached(typeof(IBeatmap))]
            private readonly IBeatmap beatmap;

            [Cached(typeof(DrawableHitObject))]
            private readonly DrawableHitCircle drawableHitCircle;

            public ArgonMainCirclePiece ArgonPiece { get; private set; } = null!;
            public CirclePiece DefaultPiece { get; private set; } = null!;
            public DefaultApproachCircle ApproachCircle { get; private set; } = null!;

            public override bool RemoveCompletedTransforms => false;

            public BeatmapHostContainer(IBeatmap beatmap)
            {
                this.beatmap = beatmap;
                RelativeSizeAxes = Axes.Both;

                var hitCircle = new HitCircle { StartTime = 1000 };
                hitCircle.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
                drawableHitCircle = new DrawableHitCircle(hitCircle);
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Children = new Drawable[]
                {
                    drawableHitCircle,
                    ArgonPiece = new ArgonMainCirclePiece(true),
                    DefaultPiece = new CirclePiece(),
                    ApproachCircle = new DefaultApproachCircle(),
                };
            }
        }
    }
}
