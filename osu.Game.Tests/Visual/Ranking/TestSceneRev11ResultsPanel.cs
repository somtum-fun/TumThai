// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Ranking.Expanded;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.Ranking
{
    public partial class TestSceneRev11ResultsPanel : OsuTestScene
    {
        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private Rev11ResultsPanel panel = null!;

        [TestCase(985_420L, true)]
        [TestCase(76_630_117L, true)]
        [TestCase(987_654_321L, true)]
        [TestCase(987_654_321L, false)]
        public void TestClassicScoreDoesNotOverlapFlair(long classicScore, bool fullCombo)
        {
            AddStep("use classic scoring", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.Classic));

            AddStep($"show rev11 panel ({classicScore:N0}, fc={fullCombo})", () =>
            {
                var score = TestResources.CreateTestScoreInfo();
                score.TotalScore = classicScore;
                score.LegacyTotalScore = classicScore;
                score.TotalScoreWithoutMods = classicScore;
                score.Accuracy = fullCombo ? 1 : 0.95;
                score.Rank = fullCombo ? ScoreRank.X : ScoreRank.A;
                score.MaxCombo = fullCombo ? score.GetMaximumAchievableCombo() : score.GetMaximumAchievableCombo() - 5;

                foreach (var k in score.Statistics.Keys.ToList())
                {
                    if (k.BreaksCombo() || k.IsMiss())
                        score.Statistics[k] = fullCombo ? 0 : 1;
                }

                Child = panel = new Rev11ResultsPanel(score);
            });

            AddUntilStep("wait for score counter layout", () => panel.ChildrenOfType<TotalScoreCounter>().SingleOrDefault()?.DrawWidth > 0);

            AddStep("verify score counter and flair layout", () =>
            {
                var counter = panel.ChildrenOfType<TotalScoreCounter>().Single();
                var flair = panel.ChildrenOfType<V2ScoreFlair>().Single();
                float counterRight = counter.X + counter.DrawWidth * counter.Scale.X;

                if (fullCombo)
                {
                    Assert.That(flair.Alpha, Is.GreaterThan(0f));
                    Assert.That(counterRight, Is.LessThanOrEqualTo(66f + 650.5f));
                    Assert.That(flair.X, Is.GreaterThanOrEqualTo(counterRight + 45f));
                    Assert.That(flair.X, Is.LessThanOrEqualTo(788f));
                }
                else
                {
                    Assert.That(flair.Alpha, Is.EqualTo(0f));
                    Assert.That(counterRight, Is.LessThanOrEqualTo(66f + 720.5f));
                }
            });

            AddStep("restore standardised scoring", () => config.SetValue(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised));
        }
    }
}
