// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Models;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai: the real results layout of the chosen <see cref="ResultsScreenStyle"/>, for a made-up score, shrunk to fit
    /// first-run setup. Nothing in it can be clicked, and it is never saved anywhere.
    /// </summary>
    public partial class ResultsStylePreview : CompositeDrawable
    {
        // The side-by-side theme samples stay independent of the player's chosen results style.
        internal ResultsScreenStyle? FixedStyle { get; init; }

        private readonly Bindable<ResultsScreenStyle> style = new Bindable<ResultsScreenStyle>();
        private readonly Bindable<InterfaceTheme> theme = new Bindable<InterfaceTheme>();

        private Container content = null!;
        private ScoreInfo score = null!;
        private CancellationTokenSource? loadCancellation;

        /// <summary>
        /// The layout showing now (for tests).
        /// </summary>
        internal Drawable? CurrentLayout => content.Children.FirstOrDefault();

        public override bool HandlePositionalInput => false;
        public override bool HandleNonPositionalInput => false;
        public override bool PropagatePositionalInputSubTree => false;
        public override bool PropagateNonPositionalInputSubTree => false;

        // Nothing in the preview may act on the game itself (start a replay, leave a screen, ...).
        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent) =>
            new DependencyContainer(new IsolatedDependencies(base.CreateChildDependencies(parent)));

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, RulesetStore rulesets, OverlayColourProvider colourProvider)
        {
            if (FixedStyle is { } fixedStyle)
                style.Value = fixedStyle;
            else
            {
                config.BindWith(OsuSetting.ResultsScreenStyle, style);
                config.BindWith(OsuSetting.InterfaceTheme, theme);
            }

            score = createSampleScore(rulesets.GetRuleset(0) ?? rulesets.AvailableRulesets.First());

            Masking = true;
            CornerRadius = 10;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background6,
                },
                // Laid out as on a 1366×768 screen, then scaled down to the preview's size.
                new DrawSizePreservingFillContainer
                {
                    TargetDrawSize = new Vector2(1366, 768),
                    Child = content = new Container { RelativeSizeAxes = Axes.Both },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            style.BindValueChanged(_ => refresh());
            theme.BindValueChanged(_ => refresh());
            refresh();
        }

        /// <summary>
        /// What <see cref="ResultsScreenStyle.Auto"/> resolves to, as the results screen decides it.
        /// </summary>
        public static ResultsScreenStyle Resolve(ResultsScreenStyle style, InterfaceTheme theme) =>
            style == ResultsScreenStyle.Auto ? (theme.IsThemed() ? ResultsScreenStyle.Stable : ResultsScreenStyle.Lazer) : style;

        private void refresh()
        {
            loadCancellation?.Cancel();
            loadCancellation = new CancellationTokenSource();

            Drawable layout = Resolve(style.Value, theme.Value) switch
            {
                ResultsScreenStyle.V2 => new V2ResultsPanel(score),
                ResultsScreenStyle.Spotlight => new SpotlightResultsPanel(score),
                ResultsScreenStyle.Rev11 => new Rev11ResultsPanel(score),
                ResultsScreenStyle.Stable => new StableResultsContent { SelectedScore = { Value = score } },
                _ => new ScorePanel(score)
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    State = PanelState.Expanded,
                },
            };

            LoadComponentAsync(layout, loaded => content.Child = loaded, loadCancellation.Token);
        }

        private static ScoreInfo createSampleScore(RulesetInfo ruleset)
        {
            var beatmap = new BeatmapInfo
            {
                Ruleset = ruleset,
                DifficultyName = "Insane",
                StarRating = 5.27,
                Length = 128_000,
                BPM = 180,
                Difficulty = new BeatmapDifficulty { CircleSize = 4, ApproachRate = 9, OverallDifficulty = 8, DrainRate = 6 },
                Metadata = new BeatmapMetadata
                {
                    Title = "Sample Song",
                    Artist = "somtum.fun",
                    Author = new RealmUser { Username = "TumThai" },
                },
            };

            return new ScoreInfo(beatmap, ruleset)
            {
                User = new APIUser { Id = 0, Username = "You" },
                Mods = Array.Empty<Mod>(),
                TotalScore = 912_345,
                Accuracy = 0.9768,
                MaxCombo = 614,
                Rank = ScoreRank.S,
                PP = 213.4,
                Date = DateTimeOffset.Now,
                Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Great] = 581,
                    [HitResult.Ok] = 21,
                    [HitResult.Meh] = 2,
                    [HitResult.Miss] = 1,
                    [HitResult.LargeTickHit] = 64,
                    [HitResult.SliderTailHit] = 88,
                },
                MaximumStatistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Great] = 605,
                    [HitResult.LargeTickHit] = 64,
                    [HitResult.SliderTailHit] = 88,
                },
            };
        }

        private class IsolatedDependencies : IReadOnlyDependencyContainer
        {
            private static readonly Type[] isolated_types = { typeof(OsuGame), typeof(ResultsScreen), typeof(Player) };

            private readonly IReadOnlyDependencyContainer parent;

            public IsolatedDependencies(IReadOnlyDependencyContainer parent)
            {
                this.parent = parent;
            }

            public object? Get(Type type) => isolated_types.Contains(type) ? null : parent.Get(type);

            public object? Get(Type type, CacheInfo info) => isolated_types.Contains(type) ? null : parent.Get(type, info);

            public void Inject<T>(T instance) where T : class, IDependencyInjectionCandidate => parent.Inject(instance);
        }
    }
}
