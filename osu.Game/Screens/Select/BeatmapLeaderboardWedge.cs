// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.PolygonExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.Leaderboards;
using osu.Game.Online.Placeholders;
using osu.Game.Overlays;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapLeaderboardWedge : VisibilityContainer
    {
        public const float SPACING_BETWEEN_SCORES = 4;

        public IBindable<BeatmapLeaderboardScope> Scope { get; } = new Bindable<BeatmapLeaderboardScope>();

        public IBindable<LeaderboardSortMode> Sorting { get; } = new Bindable<LeaderboardSortMode>();

        public IBindable<bool> FilterBySelectedMods { get; } = new BindableBool();

        /// <summary>
        /// The play variant (vanilla / relax / autopilot) the leaderboard is currently showing.
        /// Drives which special ruleset (e.g. <c>osurx</c>) is requested from the server.
        /// </summary>
        public Bindable<LeaderboardVariant> Variant { get; } = new Bindable<LeaderboardVariant>();

        [Resolved]
        private LeaderboardManager leaderboardManager { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private SomtumCustomRulesets? customRulesets { get; set; }

        private IBindable<InterfaceTheme> interfaceTheme = null!;
        private WedgeBackground personalBestWedgeBg = null!;
        private Box personalBestStableBg = null!;
        private OsuContextMenuContainer personalBestInnerContainer = null!;
        private Container personalBestContentPadding = null!;

        private Container<Placeholder> placeholderContainer = null!;
        private Placeholder? placeholder;

        private Container scoresContainer = null!;

        private OsuScrollContainer scoresScroll = null!;
        private Container personalBestDisplay = null!;

        private Container<BeatmapLeaderboardScore> personalBestScoreContainer = null!;
        private OsuSpriteText personalBestText = null!;
        private LoadingLayer loading = null!;

        private CancellationTokenSource? cancellationTokenSource;

        private readonly IBindable<LeaderboardScores?> fetchedScores = new Bindable<LeaderboardScores?>();

        private const float personal_best_height = 112;

        private const float scores_scroll_left_padding = 80f;

        private const float scores_scroll_top_padding = 5f;

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            // No scores, allow background preview
            if (!scoresContainer.Any())
                return base.OnMouseDown(e);

            // Block mousedown from the top left of the leaderboard list to the bottom right of the last score.
            // Note that is important to perform all of these calculations in the scroll's local space.
            // The scroll has shearing applied to it, and transforming to the scroll's local space undoes the shear.
            // Trying to do this in screen space would fail because the last score on the list has its bottom right corner shifted left compared to the first one's top right corner,
            // so inputs to the right of that last score's bottom right corner's X coordinate (in screen space, so excluding shearing effects) would be allowed to fall through.
            var mousePosition = scoresScroll.ToLocalSpace(e.ScreenSpaceMousePosition);
            var bottomRight = scoresScroll.ToLocalSpace(scoresContainer.Last().ScreenSpaceDrawQuad.BottomRight);

            if (mousePosition.X <= bottomRight.X && mousePosition.Y <= bottomRight.Y)
                return true;

            return base.OnMouseDown(e);
        }

        private Sample? swishSample;

        private readonly List<ScheduledDelegate> scoreSfxDelegates = new List<ScheduledDelegate>();

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            RelativeSizeAxes = Axes.Both;

            Child = new OsuContextMenuContainer
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    scoresScroll = new OsuScrollContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        ScrollbarVisible = false,
                        Shear = OsuGame.SHEAR,
                        Child = scoresContainer = new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Padding = new MarginPadding
                            {
                                Top = scores_scroll_top_padding,
                                // Left padding offsets the shear to create a visually appealing list display.
                                Left = scores_scroll_left_padding,
                                // Bottom padding ensures the last entry's full width is displayed
                                // (ie it is fully on screen after shear is considered).
                                Bottom = BeatmapLeaderboardScore.HEIGHT * 3
                            },
                        },
                    },
                    personalBestDisplay = new Container
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Height = personal_best_height,
                        Shear = OsuGame.SHEAR,
                        Margin = new MarginPadding
                        {
                            Left = -40f,
                        },
                        CornerRadius = 10f,
                        Masking = true,
                        // push the personal best 1px down to hide masking issues
                        Y = 1f,
                        X = -100f,
                        Alpha = 0f,
                        Children = new Drawable[]
                        {
                            personalBestWedgeBg = new WedgeBackground(),
                            // TumThai: the osu!stable theme hides the wedge background; this keeps the scores scrolled behind
                            // the personal best from showing through it there.
                            personalBestStableBg = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = Color4.Black,
                                Alpha = 0,
                            },
                            // Required because wedge background blocks input from passing through
                            // to the main context menu container above.
                            personalBestInnerContainer = new OsuContextMenuContainer
                            {
                                Shear = -OsuGame.SHEAR,
                                RelativeSizeAxes = Axes.Both,
                                Child = personalBestContentPadding = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Padding = new MarginPadding { Top = 5f, Bottom = 5f, Left = 70f, Right = 10f },
                                    Children = new Drawable[]
                                    {
                                        personalBestText = new OsuSpriteText
                                        {
                                            Colour = colourProvider.Content2,
                                            Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                        },
                                        personalBestScoreContainer = new Container<BeatmapLeaderboardScore>
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Margin = new MarginPadding { Top = 20f },
                                        },
                                    }
                                },
                            }
                        },
                    },
                    placeholderContainer = new Container<Placeholder>
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                    },
                    loading = new LoadingLayer(),
                }
            };

            swishSample = audio.Samples.Get(@"SongSelect/leaderboard-score");
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            interfaceTheme = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);
            interfaceTheme.BindValueChanged(t =>
            {
                bool isStable = t.NewValue.IsThemed();
                scoresScroll.Shear = isStable ? Vector2.Zero : OsuGame.SHEAR;
                scoresContainer.Padding = new MarginPadding
                {
                    Top = scores_scroll_top_padding,
                    Left = isStable ? 8f : scores_scroll_left_padding,
                    Right = isStable ? 8f : 0f,
                    Bottom = BeatmapLeaderboardScore.HEIGHT * 3,
                };
                personalBestWedgeBg.Alpha = isStable ? 0f : 1f;
                personalBestStableBg.Alpha = isStable ? 0.8f : 0f;
                personalBestDisplay.CornerRadius = isStable ? 0f : 10f;
                personalBestDisplay.Shear = isStable ? Vector2.Zero : OsuGame.SHEAR;
                personalBestDisplay.Margin = new MarginPadding { Left = isStable ? 4f : -40f, Right = isStable ? 4f : 0f };
                personalBestInnerContainer.Shear = isStable ? Vector2.Zero : -OsuGame.SHEAR;
                personalBestText.Anchor = isStable ? Anchor.TopCentre : Anchor.TopLeft;
                personalBestText.Origin = isStable ? Anchor.TopCentre : Anchor.TopLeft;
                personalBestText.Colour = isStable ? Color4.White : colourProvider.Content2;
                personalBestText.Shadow = isStable;
                personalBestText.Font = isStable
                    ? OsuFont.GetFont(size: 18, weight: FontWeight.Bold)
                    : OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold);
                personalBestContentPadding.Padding = new MarginPadding
                {
                    Top = isStable ? 2f : 5f,
                    Bottom = isStable ? 2f : 5f,
                    Left = isStable ? 4f : 70f,
                    Right = isStable ? 4f : 10f,
                };
            }, true);

            Scope.BindValueChanged(_ => RefetchScores());
            Sorting.BindValueChanged(_ => RefetchScores());
            FilterBySelectedMods.BindValueChanged(_ => RefetchScores());
            Variant.BindTo(leaderboardManager.ActiveVariant);
            Variant.BindValueChanged(_ => RefetchScores());
            beatmap.BindValueChanged(_ => RefetchScores());
            ruleset.BindValueChanged(_ => RefetchScores());
            mods.BindValueChanged(_ => onModsChanged());

            RefetchScores();
        }

        protected override void PopIn()
        {
            this.FadeIn(PotatoMode.UltraActive ? 0 : 300, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            this.FadeOut(PotatoMode.UltraActive ? 0 : 300, Easing.OutQuint);
        }

        private void onModsChanged()
        {
            // "Both" behaviour: selecting an RX/AP mod auto-switches the leaderboard variant.
            // Manual dropdown choices are preserved otherwise (we never reset back to Vanilla here).
            var baseRuleset = ruleset.Value ?? beatmap.Value.BeatmapInfo.Ruleset;
            var supported = baseRuleset.SupportedVariants();

            if (mods.Value.Any(m => m.Acronym == "AP") && supported.Contains(LeaderboardVariant.Autopilot))
                Variant.Value = LeaderboardVariant.Autopilot;
            else if (mods.Value.Any(m => m.Acronym == "RX") && supported.Contains(LeaderboardVariant.Relax))
                Variant.Value = LeaderboardVariant.Relax;

            // A variant change already triggers a refetch via its own binding; this covers
            // changes to non-automation mods while the "selected mods" filter is active.
            if (FilterBySelectedMods.Value)
                RefetchScores();
        }

        /// <summary>
        /// Resolves the effective variant for the current ruleset, falling back to
        /// <see cref="LeaderboardVariant.Vanilla"/> if the selected variant is unsupported.
        /// </summary>
        private LeaderboardVariant effectiveVariant(IRulesetInfo baseRuleset)
            => baseRuleset.SupportedVariants().Contains(Variant.Value) ? Variant.Value : LeaderboardVariant.Vanilla;

        /// <summary>
        /// Gets the mods to filter the leaderboard by. The RX/AP variant is conveyed via the requested
        /// ruleset's <c>mode</c> (e.g. <c>osurx</c>), NOT the mod filter — the server gates mod-filtered
        /// leaderboards behind supporter status + exact match, so sending RX/AP here returns nothing for
        /// normal users. RX/AP are therefore stripped from any selected-mods filter.
        /// </summary>
        private Mod[]? getFilterMods()
        {
            if (!FilterBySelectedMods.Value)
                return null;

            var selectedMods = mods.Value.Where(m => m.Acronym != "RX" && m.Acronym != "AP").ToArray();

            return selectedMods.Length > 0 ? selectedMods : null;
        }

        private bool initialFetchComplete;

        private ScheduledDelegate? refetchOperation;

        public void RefetchScores()
        {
            cancellationTokenSource?.Cancel();
            clearScores();

            if (beatmap.IsDefault)
            {
                SetState(LeaderboardState.NoneSelected);
                return;
            }

            SetState(LeaderboardState.Retrieving);

            var fetchScope = Scope.Value;

            refetchOperation?.Cancel();
            refetchOperation = Scheduler.AddDelayed(() =>
            {
                var fetchBeatmapInfo = beatmap.Value.BeatmapInfo;
                var baseRuleset = ruleset.Value ?? fetchBeatmapInfo.Ruleset;
                // Apply the RX/AP variant by switching to the corresponding special ruleset (e.g. osurx),
                // which makes GetScoresRequest send mode=osurx. Vanilla / unsupported combos keep the base ruleset.
                var fetchRuleset = baseRuleset.ApplyVariant(effectiveVariant(baseRuleset));
                var fetchSorting = Sorting.Value;
                leaderboardManager.SongSelectSorting = fetchSorting;

                // For now, we forcefully refresh to keep things simple.
                // In the future, removing this requirement may be deemed useful, but will need ample testing of edge case scenarios
                // (like returning from gameplay after setting a new score, returning to song select after main menu).
                leaderboardManager.FetchWithCriteria(new LeaderboardCriteria(fetchBeatmapInfo, fetchRuleset, fetchScope, getFilterMods(), fetchSorting, effectiveVariant(baseRuleset)),
                    forceRefresh: true);

                if (!initialFetchComplete)
                {
                    // only bind this after the first fetch to avoid reading stale scores.
                    fetchedScores.BindTo(leaderboardManager.Scores);

                    // Schedule is important here to avoid handling changes after this drawable is disposed.
                    fetchedScores.BindValueChanged(_ => Schedule(updateScores), true);
                    initialFetchComplete = true;
                }
            }, initialFetchComplete && fetchScope != BeatmapLeaderboardScope.Local ? 300 : 0);
        }

        // somtum.fun: set from the criteria of the scores being shown.
        private bool showPerformance;
        private bool calculateMissingPerformance;

        private void updateScores()
        {
            var scores = fetchedScores.Value;

            if (scores == null) return;

            // because leaderboard refetches are debounced, it is technically possible for the global leaderboard manager
            // to contain scores for a different beatmap than the ones the wedge is currently on.
            // in this case, ignore the incoming scores to avoid briefly flashing the wrong leaderboard.
            if (leaderboardManager.CurrentCriteria?.Beatmap?.Equals(beatmap.Value.BeatmapInfo) != true)
                return;

            // somtum.fun: show pp instead of score when the shown scores are sorted by pp.
            // Uses the fetched criteria rather than `Sorting.Value`, since refetches are debounced.
            // Online boards only when the map gives pp (Relax/Autopilot default to pp on every map), and missing pp is
            // never calculated here: local scores are sorted by their stored pp, so calculated values would not match the order.
            var criteria = leaderboardManager.CurrentCriteria;
            bool customRanksByPp = criteria?.Ruleset != null && customRulesets?.Find(criteria.Ruleset)?.RanksByPp == true;
            showPerformance = criteria?.Sorting == LeaderboardSortMode.PerformancePoints
                              && (criteria.Scope == BeatmapLeaderboardScope.Local || criteria.Beatmap?.Status.GrantsPerformancePoints() == true
                                  // A Relax/Autopilot board of a loved or qualified map is ranked by pp too (never awarded).
                                  || (criteria.Ruleset != null
                                      && (osu.Game.Extensions.ModelExtensions.IsSpecialRuleset(criteria.Ruleset) || (customRanksByPp && criteria.Variant != LeaderboardVariant.Vanilla))
                                      && criteria.Beatmap?.Status.ShowsBoardPerformancePoints() == true));
            calculateMissingPerformance = false;

            if (scores.FailState != null)
                SetState((LeaderboardState)scores.FailState);
            else
                SetScores(scores.TopScores, scores.UserScore, scores.TotalScores);
        }

        protected void SetScores(IEnumerable<ScoreInfo> scores, ScoreInfo? userScore = null, int? totalCount = null)
        {
            cancellationTokenSource?.Cancel();
            cancellationTokenSource = new CancellationTokenSource();

            clearScores();
            SetState(LeaderboardState.Success);

            if (!scores.Any())
            {
                SetState(LeaderboardState.NoScores);
                return;
            }

            LoadComponentsAsync(scores.Select((s, i) =>
            {
                BeatmapLeaderboardScore.HighlightType? highlightType = null;

                if (s.OnlineID == userScore?.OnlineID)
                    highlightType = BeatmapLeaderboardScore.HighlightType.Own;
                else if (api.LocalUserState.Friends.Any(r => r.TargetID == s.UserID) && Scope.Value != BeatmapLeaderboardScope.Friend)
                    highlightType = BeatmapLeaderboardScore.HighlightType.Friend;

                return new BeatmapLeaderboardScore(s)
                {
                    Rank = i + 1,
                    Highlight = highlightType,
                    ShowPerformance = showPerformance,
                    CalculateMissingPerformance = calculateMissingPerformance,
                    SelectedMods = { BindTarget = mods },
                    Action = songSelect?.CanPresentScore == true
                        ? () => songSelect.PresentScore(s)
                        : null,
                    ShowReplay = songSelect?.CanPresentScore == true
                        ? info => songSelect.PresentScore(info, ScorePresentType.Gameplay)
                        : null
                };
            }), loadedScores =>
            {
                int delay = 200;
                int i = 0;

                foreach (var d in loadedScores)
                {
                    d.Y = (BeatmapLeaderboardScore.HEIGHT + SPACING_BETWEEN_SCORES) * i;

                    // This is a bit of a weird one. We're already in a sheared state and don't want top-level
                    // shear applied, but still need the `BeatmapLeaderboardScore` to be in "sheared" mode (see ctor).
                    d.Shear = Vector2.Zero;

                    scoresContainer.Add(d);

                    if (PotatoMode.UltraActive)
                    {
                        d.Alpha = 1;
                        d.X = 0;
                    }
                    else
                    {
                        d.FadeOut()
                         .MoveToX(-20f)
                         .Delay(delay)
                         .FadeIn(300, Easing.OutQuint)
                         .MoveToX(0f, 300, Easing.OutQuint);

                        bool visible = d.ScreenSpaceDrawQuad.TopLeft.Y < d.Parent!.ChildMaskingBounds.BottomLeft.Y;

                        if (visible)
                        {
                            var del = Scheduler.AddDelayed(() =>
                            {
                                var chan = swishSample?.GetChannel();
                                if (chan == null) return;

                                chan.Balance.Value = -OsuGameBase.SFX_STEREO_STRENGTH / 2;
                                chan.Frequency.Value = 0.98f + RNG.NextDouble(0.04f);
                                chan.Play();
                            }, delay);

                            scoreSfxDelegates.Add(del);
                        }
                    }

                    delay += 30;
                    i++;
                }
            }, cancellation: cancellationTokenSource.Token);

            if (userScore != null)
            {
                double pbDuration = PotatoMode.UltraActive ? 0 : 600;
                personalBestDisplay.MoveToX(0, pbDuration, Easing.OutQuint);
                personalBestDisplay.FadeIn(pbDuration, Easing.OutQuint);
                personalBestScoreContainer.Child = new BeatmapLeaderboardScore(userScore)
                {
                    Highlight = BeatmapLeaderboardScore.HighlightType.Own,
                    Rank = userScore.Position,
                    ShowPerformance = showPerformance,
                    CalculateMissingPerformance = calculateMissingPerformance,
                    SelectedMods = { BindTarget = mods },
                    Action = () => onLeaderboardScoreClicked(userScore),
                };

                scoresScroll.TransformTo(nameof(scoresScroll.Padding), new MarginPadding { Bottom = personal_best_height }, PotatoMode.UltraActive ? 0 : 300, Easing.OutQuint);

                // TumThai: a server that doesn't say how many scores there are (a total of 0) gets no "of 0".
                if (totalCount > 0 && userScore.Position != null)
                    personalBestText.Text = BeatmapLeaderboardWedgeStrings.PersonalBestWithPosition(userScore.Position.Value, totalCount.Value);
                else
                    personalBestText.Text = BeatmapLeaderboardWedgeStrings.PersonalBest;
            }
        }

        private void clearScores()
        {
            float delay = 0;

            foreach (var d in scoresContainer)
            {
                // Avoid applying animations a second time to drawables which are already fading out.
                if (d.LifetimeEnd != double.MaxValue)
                    continue;

                if (PotatoMode.UltraActive)
                {
                    d.ClearTransforms();
                    d.Alpha = 0;
                    d.Expire();
                    continue;
                }

                d.Delay(delay)
                 .MoveToX(-10f, 120, Easing.Out)
                 .FadeOut(120, Easing.Out)
                 .Expire();

                // If the user is scrolled down in the list, start delaying only from the current visible range to
                // avoid the perceived transition from taking longer than expected.
                if (d.ScreenSpaceDrawQuad.Intersects(scoresScroll.ScreenSpaceDrawQuad))
                    delay += 20;
            }

            double clearDuration = PotatoMode.UltraActive ? 0 : 300;
            personalBestDisplay.MoveToX(-100, clearDuration, Easing.OutQuint);
            personalBestDisplay.FadeOut(clearDuration, Easing.OutQuint);
            scoresScroll.TransformTo(nameof(scoresScroll.Padding), new MarginPadding(), clearDuration, Easing.OutQuint);

            scoreSfxDelegates.ForEach(d => d.Cancel());
            scoreSfxDelegates.Clear();
        }

        private void onLeaderboardScoreClicked(ScoreInfo score) => songSelect?.PresentScore(score);

        private LeaderboardState displayedState;

        private ScheduledDelegate? loadingShowDelegate;

        protected void SetState(LeaderboardState state)
        {
            if (state == displayedState)
                return;

            loading.Hide();

            if (state == LeaderboardState.Retrieving)
            {
                // Slight delay so this doesn't display for a few silly frames for local score retrievals.
                loadingShowDelegate ??= Scheduler.AddDelayed(() => loading.Show(), 250);
            }
            else
            {
                loadingShowDelegate?.Cancel();
                loadingShowDelegate = null;
            }

            displayedState = state;

            placeholder?.FadeOut(PotatoMode.UltraActive ? 0 : 150, Easing.OutQuint).Expire();
            placeholder = getPlaceholderFor(state);

            if (placeholder == null)
                return;

            clearScores();

            placeholderContainer.Child = placeholder;

            if (!PotatoMode.UltraActive)
            {
                placeholder.ScaleTo(0.8f).Then().ScaleTo(1, 900, Easing.OutQuint);
                placeholder.FadeInFromZero(300, Easing.OutQuint);
            }
        }

        #region Fade handling

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            if (PotatoMode.UltraActive)
                return;

            const int height = BeatmapLeaderboardScore.HEIGHT;

            float fadeBottom = (float)(scoresScroll.Current + scoresScroll.DrawHeight);
            float fadeTop = (float)(scoresScroll.Current);

            fadeTop += (float)Math.Min(height, Math.Log10(Math.Max(fadeTop, 0) + 1) * height);

            foreach (var c in scoresContainer)
            {
                float topY = c.ToSpaceOfOtherDrawable(Vector2.Zero, scoresContainer).Y;
                float bottomY = topY + height;

                bool requireBottomFade = bottomY >= fadeBottom;
                bool requireTopFade = topY < fadeTop;

                if (!requireBottomFade && !requireTopFade)
                {
                    c.Colour = Color4.White;
                    continue;
                }

                if (topY > fadeBottom + height || bottomY < fadeTop - height)
                {
                    c.Colour = Color4.Transparent;
                    continue;
                }

                if (requireBottomFade)
                {
                    c.Colour = ColourInfo.GradientVertical(
                        Color4.White.Opacity(Math.Min(1 - (topY - fadeBottom) / height, 1)),
                        Color4.White.Opacity(Math.Min(1 - (bottomY - fadeBottom) / height, 1)));
                }
                else
                {
                    Debug.Assert(requireTopFade);

                    c.Colour = ColourInfo.GradientVertical(
                        Color4.White.Opacity(Math.Min(1 - (fadeTop - topY) / height, 1)),
                        Color4.White.Opacity(Math.Min(1 - (fadeTop - bottomY) / height, 1)));
                }
            }
        }

        #endregion

        private Placeholder? getPlaceholderFor(LeaderboardState state)
        {
            switch (state)
            {
                case LeaderboardState.NetworkFailure:
                    return new ClickablePlaceholder(LeaderboardStrings.CouldntFetchScores, FontAwesome.Solid.Sync)
                    {
                        Action = RefetchScores
                    };

                case LeaderboardState.NoneSelected:
                    return new MessagePlaceholder(LeaderboardStrings.PleaseSelectABeatmap);

                case LeaderboardState.RulesetUnavailable:
                    return new MessagePlaceholder(LeaderboardStrings.LeaderboardsAreNotAvailableForThisRuleset);

                case LeaderboardState.BeatmapUnavailable:
                    return new MessagePlaceholder(LeaderboardStrings.LeaderboardsAreNotAvailableForThisBeatmap);

                case LeaderboardState.NoScores:
                    return new MessagePlaceholder(LeaderboardStrings.NoRecordsYet);

                case LeaderboardState.NotLoggedIn:
                    return new LoginPlaceholder(LeaderboardStrings.PleaseSignInToViewOnlineLeaderboards);

                case LeaderboardState.NotSupporter:
                    return new MessagePlaceholder(LeaderboardStrings.PleaseInvestInAnOsuSupporterTagToViewThisLeaderboard);

                case LeaderboardState.NoTeam:
                    return new MessagePlaceholder(LeaderboardStrings.NoTeam);

                case LeaderboardState.Retrieving:
                    return null;

                case LeaderboardState.Success:
                    return null;

                default:
                    throw new ArgumentOutOfRangeException(nameof(state));
            }
        }
    }
}
