// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Beatmaps;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Difficulty
{
    public abstract class PerformanceCalculator
    {
        protected readonly Ruleset Ruleset;

        protected PerformanceCalculator(Ruleset ruleset)
        {
            Ruleset = ruleset;
        }

        public Task<PerformanceAttributes> CalculateAsync(IScoreInfo score, DifficultyAttributes attributes, CancellationToken cancellationToken)
            => Task.Run(() => Calculate(score, attributes), cancellationToken);

        public Task<PerformanceAttributes> CalculateAsync(ScoreInfo score, DifficultyAttributes attributes, CancellationToken cancellationToken)
            => CalculateAsync((IScoreInfo)score, attributes, cancellationToken);

        public PerformanceAttributes Calculate(IScoreInfo score, DifficultyAttributes attributes)
        {
            if (score is ScoreInfo scoreInfo)
                return Calculate(scoreInfo, attributes);

            return CreatePerformanceAttributes(score, score.Mods.Select(m => m.ToMod(Ruleset)).ToArray(), attributes);
        }

        /// <summary>
        /// Backwards-compatibility virtual entry point for custom rulesets compiled against <see cref="ScoreInfo"/>.
        /// </summary>
        public virtual PerformanceAttributes Calculate(ScoreInfo score, DifficultyAttributes attributes)
            => CreatePerformanceAttributes(score, score.Mods.Select(m => m.ToMod(Ruleset)).ToArray(), attributes);

        public PerformanceAttributes Calculate(IScoreInfo score, IWorkingBeatmap beatmap)
        {
            var mods = score.Mods.Select(mod => mod.ToMod(Ruleset));
            return Calculate(score, Somtum.Plara.PlaraCalculators.CreateDifficultyCalculator(Ruleset, beatmap).Calculate(mods));
        }

        public PerformanceAttributes Calculate(ScoreInfo score, IWorkingBeatmap beatmap)
            => Calculate((IScoreInfo)score, beatmap);

        /// <summary>
        /// Creates <see cref="PerformanceAttributes"/> to describe a score's performance.
        /// </summary>
        /// <param name="score">The score to create the attributes for.</param>
        /// <param name="mods">The instantiated mods for the score.</param>
        /// <param name="attributes">The difficulty attributes for the beatmap relating to the score.</param>
        protected virtual PerformanceAttributes CreatePerformanceAttributes(IScoreInfo score, Mod[] mods, DifficultyAttributes attributes)
            => CreatePerformanceAttributes(score as ScoreInfo ?? toLegacyScoreInfo(score, mods), attributes);

        /// <summary>
        /// Backwards-compatibility shim for custom rulesets compiled against the 2-parameter signature.
        /// </summary>
        protected virtual PerformanceAttributes CreatePerformanceAttributes(ScoreInfo score, DifficultyAttributes attributes)
            => new PerformanceAttributes();

        private ScoreInfo toLegacyScoreInfo(IScoreInfo score, Mod[] mods)
        {
            if (score is SoloScoreInfo soloScore)
            {
                var info = soloScore.ToScoreInfo(mods, score.Beatmap);
                info.Ruleset = Ruleset.RulesetInfo;
                return info;
            }

            var beatmapInfo = score.Beatmap as BeatmapInfo ?? new BeatmapInfo
            {
                OnlineID = score.Beatmap?.OnlineID ?? -1,
                Difficulty = score.Beatmap?.Difficulty != null ? new BeatmapDifficulty(score.Beatmap.Difficulty) : new BeatmapDifficulty(),
            };

            return new ScoreInfo(beatmapInfo, Ruleset.RulesetInfo)
            {
                OnlineID = score.OnlineID,
                LegacyOnlineID = score.LegacyOnlineID,
                IsLegacyScore = score.IsLegacyScore,
                LegacyTotalScore = (score as ScoreInfo)?.LegacyTotalScore,
                TotalScore = score.TotalScore,
                MaxCombo = score.MaxCombo,
                Accuracy = score.Accuracy,
                Date = score.Date,
                PP = score.PP,
                Rank = score.Rank,
                Mods = mods,
                Statistics = score.Statistics.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
                MaximumStatistics = score.MaximumStatistics.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            };
        }
    }
}
