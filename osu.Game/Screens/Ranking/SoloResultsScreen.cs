// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.Leaderboards;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Select;

namespace osu.Game.Screens.Ranking
{
    public partial class SoloResultsScreen : ResultsScreen
    {
        private readonly IBindable<LeaderboardScores?> globalScores = new Bindable<LeaderboardScores?>();
        private readonly CancellationTokenSource ppCancellation = new CancellationTokenSource();

        private TaskCompletionSource<LeaderboardScores>? requestTaskSource;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private LeaderboardManager leaderboardManager { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        public SoloResultsScreen(ScoreInfo score)
            : base(score)
        {
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            globalScores.BindTo(leaderboardManager.Scores);
        }

        protected override void Dispose(bool isDisposing)
        {
            ppCancellation.Cancel();
            base.Dispose(isDisposing);

            if (requestTaskSource?.Task.IsCompleted == false)
                requestTaskSource.SetCanceled();
        }

        internal static bool OrdersByPerformance(ScoreInfo score, SomtumCustomRulesets? customRulesets = null) =>
            LeaderboardVariantExtensions.VariantFor(score.Mods) != LeaderboardVariant.Vanilla
            && (score.Ruleset.IsLegacyRuleset()
                || score.Ruleset.IsSpecialRuleset()
                || (customRulesets ?? SomtumCustomRulesets.Current)?.Find(score.Ruleset)?.RanksByPp == true);

        internal static bool IsSamePlay(ScoreInfo a, ScoreInfo b) =>
            a.UserID > 0 && a.UserID == b.UserID
            && a.TotalScore == b.TotalScore
            && a.MaxCombo == b.MaxCombo
            && Precision.AlmostEquals(a.Accuracy, b.Accuracy, 1e-4);

        internal static async Task EnsureScorePerformanceAsync(ScoreInfo score, BeatmapDifficultyCache difficultyCache, CancellationToken cancellationToken)
        {
            if (score.PP.HasValue || score.BeatmapInfo == null)
                return;

            try
            {
                var evalMods = Screens.Play.HUD.LivePerformanceTracker.FilterModsForLivePerformance(score.Mods).ToArray();
                var evalScore = evalMods.Length == score.Mods.Length ? score : score.DeepClone();
                if (!ReferenceEquals(evalScore, score))
                    evalScore.Mods = evalMods;

                var attributes = await difficultyCache.GetDifficultyAsync(score.BeatmapInfo, score.Ruleset, evalMods, cancellationToken).ConfigureAwait(false);
                if (attributes?.DifficultyAttributes == null)
                    return;

                var calculator = Somtum.Plara.PlaraCalculators.CreatePerformanceCalculator(score.Ruleset.CreateInstance());
                if (calculator == null)
                    return;

                var ppResult = await calculator.CalculateAsync(evalScore, attributes.Value.DifficultyAttributes, cancellationToken).ConfigureAwait(false);
                if (ppResult is not Somtum.Plara.PlaraPerformanceAttributes { HasPp: false })
                    score.PP ??= ppResult.Total;
            }
            catch
            {
                // best-effort local pp calculation (e.g. custom/dummy rulesets without difficulty calculator)
            }
        }

        protected override async Task<ScoreInfo[]> FetchScores()
        {
            Debug.Assert(Score != null);

            // sort mode intentionally omitted to default to score - results screen only supports sorting by score, so don't pass any other to avoid confusion
            // somtum.fun: a Relax/Autopilot play is shown beside its own leaderboard (osurx, ...), not the vanilla one,
            // which is ordered by pp only (stable's and lazer's scores there come from two scoring systems).
            // TumThai: a custom ruleset's boards are by score (it has no pp).
            bool byPp = OrdersByPerformance(Score);
            var criteria = new LeaderboardCriteria(
                Score.BeatmapInfo!,
                Score.Ruleset.ForMods(Score.Mods),
                leaderboardManager.CurrentCriteria?.Scope ?? BeatmapLeaderboardScope.Global,
                leaderboardManager.CurrentCriteria?.ExactMods,
                byPp ? LeaderboardSortMode.PerformancePoints : LeaderboardSortMode.Score,
                LeaderboardVariantExtensions.VariantFor(Score.Mods)
            );

            Debug.Assert(requestTaskSource == null || requestTaskSource.Task.IsCompleted);

            requestTaskSource = new TaskCompletionSource<LeaderboardScores>();
            var ppTask = EnsureScorePerformanceAsync(Score, difficultyCache, ppCancellation.Token);
            bool fetchDispatched = false;

            globalScores.BindValueChanged(_ =>
            {
                if (fetchDispatched && globalScores.Value != null && leaderboardManager.CurrentCriteria?.Equals(criteria) == true)
                    requestTaskSource.TrySetResult(globalScores.Value);
            });

            Schedule(() =>
            {
                fetchDispatched = true;
                leaderboardManager.FetchWithCriteria(criteria, forceRefresh: true);
            });

            var result = await requestTaskSource.Task.ConfigureAwait(false);
            await ppTask.ConfigureAwait(false);

            if (result.FailState != null)
            {
                Logger.Log($"Failed to fetch scores (beatmap: {Score.BeatmapInfo}, ruleset: {Score.Ruleset}): {result.FailState}");
                return [];
            }

            // TumThai: the V2 results screen marks a new personal best.
            bool isPersonalBest = Score.UserID == api.LocalUser.Value.OnlineID && result.UserScore != null
                                  && (Score.Equals(result.UserScore) || Score.MatchesOnlineID(result.UserScore));
            Schedule(() => IsPersonalBest.Value = isPersonalBest);

            var clonedScores = result.AllScores.Select(s => s.DeepClone()).ToArray();

            List<ScoreInfo> sortedScores = [];

            foreach (var clonedScore in clonedScores)
            {
                // ensure that we do not double up on the score being presented here.
                // additionally, ensure that the reference that ends up in `sortedScores` is the `Score` reference specifically.
                // this simplifies handling later.
                if (clonedScore.Equals(Score) || clonedScore.MatchesOnlineID(Score) || IsSamePlay(clonedScore, Score))
                {
                    // this is a precautionary guard that prevents `Score` from appearing multiple times in the list.
                    // that can occur in rare cases wherein two local scores have the same online ID but different replay contents
                    // (this is possible e.g. in cases of client-side vs server-side recorded replays, see https://github.com/ppy/osu-server-spectator/issues/193)
                    if (sortedScores.Contains(Score))
                        continue;

                    Score.Position = clonedScore.Position;
                    Score.PP ??= clonedScore.PP;
                    sortedScores.Add(Score);
                }
                else
                {
                    bool isOnlineLeaderboard = criteria.Scope != BeatmapLeaderboardScope.Local;
                    bool samePlayerScoreIsBetter = Score.UserID > 0 && clonedScore.UserID == Score.UserID
                                                   && (byPp ? (clonedScore.PP ?? 0) < (Score.PP ?? 0) : clonedScore.TotalScore < Score.TotalScore);

                    if (isOnlineLeaderboard && samePlayerScoreIsBetter)
                        continue;

                    sortedScores.Add(clonedScore);
                }
            }

            // if we haven't encountered a match for the presented score, we still need to attach it.
            // note that the above block ensuring that the `Score` reference makes it in here makes this valid to write in this way.
            if (!sortedScores.Contains(Score))
                sortedScores.Add(Score);

            sortedScores = byPp
                ? sortedScores.OrderByDescending(s => s.PP ?? 0).ThenBy(s => s.Date).ToList()
                : sortedScores.OrderByTotalScore().ToList();

            int delta = 0;
            bool isPartialLeaderboard = result.IsPartial;

            for (int i = 0; i < sortedScores.Count; i++)
            {
                var sortedScore = sortedScores[i];

                // see `SoloGameplayLeaderboardProvider.sort()` for another place that does the same thing with slight deviations
                // if this code is changed, that code should probably be changed as well

                if (!isPartialLeaderboard)
                    sortedScore.Position = i + 1;
                else
                {
                    if (ReferenceEquals(sortedScore, Score) && sortedScore.Position == null)
                    {
                        int? previousScorePosition = i > 0 ? sortedScores[i - 1].Position : 0;
                        int? nextScorePosition = i < result.TopScores.Count - 1 ? sortedScores[i + 1].Position : null;

                        if (previousScorePosition != null && nextScorePosition != null && previousScorePosition + 1 == nextScorePosition)
                        {
                            sortedScore.Position = previousScorePosition + 1;
                            delta += 1;
                        }
                        else
                            sortedScore.Position = null;
                    }
                    else
                        sortedScore.Position += delta;
                }
            }

            // there's a non-zero chance that the `Score.Position` was mutated above,
            // but that is not actually coupled to `ScorePosition` of the relevant score panel in any way,
            // so ensure that the drawable panel also receives the updated position.
            // note that this is valid to do precisely because we ensured `Score` was in `sortedScores` earlier.
            ScorePanelList.GetPanelForScore(Score).ScorePosition.Value = Score.Position;

            sortedScores.Remove(Score);
            return sortedScores.ToArray();
        }
    }
}
