// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class DifficultyBackwardsCompatTest
    {
        [Test]
        public void TestLegacyDifficultyCalculatorFourArgShim()
        {
            var beatmap = new Beatmap<HitObject>
            {
                HitObjects = { new HitObject { StartTime = 100 } }
            };

            var calc = new LegacyDifficultyCalculator(new TestWorkingBeatmap(beatmap));
            var attrs = calc.Calculate(new Mod[] { new TestDoubleTimeMod() });

            Assert.That(calc.LastClockRate, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(calc.LastHitObjectClockRate, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(calc.LastSkillsClockRate, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(attrs.StarRating, Is.EqualTo(18.51).Within(1e-6));
        }

        [Test]
        public void TestLegacyPerformanceCalculatorTwoArgShim()
        {
            var calc = new LegacyPerformanceCalculator();
            var attrs = calc.Calculate(new ScoreInfo(), new DifficultyAttributes { StarRating = 5.0 });

            Assert.That(attrs.Total, Is.EqualTo(50.0).Within(1e-6));
        }

        [Test]
        public void TestLegacyHitWindowsSetDifficultyShim()
        {
            var hw = new LegacyHitWindows();
            hw.SetDifficulty(7.5);

            Assert.That(hw.WindowFor(HitResult.Great), Is.EqualTo(50.0).Within(1e-6));
        }

        private class TestDoubleTimeMod : ModDoubleTime
        {
        }

        private class TestRuleset : Ruleset
        {
            public override IEnumerable<Mod> GetModsFor(ModType type) => Enumerable.Empty<Mod>();
            public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null) => throw new NotImplementedException();
            public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) => new PassThroughConverter(beatmap);
            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => new LegacyDifficultyCalculator(beatmap);
            public override string Description => string.Empty;
            public override string ShortName => string.Empty;

            private class PassThroughConverter : IBeatmapConverter
            {
                public event Action<HitObject, IEnumerable<HitObject>>? ObjectConverted
                {
                    add { }
                    remove { }
                }

                public IBeatmap Beatmap { get; }
                public PassThroughConverter(IBeatmap beatmap) => Beatmap = beatmap;
                public bool CanConvert() => true;
                public IBeatmap Convert(CancellationToken cancellationToken = default) => Beatmap;
            }
        }

        private class LegacyDifficultyCalculator : DifficultyCalculator
        {
            public double LastClockRate { get; private set; }
            public double LastHitObjectClockRate { get; private set; }
            public double LastSkillsClockRate { get; private set; }

            public LegacyDifficultyCalculator(IWorkingBeatmap beatmap)
                : base(new TestRuleset().RulesetInfo, beatmap)
            {
            }

            protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills, double clockRate)
            {
                LastClockRate = clockRate;
                return new DifficultyAttributes(mods, 12.34 * clockRate);
            }

            protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, double clockRate)
            {
                LastHitObjectClockRate = clockRate;
                return Enumerable.Empty<DifficultyHitObject>();
            }

            protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods, double clockRate)
            {
                LastSkillsClockRate = clockRate;
                return Array.Empty<Skill>();
            }
        }

        private class LegacyPerformanceCalculator : PerformanceCalculator
        {
            public LegacyPerformanceCalculator()
                : base(new TestRuleset())
            {
            }

            protected override PerformanceAttributes CreatePerformanceAttributes(ScoreInfo score, DifficultyAttributes attributes)
                => new PerformanceAttributes { Total = attributes.StarRating * 10.0 };
        }

        private class LegacyHitWindows : HitWindows
        {
            public override double WindowFor(HitResult result) => result == HitResult.Great ? 50.0 : 0.0;
        }
    }
}
