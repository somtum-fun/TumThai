// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play.HUD;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// somtum.fun: pre-play PP estimate helper, compact title-wedge pill, and website-style PP calculator card in Song Select's Details tab.
    /// Automatically tracks the player's selected ruleset, mods, and mod settings (DT/HT rate, DA stats, RX/AP, CL, DR, and Pla-ra v2 custom rulesets).
    /// </summary>
    public static class SongSelectPerformancePreview
    {
        public static readonly double[] DefaultAccuracies = { 0.95, 0.97, 0.98, 0.99, 1.0 };

        public readonly record struct Estimate(
            double Pp100,
            double? Pp99,
            double? Pp98,
            double? Pp95,
            bool GrantsRankedPp);

        public readonly record struct AccuracyResult(
            double Accuracy,
            double? Pp,
            bool IsCustom);

        public sealed record CalculatorResult(
            double Stars,
            int MaxCombo,
            int ObjectCount,
            bool IsCustomRuleset,
            bool GrantsRankedPp,
            double? MaxAchievableAccuracy,
            IReadOnlyList<AccuracyResult> Results);

        /// <summary>
        /// Computes 100% / 99% / 98% / 95% 0-miss PP estimates from an already-computed <see cref="StarDifficulty"/>.
        /// Safe to call on a background worker thread.
        /// </summary>
        public static Estimate? Compute(
            WorkingBeatmap working,
            RulesetInfo rulesetInfo,
            IReadOnlyList<Mod> activeMods,
            StarDifficulty starDifficulty,
            BeatmapDifficultyCache? difficultyCache = null,
            CancellationToken cancellationToken = default)
        {
            var calc = ComputeCalculator(working, rulesetInfo, activeMods, starDifficulty, misses: 0, customAccuracy: null, difficultyCache, cancellationToken);
            if (calc == null || calc.Results.Count == 0)
                return null;

            double? findAt(double target)
            {
                foreach (var r in calc.Results)
                {
                    if (Math.Abs(r.Accuracy - target) < 0.0045)
                        return r.Pp;
                }

                return null;
            }

            double? pp100 = findAt(1.0) ?? calc.Results[^1].Pp;
            if (pp100 is not double maxPp || !double.IsFinite(maxPp) || maxPp < 0.5)
                return null;

            return new Estimate(
                maxPp,
                findAt(0.99),
                findAt(0.98),
                findAt(0.95),
                calc.GrantsRankedPp);
        }

        /// <summary>
        /// Computes the full website-style PP calculator table (<c>95% / 97% / 98% / 99% / 100%</c> plus optional custom accuracy and misses)
        /// for the active beatmap, ruleset, and mod configuration. Safe to call on a background worker thread.
        /// </summary>
        public static CalculatorResult? ComputeCalculator(
            WorkingBeatmap working,
            RulesetInfo rulesetInfo,
            IReadOnlyList<Mod> activeMods,
            StarDifficulty starDifficulty,
            int misses = 0,
            double? customAccuracy = null,
            BeatmapDifficultyCache? difficultyCache = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (working.BeatmapInfo == null)
                return null;

            // The title and details panel request the same default table concurrently.
            // Keep one result per working beatmap, without retaining discarded maps.
            if (misses != 0 || customAccuracy != null)
                return calculate(working, rulesetInfo, activeMods, starDifficulty, misses, customAccuracy, difficultyCache, cancellationToken);

            var slot = previews.GetValue(working, static _ => new PreviewSlot());
            lock (slot)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool ranked = working.BeatmapInfo.Status.GrantsPerformancePoints();
                if (slot.Result != null && slot.Difficulty == starDifficulty && slot.Ranked == ranked
                    && slot.Lookup.Ruleset.Equals(rulesetInfo) && slot.Cache == difficultyCache
                    && slot.Lookup.OrderedMods.SequenceEqual(activeMods.OrderBy(m => m.Acronym)))
                    return slot.Result;

                var result = calculate(working, rulesetInfo, activeMods, starDifficulty, misses, customAccuracy, difficultyCache, cancellationToken);
                if (result != null)
                {
                    slot.Lookup = new BeatmapDifficultyCache.DifficultyCacheLookup(working.BeatmapInfo, rulesetInfo, activeMods);
                    slot.Difficulty = starDifficulty;
                    slot.Ranked = ranked;
                    slot.Cache = difficultyCache;
                    slot.Result = result;
                }

                return result;
            }
        }

        private static readonly ConditionalWeakTable<WorkingBeatmap, PreviewSlot> previews = new ConditionalWeakTable<WorkingBeatmap, PreviewSlot>();

        private sealed class PreviewSlot
        {
            public BeatmapDifficultyCache.DifficultyCacheLookup Lookup;
            public StarDifficulty Difficulty;
            public bool Ranked;
            public BeatmapDifficultyCache? Cache;
            public CalculatorResult? Result;
        }

        private static CalculatorResult? calculate(WorkingBeatmap working, RulesetInfo rulesetInfo, IReadOnlyList<Mod> activeMods,
                                                   StarDifficulty starDifficulty, int misses, double? customAccuracy,
                                                   BeatmapDifficultyCache? difficultyCache, CancellationToken cancellationToken)
        {
            Mod[] effectiveMods = LivePerformanceTracker.FilterModsForLivePerformance(activeMods)
                                                        .Select(m => m.DeepClone())
                                                        .ToArray();

            bool hadAutoplayOrCinema = effectiveMods.Length != activeMods.Count;
            StarDifficulty effectiveDifficulty = starDifficulty;

            if (hadAutoplayOrCinema && difficultyCache != null)
            {
                var stripped = difficultyCache.GetDifficultyAsync(working.BeatmapInfo, rulesetInfo, effectiveMods, cancellationToken).GetAwaiter().GetResult();
                if (stripped.HasValue)
                    effectiveDifficulty = stripped.Value;
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (effectiveDifficulty.PerformanceAttributes is Somtum.Plara.PlaraPerformanceAttributes { HasPp: false })
                return null;

            double baseMaxPp = effectiveDifficulty.PerformanceAttributes?.Total ?? 0;
            if (!double.IsFinite(baseMaxPp) || baseMaxPp < 0.5)
                return null;

            var ruleset = rulesetInfo.CreateInstance();
            bool grantsRankedPp = working.BeatmapInfo.Status.GrantsPerformancePoints()
                                  && !hadAutoplayOrCinema
                                  && areModsRankedOnSomtum(rulesetInfo, effectiveMods);

            double? clampedCustom = customAccuracy.HasValue
                ? Math.Clamp(customAccuracy.Value, 0.50, 1.0)
                : null;

            List<double> targetAccuracies = new List<double>(DefaultAccuracies);
            if (clampedCustom is double cAcc && targetAccuracies.All(a => Math.Abs(a - cAcc) >= 1e-4))
            {
                targetAccuracies.Add(cAcc);
                targetAccuracies.Sort();
            }

            bool matchesCustom(double acc) => clampedCustom is double target && Math.Abs(acc - target) < 1e-4;

            // Fast closed-form path for Pla-ra v2 custom rulesets (touhosu, sentakki, osu!space, etc.).
            if (Somtum.Plara.PlaraCalculators.ProfileFor(ruleset) is { } profile)
            {
                int objects = effectiveDifficulty.DifficultyAttributes is Somtum.Plara.PlaraDifficultyAttributes plara && plara.ObjectCount > 0
                    ? plara.ObjectCount
                    : Math.Max(1, working.BeatmapInfo.TotalObjectCount);
                int clampedMisses = Math.Clamp(misses, 0, objects);
                double maxAcc = objects > 0 ? Math.Clamp((double)(objects - clampedMisses) / objects, 0.0, 1.0) : 1.0;
                string[] acronyms = effectiveMods.Select(m => m.Acronym).ToArray();

                var results = new List<AccuracyResult>(targetAccuracies.Count);
                var seenAcc = new HashSet<int>();

                foreach (double reqAcc in targetAccuracies)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double effAcc = Math.Min(reqAcc, maxAcc);
                    int key = (int)Math.Round(effAcc * 10000);
                    bool isCustomEntry = matchesCustom(reqAcc) || (clampedCustom is double custom && custom > maxAcc && key == (int)Math.Round(maxAcc * 10000));

                    if (!seenAcc.Add(key))
                    {
                        if (isCustomEntry && results.Count > 0)
                            results[^1] = results[^1] with { IsCustom = true };
                        continue;
                    }

                    double? pp = Somtum.Plara.PlaraPerformanceCalculator.Calculate(profile, effectiveDifficulty.Stars, objects, effAcc, clampedMisses, acronyms);
                    results.Add(new AccuracyResult(effAcc, pp is double pv && double.IsFinite(pv) && pv >= 0 ? pv : null, isCustomEntry));
                }

                return new CalculatorResult(
                    effectiveDifficulty.Stars,
                    objects,
                    objects,
                    IsCustomRuleset: true,
                    GrantsRankedPp: grantsRankedPp,
                    MaxAchievableAccuracy: clampedMisses > 0 ? maxAcc : null,
                    Results: results);
            }

            int fallbackObjects = Math.Max(1, working.BeatmapInfo.TotalObjectCount);

            if (effectiveDifficulty.DifficultyAttributes == null)
            {
                return new CalculatorResult(
                    effectiveDifficulty.Stars,
                    effectiveDifficulty.DifficultyAttributes?.MaxCombo ?? fallbackObjects,
                    fallbackObjects,
                    IsCustomRuleset: false,
                    GrantsRankedPp: grantsRankedPp,
                    MaxAchievableAccuracy: null,
                    Results: new[] { new AccuracyResult(1.0, baseMaxPp, matchesCustom(1.0)) });
            }

            var calculator = Somtum.Plara.PlaraCalculators.CreatePerformanceCalculator(ruleset);
            if (calculator == null)
            {
                return new CalculatorResult(
                    effectiveDifficulty.Stars,
                    effectiveDifficulty.DifficultyAttributes.MaxCombo,
                    fallbackObjects,
                    IsCustomRuleset: false,
                    GrantsRankedPp: grantsRankedPp,
                    MaxAchievableAccuracy: null,
                    Results: new[] { new AccuracyResult(1.0, baseMaxPp, matchesCustom(1.0)) });
            }

            try
            {
                var playable = working.GetPlayableBeatmap(rulesetInfo, effectiveMods, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                ScoreProcessor processor = ruleset.CreateScoreProcessor();
                processor.Mods.Value = effectiveMods;
                processor.ApplyBeatmap(playable);

                var maxStats = processor.MaximumStatistics;
                int maxCombo = processor.MaximumCombo > 0 ? processor.MaximumCombo : Math.Max(1, effectiveDifficulty.DifficultyAttributes.MaxCombo);
                int primaryObjects = getPrimaryObjectCount(rulesetInfo.OnlineID, maxStats, playable.HitObjects.Count);
                int clampedMisses = Math.Clamp(misses, 0, primaryObjects);

                var results = new List<AccuracyResult>(targetAccuracies.Count);
                var seenKeys = new HashSet<string>(StringComparer.Ordinal);
                double? maxAchievable = null;

                foreach (double reqAcc in targetAccuracies)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var sim = simulateScoreAtAccuracy(
                        calculator,
                        working.BeatmapInfo,
                        rulesetInfo,
                        effectiveMods,
                        effectiveDifficulty.DifficultyAttributes,
                        maxStats,
                        maxCombo,
                        reqAcc,
                        clampedMisses);

                    if (clampedMisses > 0 && (maxAchievable == null || sim.ActualAccuracy > maxAchievable.Value))
                        maxAchievable = sim.ActualAccuracy;

                    bool isCustomEntry = matchesCustom(reqAcc);

                    if (!seenKeys.Add(sim.DedupeKey))
                    {
                        if (isCustomEntry && results.Count > 0)
                            results[^1] = results[^1] with { IsCustom = true };
                        continue;
                    }

                    double displayAccuracy = clampedMisses == 0 ? reqAcc : sim.ActualAccuracy;
                    results.Add(new AccuracyResult(displayAccuracy, sim.Pp, isCustomEntry));
                }

                return new CalculatorResult(
                    effectiveDifficulty.Stars,
                    maxCombo,
                    primaryObjects,
                    IsCustomRuleset: false,
                    GrantsRankedPp: grantsRankedPp,
                    MaxAchievableAccuracy: clampedMisses > 0 ? maxAchievable : null,
                    Results: results);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return new CalculatorResult(
                    effectiveDifficulty.Stars,
                    effectiveDifficulty.DifficultyAttributes.MaxCombo,
                    fallbackObjects,
                    IsCustomRuleset: false,
                    GrantsRankedPp: grantsRankedPp,
                    MaxAchievableAccuracy: null,
                    Results: new[] { new AccuracyResult(1.0, baseMaxPp, matchesCustom(1.0)) });
            }
        }

        private static int getPrimaryObjectCount(int rulesetId, IReadOnlyDictionary<HitResult, int> maxStats, int fallback)
        {
            int count = rulesetId == 3
                ? maxStats.GetValueOrDefault(HitResult.Perfect)
                : maxStats.GetValueOrDefault(HitResult.Great);

            return count > 0 ? count : Math.Max(1, fallback);
        }

        private static (double ActualAccuracy, double? Pp, string DedupeKey) simulateScoreAtAccuracy(
            PerformanceCalculator calculator,
            BeatmapInfo beatmapInfo,
            RulesetInfo rulesetInfo,
            Mod[] mods,
            DifficultyAttributes difficultyAttributes,
            IReadOnlyDictionary<HitResult, int> maxStats,
            int maxCombo,
            double targetAccuracy,
            int missCount)
        {
            var stats = new Dictionary<HitResult, int>(maxStats);
            double actualAccuracy = targetAccuracy;
            string dedupeKey;

            if (rulesetInfo.OnlineID == 2)
            {
                // osu!catch: fruits (Great) + drops (LargeTickHit) + droplets (SmallTickHit).
                int fruits = stats.GetValueOrDefault(HitResult.Great);
                int drops = stats.GetValueOrDefault(HitResult.LargeTickHit);
                int droplets = stats.GetValueOrDefault(HitResult.SmallTickHit);
                int totalCatch = fruits + drops + droplets;

                int fruitMisses = Math.Clamp(missCount, 0, fruits);
                int remainingFruits = fruits - fruitMisses;
                stats[HitResult.Great] = remainingFruits;
                if (fruitMisses > 0)
                    stats[HitResult.Miss] = fruitMisses;

                int neededTotalMisses = totalCatch > 0
                    ? Math.Max(fruitMisses, (int)Math.Round(totalCatch * (1.0 - targetAccuracy)))
                    : fruitMisses;
                int missDroplets = Math.Clamp(neededTotalMisses - fruitMisses, 0, droplets);

                if (droplets > 0)
                {
                    stats[HitResult.SmallTickHit] = droplets - missDroplets;
                    stats[HitResult.SmallTickMiss] = missDroplets;
                }

                actualAccuracy = totalCatch > 0
                    ? (double)(remainingFruits + drops + (droplets - missDroplets)) / totalCatch
                    : 1.0;
                dedupeKey = $"ctb:{remainingFruits}:{missDroplets}:{fruitMisses}";
            }
            else if (stats.TryGetValue(HitResult.Perfect, out int perfects) && perfects > 0)
            {
                // osu!mania: Perfect (305) -> Ok (100), plus Miss.
                int misses = Math.Clamp(missCount, 0, perfects);
                int remaining = perfects - misses;
                int ok = Math.Clamp((int)Math.Round(1.5 * (perfects * (1.0 - targetAccuracy) - misses)), 0, remaining);
                int perf = remaining - ok;

                stats[HitResult.Perfect] = perf;
                stats[HitResult.Ok] = stats.GetValueOrDefault(HitResult.Ok) + ok;
                if (misses > 0)
                    stats[HitResult.Miss] = misses;

                actualAccuracy = (300.0 * perf + 100.0 * ok) / (300.0 * perfects);
                dedupeKey = $"mania:{perf}:{ok}:{misses}";
            }
            else if (stats.TryGetValue(HitResult.Great, out int greats) && greats > 0)
            {
                // osu!standard & osu!taiko: matches TomYum's /pp-calc Hits(objects, accuracy, misses) formula.
                int misses = Math.Clamp(missCount, 0, greats);
                int remaining = greats - misses;
                double multiplier = rulesetInfo.OnlineID == 1 ? 2.0 : 1.5;
                int countOk = Math.Clamp((int)Math.Round(multiplier * (greats * (1.0 - targetAccuracy) - misses)), 0, remaining);
                int countGreat = remaining - countOk;

                stats[HitResult.Great] = countGreat;
                stats[HitResult.Ok] = countOk;
                if (misses > 0)
                    stats[HitResult.Miss] = misses;

                actualAccuracy = rulesetInfo.OnlineID == 1
                    ? (countGreat + 0.5 * countOk) / greats
                    : (300.0 * countGreat + 100.0 * countOk) / (300.0 * greats);
                dedupeKey = $"std:{countGreat}:{countOk}:{misses}";
            }
            else
            {
                dedupeKey = $"raw:{targetAccuracy:F4}:{missCount}";
            }

            int playCombo = missCount == 0 ? maxCombo : Math.Clamp(maxCombo - missCount, 1, Math.Max(1, maxCombo));

            var score = new ScoreInfo(beatmapInfo, rulesetInfo)
            {
                Passed = true,
                Accuracy = Math.Clamp(actualAccuracy, 0.0, 1.0),
                Mods = mods,
                MaxCombo = playCombo,
                Combo = playCombo,
                Statistics = stats,
                MaximumStatistics = new Dictionary<HitResult, int>(maxStats),
            };

            double total = calculator.Calculate(score, difficultyAttributes).Total;
            return (Math.Round(actualAccuracy, 4), double.IsFinite(total) && total >= 0 ? total : null, dedupeKey);
        }

        private static bool areModsRankedOnSomtum(RulesetInfo ruleset, IReadOnlyList<Mod> mods)
        {
            int id = ruleset.OnlineID;
            bool hasRelaxOrAutopilot = mods.Any(m => m.Acronym is @"RX" or @"AP");

            foreach (var mod in mods)
            {
                if (mod.Acronym is @"RX" && id is >= 0 and <= 2)
                {
                    if (mod is ModRelax relax && !relax.UsesDefaultConfiguration)
                        return false;

                    continue;
                }

                if (mod.Acronym is @"AP" && id == 0)
                    continue;

                // Companion mods on Catch/Taiko RX (e.g. Catch DA, custom DC rate) follow Somtum's ranked companion mod rules.
                if (hasRelaxOrAutopilot && id != 0 && mod.Acronym is @"DA")
                    return false;

                if (id == 0 && mod.Acronym is @"DA" or @"CL" or @"DR" or @"DT" or @"NC")
                    continue;

                if (id is 1 or 2 or 3 && mod.Acronym is @"CL")
                    continue;

                if (id is >= 0 and <= 3 && !mod.Ranked)
                    return false;
            }

            return true;
        }

        public static string FormatTooltip(Estimate estimate)
        {
            var parts = new List<string>(4)
            {
                $"100%: {Math.Round(estimate.Pp100, MidpointRounding.AwayFromZero):N0}pp"
            };

            if (estimate.Pp99 is double p99)
                parts.Add($"99%: {Math.Round(p99, MidpointRounding.AwayFromZero):N0}pp");
            if (estimate.Pp98 is double p98)
                parts.Add($"98%: {Math.Round(p98, MidpointRounding.AwayFromZero):N0}pp");
            if (estimate.Pp95 is double p95)
                parts.Add($"95%: {Math.Round(p95, MidpointRounding.AwayFromZero):N0}pp");

            string suffix = estimate.GrantsRankedPp ? string.Empty : " (if ranked)";
            return string.Join(" · ", parts) + suffix + " · Click for PP calculator";
        }
    }

    /// <summary>
    /// Compact pill shown beside <see cref="Beatmaps.Drawables.StarRatingDisplay"/> in Song Select's title wedge.
    /// Clicking it switches <see cref="BeatmapDetailsArea"/> to the Details tab so the full PP calculator card opens immediately.
    /// </summary>
    public partial class SongSelectPpPill : OsuClickableContainer
    {
        private readonly Box background;
        private readonly Box hoverOverlay;
        private readonly OsuSpriteText ppText;
        private bool currentGrantsRankedPp;

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? config { get; set; }

        public SongSelectPpPill()
        {
            AutoSizeAxes = Axes.Both;
            Alpha = 0;

            Child = new CircularContainer
            {
                Masking = true,
                AutoSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Black.Opacity(0.45f),
                    },
                    hoverOverlay = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White.Opacity(0.08f),
                        Alpha = 0,
                    },
                    ppText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Margin = new MarginPadding { Horizontal = 7f, Top = 2f, Bottom = 3.5f },
                        Font = OsuFont.Torus.With(size: 13.5f, weight: FontWeight.Bold, fixedWidth: false),
                        Shadow = false,
                    },
                },
            };

            Action = () =>
            {
                if (config == null)
                    return;

                var currentTab = config.Get<BeatmapDetailTab>(OsuSetting.BeatmapDetailTab);
                config.SetValue(OsuSetting.BeatmapDetailTab, currentTab == BeatmapDetailTab.Details ? BeatmapDetailTab.Global : BeatmapDetailTab.Details);
            };
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider? colourProvider)
        {
            if (colourProvider != null)
                background.Colour = colourProvider.Background6.Opacity(0.85f);
        }

        protected override bool OnHover(HoverEvent e)
        {
            hoverOverlay.FadeIn(120, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hoverOverlay.FadeOut(120, Easing.OutQuint);
            base.OnHoverLost(e);
        }

        public void SetEstimate(SongSelectPerformancePreview.Estimate? estimate, Color4 accentColour, double fadeDuration = 200)
        {
            if (estimate is not { } est)
            {
                currentGrantsRankedPp = false;
                TooltipText = default;
                this.FadeOut(fadeDuration, Easing.OutQuint);
                return;
            }

            currentGrantsRankedPp = est.GrantsRankedPp;
            int rounded = (int)Math.Round(est.Pp100, MidpointRounding.AwayFromZero);
            ppText.Text = $"{rounded:N0}pp";
            ppText.Colour = est.GrantsRankedPp ? accentColour : Color4.White.Opacity(0.7f);
            TooltipText = SongSelectPerformancePreview.FormatTooltip(est);
            this.FadeTo(est.GrantsRankedPp ? 1f : 0.78f, fadeDuration, Easing.OutQuint);
        }

        public void UpdateAccentColour(Color4 accentColour)
        {
            if (currentGrantsRankedPp)
                ppText.Colour = accentColour;
        }
    }

    /// <summary>
    /// Website-style PP calculator card placed at the top of <see cref="BeatmapMetadataWedge"/> (Song Select -> Details tab).
    /// Automatically follows the player's selected ruleset, mods, and mod settings, and lets them test custom Misses &amp; Accuracy %.
    /// </summary>
    public partial class SongSelectPpCalculatorCard : CompositeDrawable
    {
        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        private ModSettingChangeTracker? settingChangeTracker;
        private IBindable<StarDifficulty>? starDifficultyBindable;
        private CancellationTokenSource? difficultyCts;
        private CancellationTokenSource? calcCts;

        private OsuSpriteText summaryText = null!;
        private OsuSpriteText unrankedBadge = null!;
        private ModDisplay modDisplay = null!;
        private Drawable noModsBadge = null!;
        private ResetPillButton resetButton = null!;

        private CompactIntBox missesBox = null!;
        private CompactDecimalBox accuracyBox = null!;
        private GridContainer resultsGrid = null!;
        private OsuSpriteText unavailableText = null!;

        private int currentMisses;
        private double? currentCustomAccuracy;
        private StarDifficulty latestDifficulty;
        private bool suppressTextCallbacks;

        private OverlayColourProvider? colourProvider;
        private OsuColour osuColours = null!;

        public SongSelectPpCalculatorCard()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider? colourProvider, OsuColour colours)
        {
            this.colourProvider = colourProvider;
            osuColours = colours;

            Color4 panelBg = colourProvider?.Background6 ?? Color4Extensions.FromHex(@"171a1f");

            InternalChild = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 10),
                Children = new Drawable[]
                {
                    // Header: "pp calculator" + active mod badges + summary + Reset
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                        ColumnDimensions = new[]
                        {
                            new Dimension(),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 2),
                                    Children = new Drawable[]
                                    {
                                        new FillFlowContainer
                                        {
                                            AutoSizeAxes = Axes.Both,
                                            Direction = FillDirection.Horizontal,
                                            Spacing = new Vector2(8, 0),
                                            Children = new Drawable[]
                                            {
                                                new OsuSpriteText
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Text = @"pp calculator",
                                                    Font = OsuFont.Style.Body.With(size: 16, weight: FontWeight.Bold),
                                                },
                                                unrankedBadge = new OsuSpriteText
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Text = @"if ranked",
                                                    Font = OsuFont.Style.Caption2.With(weight: FontWeight.Bold),
                                                    Colour = colours.Yellow,
                                                    Alpha = 0,
                                                },
                                            },
                                        },
                                        summaryText = new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Font = OsuFont.Style.Caption1,
                                            Colour = colourProvider?.Content2 ?? Color4.White.Opacity(0.7f),
                                        },
                                    },
                                },
                                resetButton = new ResetPillButton(resetInputs)
                                {
                                    Anchor = Anchor.TopRight,
                                    Origin = Anchor.TopRight,
                                    Alpha = 0,
                                },
                            },
                        },
                    },
                    // Active mods + Misses & Accuracy % controls
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(10, 6),
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                AutoSizeAxes = Axes.Both,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Children = new Drawable[]
                                {
                                    noModsBadge = new Container
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Masking = true,
                                        CornerRadius = 6,
                                        Children = new Drawable[]
                                        {
                                            new Box
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Colour = panelBg,
                                            },
                                            new OsuSpriteText
                                            {
                                                Margin = new MarginPadding { Horizontal = 8, Vertical = 5 },
                                                Text = @"No mods",
                                                Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                                Colour = colourProvider?.Content2 ?? Color4.White.Opacity(0.65f),
                                            },
                                        },
                                    },
                                    modDisplay = new ModDisplay
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Scale = new Vector2(0.45f),
                                        ExpansionMode = ExpansionMode.AlwaysExpanded,
                                    },
                                },
                            },
                            createStepperControl(
                                @"MISSES",
                                panelBg,
                                missesBox = new CompactIntBox
                                {
                                    Width = 44,
                                    PlaceholderText = @"0",
                                    LengthLimit = 4,
                                },
                                () => setMisses(Math.Max(0, currentMisses - 1)),
                                () => setMisses(currentMisses + 1)),
                            createStepperControl(
                                @"ACCURACY %",
                                panelBg,
                                accuracyBox = new CompactDecimalBox
                                {
                                    Width = 56,
                                    PlaceholderText = @"98.5",
                                    LengthLimit = 6,
                                },
                                () => stepCustomAccuracy(-0.5),
                                () => stepCustomAccuracy(+0.5)),
                        },
                    },
                    // Results row (95% / 97% / 98% / 99% / 100% + custom accuracy highlight)
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Children = new Drawable[]
                        {
                            resultsGrid = new GridContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                            },
                            unavailableText = new OsuSpriteText
                            {
                                Alpha = 0,
                                Font = OsuFont.Style.Caption1,
                                Colour = colourProvider?.Content2 ?? Color4.White.Opacity(0.65f),
                                Text = @"PP is not available for this beatmap / ruleset.",
                            },
                        },
                    },
                },
            };
        }

        private static Drawable createStepperControl(string label, Color4 panelBg, OsuTextBox input, Action onMinus, Action onPlus)
        {
            return new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Text = label,
                        Font = OsuFont.Style.Caption2.With(weight: FontWeight.Bold),
                        Colour = Color4.White.Opacity(0.6f),
                        Margin = new MarginPadding { Right = 2 },
                    },
                    new StepButton(@"-", panelBg, onMinus),
                    input,
                    new StepButton(@"+", panelBg, onPlus),
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            missesBox.Current.BindValueChanged(e =>
            {
                if (suppressTextCallbacks)
                    return;

                int parsed = 0;
                if (!string.IsNullOrWhiteSpace(e.NewValue) && int.TryParse(e.NewValue.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                    parsed = Math.Max(0, v);

                if (parsed == currentMisses)
                    return;

                currentMisses = parsed;
                updateResetVisibility();
                Scheduler.AddOnce(recalculateFromCurrentDifficulty);
            });

            accuracyBox.Current.BindValueChanged(e =>
            {
                if (suppressTextCallbacks)
                    return;

                double? parsed = null;
                string raw = (e.NewValue ?? string.Empty).Trim().Replace(',', '.');

                if (!string.IsNullOrEmpty(raw) && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
                    parsed = Math.Clamp(pct, 50.0, 100.0) / 100.0;

                if (Nullable.Equals(parsed, currentCustomAccuracy))
                    return;

                currentCustomAccuracy = parsed;
                updateResetVisibility();
                Scheduler.AddOnce(recalculateFromCurrentDifficulty);
            });

            beatmap.BindValueChanged(_ => Scheduler.AddOnce(refreshDifficultyBinding));
            ruleset.BindValueChanged(_ => Scheduler.AddOnce(refreshDifficultyBinding));

            mods.BindValueChanged(m =>
            {
                settingChangeTracker?.Dispose();
                Scheduler.AddOnce(refreshDifficultyBinding);

                if (m.NewValue.Any())
                {
                    settingChangeTracker = new ModSettingChangeTracker(m.NewValue);
                    settingChangeTracker.SettingChanged += _ => Scheduler.AddOnce(refreshDifficultyBinding);
                }
            }, true);
        }

        private void setMisses(int value)
        {
            currentMisses = Math.Max(0, value);
            suppressTextCallbacks = true;
            missesBox.Text = currentMisses == 0 ? string.Empty : currentMisses.ToString(CultureInfo.InvariantCulture);
            suppressTextCallbacks = false;

            updateResetVisibility();
            Scheduler.AddOnce(recalculateFromCurrentDifficulty);
        }

        private void stepCustomAccuracy(double deltaPercent)
        {
            double basePct = (currentCustomAccuracy ?? 0.985) * 100.0;
            double nextPct = Math.Clamp(Math.Round((basePct + deltaPercent) * 2.0, MidpointRounding.AwayFromZero) / 2.0, 50.0, 100.0);
            setCustomAccuracyPercent(nextPct);
        }

        private void setCustomAccuracyPercent(double percent)
        {
            double clamped = Math.Clamp(percent, 50.0, 100.0);
            currentCustomAccuracy = clamped / 100.0;

            suppressTextCallbacks = true;
            accuracyBox.Text = clamped.ToString(@"0.##", CultureInfo.InvariantCulture);
            suppressTextCallbacks = false;

            updateResetVisibility();
            Scheduler.AddOnce(recalculateFromCurrentDifficulty);
        }

        private void resetInputs()
        {
            currentMisses = 0;
            currentCustomAccuracy = null;

            suppressTextCallbacks = true;
            missesBox.Text = string.Empty;
            accuracyBox.Text = string.Empty;
            suppressTextCallbacks = false;

            updateResetVisibility();
            Scheduler.AddOnce(recalculateFromCurrentDifficulty);
        }

        private void updateResetVisibility()
        {
            bool changed = currentMisses > 0 || currentCustomAccuracy != null;
            resetButton.FadeTo(changed ? 1f : 0f, PotatoMode.UltraActive ? 0 : 150, Easing.OutQuint);
        }

        private void refreshDifficultyBinding()
        {
            difficultyCts?.Cancel();
            calcCts?.Cancel();
            starDifficultyBindable?.UnbindAll();

            var activeMods = mods.Value;
            modDisplay.Current.Value = activeMods;
            bool hasMods = activeMods.Count > 0;
            modDisplay.Alpha = hasMods ? 1f : 0f;
            noModsBadge.Alpha = hasMods ? 0f : 1f;

            if (beatmap.IsDefault || ruleset.Value == null)
            {
                renderResult(null);
                return;
            }

            difficultyCts = new CancellationTokenSource();
            var token = difficultyCts.Token;

            starDifficultyBindable = difficultyCache.GetBindableDifficulty(beatmap.Value.BeatmapInfo, token, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
            starDifficultyBindable.BindValueChanged(d =>
            {
                latestDifficulty = d.NewValue;
                recalculate(d.NewValue, token);
            }, true);
        }

        private void recalculateFromCurrentDifficulty()
        {
            if (difficultyCts == null || difficultyCts.IsCancellationRequested)
            {
                refreshDifficultyBinding();
                return;
            }

            recalculate(latestDifficulty, difficultyCts.Token);
        }

        private void recalculate(StarDifficulty difficulty, CancellationToken parentToken)
        {
            calcCts?.Cancel();

            if (beatmap.IsDefault || ruleset.Value == null || (difficulty.DifficultyAttributes == null && difficulty.PerformanceAttributes == null))
            {
                renderResult(null);
                return;
            }

            calcCts = CancellationTokenSource.CreateLinkedTokenSource(parentToken);
            var token = calcCts.Token;
            var workingSnapshot = beatmap.Value;
            var rulesetSnapshot = ruleset.Value;
            var modsSnapshot = mods.Value.Select(m => m.DeepClone()).ToArray();
            int missesSnapshot = currentMisses;
            double? customAccSnapshot = currentCustomAccuracy;

            Task.Run(() =>
            {
                var res = SongSelectPerformancePreview.ComputeCalculator(
                    workingSnapshot,
                    rulesetSnapshot,
                    modsSnapshot,
                    difficulty,
                    missesSnapshot,
                    customAccSnapshot,
                    difficultyCache,
                    token);

                Schedule(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    renderResult(res);
                });
            }, token);
        }

        private void renderResult(SongSelectPerformancePreview.CalculatorResult? result)
        {
            if (result == null || result.Results.Count == 0)
            {
                resultsGrid.Alpha = 0;
                unavailableText.Alpha = 1;
                unrankedBadge.Alpha = 0;
                summaryText.Text = @"Select a ranked or supported difficulty to preview PP";
                return;
            }

            unavailableText.Alpha = 0;
            resultsGrid.Alpha = 1;
            unrankedBadge.Alpha = result.GrantsRankedPp ? 0 : 1;

            double rate = ModUtils.CalculateRateWithMods(mods.Value);
            string modSummary = mods.Value.Count > 0
                ? string.Join(' ', mods.Value.Select(m => m.Acronym)) + (Math.Abs(rate - 1.0) >= 0.005 ? $" ({rate:0.##}x)" : string.Empty)
                : @"No mods";

            string statsPart = result.IsCustomRuleset
                ? $"{result.Stars:0.00}★ · {result.ObjectCount:N0} notes · Pla-ra"
                : $"{result.Stars:0.00}★ · {result.MaxCombo:N0}x max combo";

            string capPart = result.MaxAchievableAccuracy is double maxAcc
                ? $" · max {maxAcc * 100.0:0.##}% with {currentMisses:N0} {(currentMisses == 1 ? @"miss" : @"misses")}"
                : string.Empty;

            summaryText.Text = $"{modSummary} · {statsPart}{capPart}";

            double bestPp = Math.Max(1.0, result.Results.Max(r => r.Pp ?? 0));
            Color4 accent = colourProvider?.Colour1 ?? Color4Extensions.FromHex(@"66ccff");
            Color4 cardBg = colourProvider?.Background6 ?? Color4Extensions.FromHex(@"171a1f");

            int count = result.Results.Count;
            var cols = new List<Dimension>(count * 2 - 1);
            var row = new List<Drawable>(count * 2 - 1);

            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    cols.Add(new Dimension(GridSizeMode.Absolute, 6));
                    row.Add(Empty());
                }

                cols.Add(new Dimension());
                var entry = result.Results[i];
                double ratio = entry.Pp.HasValue ? Math.Clamp(entry.Pp.Value / bestPp, 0.0, 1.0) : 0.0;
                row.Add(new AccuracyResultTile(entry, ratio, cardBg, accent, osuColours.Yellow, () => setCustomAccuracyPercent(Math.Round(entry.Accuracy * 10000.0) / 100.0)));
            }

            resultsGrid.ColumnDimensions = cols.ToArray();
            resultsGrid.Content = new[] { row.ToArray() };
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            difficultyCts?.Cancel();
            calcCts?.Cancel();
            settingChangeTracker?.Dispose();
        }

        private sealed partial class CompactIntBox : OsuNumberBox
        {
            protected override float LeftRightPadding => 6;

            public CompactIntBox()
            {
                Height = 26;
                CornerRadius = 6;
                CommitOnFocusLost = true;
                ReleaseFocusOnCommit = true;
                TextContainer.Height = 0.62f;
            }
        }

        private sealed partial class CompactDecimalBox : OsuTextBox
        {
            protected override float LeftRightPadding => 6;

            public CompactDecimalBox()
            {
                Height = 26;
                CornerRadius = 6;
                CommitOnFocusLost = true;
                ReleaseFocusOnCommit = true;
                SelectAllOnFocus = true;
                InputProperties = new TextInputProperties(TextInputType.Decimal, false);
                TextContainer.Height = 0.62f;
            }

            protected override bool CanAddCharacter(char character)
                => char.IsAsciiDigit(character) || character == '.' || character == ',';
        }

        private sealed partial class StepButton : OsuClickableContainer
        {
            private readonly Box hoverBox;

            public StepButton(string symbol, Color4 bg, Action action)
            {
                Size = new Vector2(24, 26);
                Masking = true;
                CornerRadius = 6;
                Action = action;

                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = bg,
                    },
                    hoverBox = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White.Opacity(0.1f),
                        Alpha = 0,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = symbol,
                        Font = OsuFont.Style.Body.With(weight: FontWeight.Bold),
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                hoverBox.FadeIn(100, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hoverBox.FadeOut(100, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }

        private sealed partial class ResetPillButton : OsuClickableContainer
        {
            private readonly Box hoverBox;

            public ResetPillButton(Action action)
            {
                AutoSizeAxes = Axes.Both;
                Masking = true;
                CornerRadius = 6;
                Action = action;

                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White.Opacity(0.08f),
                    },
                    hoverBox = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White.Opacity(0.12f),
                        Alpha = 0,
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(4, 0),
                        Margin = new MarginPadding { Horizontal = 8, Vertical = 4 },
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(10),
                                Icon = FontAwesome.Solid.Undo,
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = @"Reset",
                                Font = OsuFont.Style.Caption2.With(weight: FontWeight.Bold),
                            },
                        },
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                hoverBox.FadeIn(100, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hoverBox.FadeOut(100, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }

        private sealed partial class AccuracyResultTile : OsuClickableContainer
        {
            private readonly Box hoverBox;

            public AccuracyResultTile(
                SongSelectPerformancePreview.AccuracyResult entry,
                double ratio,
                Color4 bgColour,
                Color4 accentColour,
                Color4 customHighlight,
                Action onClick)
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Masking = true;
                CornerRadius = 7;
                BorderThickness = entry.IsCustom ? 1.5f : 0f;
                BorderColour = entry.IsCustom ? customHighlight : Color4.Transparent;
                Action = onClick;

                Color4 barColour = entry.IsCustom ? customHighlight : accentColour;
                string ppValue = entry.Pp.HasValue
                    ? Math.Round(entry.Pp.Value, MidpointRounding.AwayFromZero).ToString(@"N0", CultureInfo.InvariantCulture)
                    : @"-";

                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = bgColour,
                    },
                    hoverBox = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White.Opacity(0.08f),
                        Alpha = 0,
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Padding = new MarginPadding { Horizontal = 8, Top = 6, Bottom = 7 },
                        Spacing = new Vector2(0, 3),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = $@"{entry.Accuracy * 100.0:0.00}%",
                                Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold),
                                Colour = entry.IsCustom ? customHighlight : Color4.White.Opacity(0.65f),
                            },
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(2, 0),
                                Children = new Drawable[]
                                {
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.BottomLeft,
                                        Origin = Anchor.BottomLeft,
                                        Text = ppValue,
                                        Font = OsuFont.Torus.With(size: 16, weight: FontWeight.Bold),
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.BottomLeft,
                                        Origin = Anchor.BottomLeft,
                                        Text = @"pp",
                                        Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold),
                                        Colour = Color4.White.Opacity(0.6f),
                                        Margin = new MarginPadding { Bottom = 1 },
                                    },
                                },
                            },
                            new CircularContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 3,
                                Masking = true,
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = Color4.White.Opacity(0.1f),
                                    },
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Width = (float)Math.Clamp(ratio, 0.0, 1.0),
                                        Colour = barColour,
                                    },
                                },
                            },
                        },
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                hoverBox.FadeIn(100, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hoverBox.FadeOut(100, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }
    }
}
