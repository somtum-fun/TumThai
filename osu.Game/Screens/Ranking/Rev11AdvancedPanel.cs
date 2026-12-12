// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Users.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Ranking
{
    /// <summary>
    /// TumThai: the Rev 11 mockups' "Advanced Info Screen": the beatmap header with its numbers, the player row, the score
    /// with grade, mods and multiplier, the statistics and judgement columns, the hit error and accuracy-over-time graphs,
    /// and panels for the performance breakdown, timing distribution and accuracy heatmap (from the ruleset, with the
    /// play's hit events). Laid out on the mockup's 1920x1080 and scrollable vertically.
    /// </summary>
    public partial class Rev11AdvancedPanel : CompositeDrawable
    {
        private const float bottom_panel_min_height = 276f;
        private const int max_hit_error_dots = 1200;
        private const int max_accuracy_dots = 600;

        private static readonly Color4 panel_colour = Color4Extensions.FromHex(@"161a1d").Opacity(0.94f);
        private static readonly Color4 frame_colour = Color4Extensions.FromHex(@"242a2f").Opacity(0.92f);

        private readonly ScoreInfo score;

        /// <summary>Back to the score overview (the "← Ranking" button).</summary>
        public Action? BackAction;

        private Container hitErrorGraph = null!;
        private Container accuracyGraph = null!;
        private readonly Container[] bottomPanels = new Container[4];
        private FillFlowContainer extraPanelsFlow = null!;
        private OsuSpriteText circlesValue = null!;
        private OsuSpriteText slidersValue = null!;
        private OsuSpriteText spinnersValue = null!;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private StarRatingDisplay starRating = null!;
        private readonly List<Drawable> difficultyLine = new List<Drawable>();

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private RealmAccess? realm { get; set; }

        /// <summary>This player's best earlier score on the map (same ruleset, saved locally), for the "+x" differences.</summary>
        private ScoreInfo? previousBest;

        public Rev11AdvancedPanel(ScoreInfo score)
        {
            this.score = score;
            RelativeSizeAxes = Axes.Both;
        }

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        // the total as the board shows it (standardised or classic, per the score display setting)
        private ScoringMode scoringMode;
        private long displayScore;

        [BackgroundDependencyLoader]
        private void load()
        {
            scoringMode = config.Get<ScoringMode>(OsuSetting.ScoreDisplayMode);
            displayScore = score.GetDisplayScore(scoringMode);
            var beatmap = score.BeatmapInfo!;
            var working = beatmaps.GetWorkingBeatmap(beatmap);
            var stats = score.GetStatisticsForDisplay().ToList();
            previousBest = findPreviousBest();

            InternalChild = new DrawSizePreservingFillContainer
            {
                TargetDrawSize = new Vector2(1920, 1080),
                Strategy = DrawSizePreservationStrategy.Minimum,
                Child = new OsuScrollContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    ScrollbarVisible = true,
                    Child = new Container
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Width = 1920,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding { Bottom = 140 },
                        Children = new Drawable[]
                        {
                            header(beatmap, working),
                            new Container
                            {
                                Position = new Vector2(90, 178),
                                Width = 1805,
                                AutoSizeAxes = Axes.Y,
                                CornerRadius = 14,
                                Masking = true,
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = frame_colour,
                                    },
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Padding = new MarginPadding { Bottom = 20 },
                                        Spacing = new Vector2(0, 16),
                                        Children = new Drawable[]
                                        {
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 628,
                                                Children = new Drawable[]
                                                {
                                                    playerRow(),
                                                    accuracyBar(),
                                                    scoreRow(),
                                                    // statistics column
                                                    rounded(new Vector2(20, 174), new Vector2(160, 334), panel_colour, 8).With(c => ((Container)c).Add(statColumn(stats))),
                                                    // judgements column
                                                    rounded(new Vector2(186, 174), new Vector2(110, 334), panel_colour, 8).With(c => ((Container)c).Add(judgementColumn(stats))),
                                                    // timing numbers
                                                    rounded(new Vector2(20, 514), new Vector2(276, 114), panel_colour, 8).With(c => ((Container)c).Add(timingNumbers())),
                                                    // the graphs
                                                    graphPanel(new Vector2(302, 174), new Vector2(1476, 256), @"Hit Error", out hitErrorGraph),
                                                    graphPanel(new Vector2(302, 438), new Vector2(1476, 190), @"Accuracy", out accuracyGraph),
                                                },
                                            },
                                            // the four panels along the bottom
                                            new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Padding = new MarginPadding { Horizontal = 20 },
                                                Direction = FillDirection.Horizontal,
                                                Spacing = new Vector2(8, 0),
                                                Children = new Drawable[]
                                                {
                                                    bottomPanel(0, @"Performance Breakdown", autoHeight: true),
                                                    bottomPanel(1, @"Beatmap Tags", autoHeight: true),
                                                    bottomPanel(2, @"Timing Distribution", autoHeight: false),
                                                    bottomPanel(3, @"Accuracy Heatmap", autoHeight: false),
                                                },
                                            },
                                            // any additional ruleset-specific statistic items
                                            extraPanelsFlow = new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Padding = new MarginPadding { Horizontal = 20 },
                                                Direction = FillDirection.Full,
                                                Spacing = new Vector2(8, 12),
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };

            drawGraphs();

            // the ruleset's statistics and hit-object counts come from the playable beatmap off the load thread
            Task.Run(() =>
            {
                var playable = working.GetPlayableBeatmap(score.Ruleset, score.Mods);
                int circles = 0, sliders = 0, spinners = 0;

                try
                {
                    foreach (var o in playable.HitObjects)
                    {
                        string type = o.GetType().Name;
                        if (type.Contains("Slider", StringComparison.Ordinal)) sliders++;
                        else if (type.Contains("Spinner", StringComparison.Ordinal)) spinners++;
                        else circles++;
                    }
                }
                catch
                {
                    // counts are nice to have
                }

                return (playable, circles, sliders, spinners);
            }, cancellation.Token).ContinueWith(t => Schedule(() =>
            {
                if (t.IsCanceled || t.IsFaulted || cancellation.IsCancellationRequested)
                    return;

                var (playable, circles, sliders, spinners) = t.GetResultSafely();
                circlesValue.Text = circles.ToString();
                slidersValue.Text = sliders.ToString();
                spinnersValue.Text = spinners.ToString();

                var items = score.Ruleset.CreateInstance().CreateStatisticsForScore(score, playable).ToList();
                var perfItem = items.FirstOrDefault(i => i.Name.ToString().Contains("Performance", StringComparison.OrdinalIgnoreCase));
                var timingItem = items.FirstOrDefault(i => i.Name.ToString().Contains("Timing", StringComparison.OrdinalIgnoreCase));
                var heatmapItem = items.FirstOrDefault(i => i.Name.ToString().Contains("Heatmap", StringComparison.OrdinalIgnoreCase));

                fill(0, perfItem, autoHeight: true, cacheStatic: false);
                fillTags();
                fill(2, timingItem, autoHeight: false, cacheStatic: true);
                fill(3, heatmapItem, autoHeight: false, cacheStatic: true);

                foreach (var extra in items.Where(i => i != perfItem && i != timingItem && i != heatmapItem))
                    addExtraPanel(extra);
            }), cancellation.Token);
        }

        private void fill(int panel, StatisticItem? item, bool autoHeight, bool cacheStatic)
        {
            if (item == null || (item.RequiresHitEvents && score.HitEvents.Count == 0))
            {
                string message = score.HitEvents.Count == 0 ? @"Watch the replay to see this." : @"Not for this mode.";
                bottomPanels[panel].Add(autoHeight
                    ? new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = bottom_panel_min_height - 50,
                        Child = note(message),
                    }
                    : note(message));
                return;
            }

            if (autoHeight)
            {
                bottomPanels[panel].Add(item.CreateContent());
                return;
            }

            var created = item.CreateContent().With(d =>
            {
                d.Anchor = Anchor.Centre;
                d.Origin = Anchor.Centre;
            });

            bottomPanels[panel].Add(cacheStatic
                ? new SettlingCachedBuffer { Child = created }
                : new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = created,
                });
        }

        private void fillTags() => bottomPanels[1].Add(new UserTagControl(score.BeatmapInfo!)
        {
            RelativeSizeAxes = Axes.X,
            Writable = true,
        });

        private void addExtraPanel(StatisticItem item)
        {
            var card = new Container
            {
                Width = item.FullWidth ? 1764 : 878,
                AutoSizeAxes = Axes.Y,
                CornerRadius = 8,
                Masking = true,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = panel_colour },
                    new FillFlowContainer
                    {
                        Position = new Vector2(14, 10),
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(6, 0),
                        Children = new Drawable[]
                        {
                            new Box { Size = new Vector2(3, 14), Colour = Color4Extensions.FromHex(@"66ffcc") },
                            new OsuSpriteText { Text = item.Name, Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold) },
                        },
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding { Top = 36, Bottom = 14, Horizontal = 14 },
                        Child = item.RequiresHitEvents && score.HitEvents.Count == 0
                            ? new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 120,
                                Child = note(@"Watch the replay to see this."),
                            }
                            : item.CreateContent(),
                    },
                },
            };

            extraPanelsFlow.Add(card);
        }

        private Drawable header(BeatmapInfo beatmap, WorkingBeatmap working)
        {
            var d = beatmap.Difficulty;

            return new Container
            {
                Position = new Vector2(90, 85),
                Size = new Vector2(1805, 90),
                CornerRadius = 14,
                Masking = true,
                BorderThickness = 3,
                BorderColour = ColourInfo.GradientHorizontal(Color4Extensions.FromHex(@"ff99cc").Opacity(0.6f), Color4Extensions.FromHex(@"ff99cc")),
                Children = new Drawable[]
                {
                    new BeatmapBackgroundSprite(working)
                    {
                        RelativeSizeAxes = Axes.Both,
                        FillMode = FillMode.Fill,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.55f), Color4.Black.Opacity(0.2f)),
                    },
                    new FillFlowContainer
                    {
                        Position = new Vector2(22, 12),
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new BeatmapSetOnlineStatusPill { Status = beatmap.Status, TextSize = 10 },
                            new TruncatingSpriteText
                            {
                                Text = new RomanisableString(beatmap.Metadata.TitleUnicode, beatmap.Metadata.Title),
                                Font = OsuFont.Torus.With(size: 24, weight: FontWeight.SemiBold),
                                MaxWidth = 900,
                            },
                            new TruncatingSpriteText
                            {
                                Text = new RomanisableString(beatmap.Metadata.ArtistUnicode, beatmap.Metadata.Artist),
                                Font = OsuFont.Torus.With(size: 15, weight: FontWeight.SemiBold),
                                MaxWidth = 900,
                            },
                        },
                    },
                    // the difficulty's side
                    new Container
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        Size = new Vector2(745, 90),
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = Color4Extensions.FromHex(@"161a1d").Opacity(0.9f) },
                            new FillFlowContainer
                            {
                                Position = new Vector2(20, 10),
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(10, 0),
                                Children = new Drawable[]
                                {
                                    starRating = new StarRatingDisplay(new StarDifficulty(beatmap.StarRating, 0), StarRatingDisplaySize.Small),
                                    new TruncatingSpriteText
                                    {
                                        Text = beatmap.DifficultyName,
                                        Font = OsuFont.Torus.With(size: 15, weight: FontWeight.Bold),
                                        Colour = colours.ForStarDifficultyOnDark(beatmap.StarRating),
                                        MaxWidth = 380,
                                    }.With(difficultyLine.Add),
                                    new TruncatingSpriteText
                                    {
                                        Text = $"mapped by {beatmap.Metadata.Author.Username}",
                                        Font = OsuFont.Torus.With(size: 13, weight: FontWeight.SemiBold),
                                        Colour = colours.ForStarDifficultyOnDark(beatmap.StarRating),
                                        Alpha = 0.85f,
                                        MaxWidth = 230,
                                    }.With(difficultyLine.Add),
                                },
                            },
                            new FillFlowContainer
                            {
                                Position = new Vector2(20, 44),
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(14, 0),
                                Children = new[]
                                {
                                    numberCell(@"Circles", @"-", out circlesValue),
                                    numberCell(@"Sliders", @"-", out slidersValue),
                                    numberCell(@"Spinners", @"-", out spinnersValue),
                                    numberCell(@"Circle Size", $"{d.CircleSize:0.#}", out _),
                                    numberCell(@"Approach Rate", $"{d.ApproachRate:0.#}", out _),
                                    numberCell(@"Accuracy", $"{d.OverallDifficulty:0.#}", out _),
                                    numberCell(@"HP Drain", $"{d.DrainRate:0.#}", out _),
                                },
                            },
                        },
                    },
                },
            };
        }

        private Drawable numberCell(string name, string value, out OsuSpriteText valueText) => new Container
        {
            Size = new Vector2(84, 36),
            Children = new Drawable[]
            {
                new Box { Size = new Vector2(30, 2), Colour = Color4Extensions.FromHex(@"ff9966") },
                new OsuSpriteText { Y = 6, Text = name, Font = OsuFont.Torus.With(size: 11, weight: FontWeight.SemiBold) },
                valueText = new OsuSpriteText { Y = 19, Text = value, Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold) },
            },
        };

        private Drawable playerRow() => new Container
        {
            Position = new Vector2(20, 7),
            Size = new Vector2(1765, 56),
            Children = new Drawable[]
            {
                new RoundedButton
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(108, 34),
                    Text = @"← Ranking",
                    Action = () => BackAction?.Invoke(),
                },
                new FillFlowContainer
                {
                    X = 150,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(12, 0),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = score.Position is int p ? $"#{p:N0}" : @"-",
                            Font = OsuFont.Torus.With(size: 30, weight: FontWeight.Regular),
                        },
                        new UpdateableAvatar(score.User, showUserPanelOnHover: true)
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Size = new Vector2(50),
                            CornerRadius = 6,
                            Masking = true,
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = score.User.Username,
                            Font = OsuFont.Torus.With(size: 22, weight: FontWeight.SemiBold),
                        },
                        new UpdateableFlag(score.User.CountryCode)
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Size = new Vector2(30, 20),
                        },
                    },
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(24, 0),
                    Children = new[]
                    {
                        labelled(@"Achieved on", score.Date.ToLocalTime().ToString(@"yyyy/MM/dd HH:mm")),
                    },
                },
            },
        };

        private static Drawable labelled(string label, string value) => new FillFlowContainer
        {
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Vertical,
            Children = new Drawable[]
            {
                new OsuSpriteText { Text = label, Font = OsuFont.Torus.With(size: 12, weight: FontWeight.SemiBold), Colour = Color4.White.Opacity(0.8f) },
                new OsuSpriteText { Text = value, Font = OsuFont.Torus.With(size: 16, weight: FontWeight.SemiBold) },
            },
        };

        private Drawable accuracyBar()
        {
            // the accuracy as a bar, with the grades' bands under it
            var bands = new[] { (ScoreRank.D, 0.0), (ScoreRank.C, 0.7), (ScoreRank.B, 0.8), (ScoreRank.A, 0.9), (ScoreRank.S, 0.95), (ScoreRank.X, 1.0) };

            var flow = new Container { Position = new Vector2(20, 70), Size = new Vector2(1760, 14) };
            flow.Add(new Circle { Size = new Vector2(1760, 6), Colour = Color4.White.Opacity(0.12f) });
            flow.Add(new Circle
            {
                Size = new Vector2(1760 * (float)Math.Clamp(score.Accuracy, 0, 1), 6),
                Colour = ColourInfo.GradientHorizontal(Color4Extensions.FromHex(@"a8f7c7"), Color4Extensions.FromHex(@"7ef1ff")),
            });

            for (int i = 0; i < bands.Length - 1; i++)
            {
                float start = (float)bands[i].Item2, end = (float)bands[i + 1].Item2;
                flow.Add(new Circle
                {
                    X = 1760 * start + 2,
                    Y = 10,
                    Size = new Vector2(1760 * (end - start) - 4, 3),
                    Colour = OsuColour.ForRank(bands[i].Item1),
                });
            }

            return flow;
        }

        private Drawable scoreRow()
        {
            double multiplier = 1;

            try
            {
                multiplier = score.Ruleset.CreateInstance().CreateScoreMultiplierCalculator(new ScoreMultiplierContext(score.BeatmapInfo!.Difficulty, score)).CalculateFor(score.Mods);
            }
            catch
            {
                // 1x
            }

            return new Container
            {
                Position = new Vector2(20, 90),
                Size = new Vector2(1760, 70),
                Children = new Drawable[]
                {
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(14, 0),
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(80, 70),
                                Child = new V2RankEmblem(score.Rank, rev11Colours: true)
                                {
                                    AutoAppear = true,
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Scale = new Vector2(0.28f),
                                },
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = displayScore.ToString(@"N0"),
                                Font = OsuFont.Torus.With(size: 64, weight: FontWeight.Light, fixedWidth: true),
                                Spacing = new Vector2(-4, 0),
                                Colour = ColourInfo.GradientVertical(Color4.White, Color4Extensions.FromHex(@"cfeaff")),
                            },
                            deltaText(previousBest == null ? null : displayScore - previousBest.GetDisplayScore(scoringMode), @"#,0", 20).With(d =>
                            {
                                d.Anchor = Anchor.CentreLeft;
                                d.Origin = Anchor.CentreLeft;
                            }),
                        },
                    },
                    new Container
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Size = new Vector2(420, 62),
                        CornerRadius = 8,
                        Masking = true,
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = panel_colour },
                            new OsuSpriteText { Position = new Vector2(14, 6), Text = @"MODS", Font = OsuFont.Torus.With(size: 14, weight: FontWeight.Bold) },
                            new ModFlowDisplay
                            {
                                Position = new Vector2(14, 26),
                                AutoSizeAxes = Axes.Both,
                                Scale = new Vector2(0.45f),
                                Current = { Value = score.Mods },
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopRight,
                                Origin = Anchor.TopRight,
                                Position = new Vector2(-14, 6),
                                Text = @"MULTIPLIER",
                                Font = OsuFont.Torus.With(size: 14, weight: FontWeight.Bold),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopRight,
                                Origin = Anchor.TopRight,
                                Position = new Vector2(-14, 28),
                                Text = $"{multiplier:0.##}x",
                                Font = OsuFont.Torus.With(size: 18, weight: FontWeight.Bold),
                                Colour = Color4Extensions.FromHex(@"ff8899"),
                            },
                        },
                    },
                },
            };
        }

        private Drawable statColumn(List<HitResultDisplayStatistic> stats)
        {
            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(12),
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6),
            };

            var best = previousBest;
            flow.Add(statLine(@"ACCURACY", score.DisplayAccuracy.ToString(), best == null ? null : (score.Accuracy - best.Accuracy) * 100, @"0.00'%'"));
            flow.Add(statLine(@"COMBO", $"{score.MaxCombo}x", best == null ? null : score.MaxCombo - best.MaxCombo, @"0'x'"));
            double? initialPp = score.PP;
            var ppLine = statLine(@"PP", initialPp is double pp ? $"{pp:N0}" : @"-", initialPp is double p1 && best?.PP is double p0 ? p1 - p0 : null, @"0");
            flow.Add(ppLine);
            if (initialPp == null)
                calculatePerformance(ppLine.ChildrenOfType<OsuSpriteText>().ElementAt(1));

            foreach (var s in stats.Where(s => !s.Result.IsBasic()).Take(3))
                flow.Add(statLine(s.DisplayName.ToString().ToUpperInvariant(), s.Count.ToString(@"N0")));

            return flow;
        }

        private static Drawable statLine(string header, string value, double? delta = null, string deltaFormat = @"0")
        {
            var line = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Children = new Drawable[]
                {
                    new OsuSpriteText { Text = header, Font = OsuFont.Torus.With(size: 13, weight: FontWeight.Bold) },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(6, 0),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText { Text = value, Font = OsuFont.Torus.With(size: 22, weight: FontWeight.Regular) },
                            deltaText(delta, deltaFormat, 13).With(d =>
                            {
                                d.Anchor = Anchor.BottomLeft;
                                d.Origin = Anchor.BottomLeft;
                                d.Margin = new MarginPadding { Bottom = 3 };
                            }),
                        },
                    },
                },
            };
            return line;
        }

        /// <summary>"+1.23" in green, "-1.23" in red, nothing when there's no earlier score or no difference.</summary>
        private static Drawable deltaText(double? delta, string format, float size)
        {
            if (delta is not double d || Math.Abs(d) < 1e-9)
                return Empty();

            return new OsuSpriteText
            {
                Text = (d > 0 ? @"+" : @"") + d.ToString(format, System.Globalization.CultureInfo.InvariantCulture),
                Font = OsuFont.Torus.With(size: size, weight: FontWeight.SemiBold),
                Colour = d > 0 ? Color4Extensions.FromHex(@"88ee66") : Color4Extensions.FromHex(@"ff6677"),
            };
        }

        private ScoreInfo? findPreviousBest()
        {
            if (realm == null || score.BeatmapInfo == null)
                return null;

            try
            {
                Guid beatmapId = score.BeatmapInfo.ID;
                Guid scoreId = score.ID;
                int userId = score.User.OnlineID;
                string ruleset = score.Ruleset.ShortName;

                return realm.Run(r => r.All<ScoreInfo>()
                                       .Where(s => !s.DeletePending && s.BeatmapInfo != null && s.BeatmapInfo.ID == beatmapId && s.ID != scoreId)
                                       .AsEnumerable()
                                       .Where(s => s.User.OnlineID == userId && s.Ruleset.ShortName == ruleset && s.Date < score.Date)
                                       .OrderByDescending(s => s.TotalScore)
                                       .FirstOrDefault()?.Detach());
            }
            catch
            {
                // the differences are nice to have
                return null;
            }
        }

        private Drawable judgementColumn(List<HitResultDisplayStatistic> stats)
        {
            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(12),
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 8),
            };

            foreach (var s in stats.Where(s => s.Result.IsBasic()))
            {
                var c = colours.ForHitResult(s.Result);

                flow.Add(new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            AutoSizeAxes = Axes.Both,
                            CornerRadius = 3,
                            Masking = true,
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = c },
                                new OsuSpriteText
                                {
                                    Margin = new MarginPadding { Horizontal = 4 },
                                    Text = s.DisplayName.ToString().ToUpperInvariant(),
                                    Font = OsuFont.Torus.With(size: 12, weight: FontWeight.Bold),
                                    Colour = Color4.Black,
                                },
                            },
                        },
                        new OsuSpriteText { Text = s.Count.ToString(@"N0"), Font = OsuFont.Torus.With(size: 22, weight: FontWeight.Regular) },
                    },
                });
            }

            return flow;
        }

        private Drawable timingNumbers()
        {
            var events = score.HitEvents.Where(HitEventExtensions.AffectsUnstableRate).ToList();
            double? ur = score.HitEvents.CalculateUnstableRate()?.Result;
            double? mean = score.HitEvents.CalculateAverageHitError();
            double early = events.Count > 0 ? events.Where(e => e.TimeOffset < 0).Select(e => e.TimeOffset).DefaultIfEmpty(0).Average() : 0;
            double late = events.Count > 0 ? events.Where(e => e.TimeOffset > 0).Select(e => e.TimeOffset).DefaultIfEmpty(0).Average() : 0;

            string ms(double? v) => v is double d ? $"{d:0.#}ms" : @"-";

            return new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(12),
                Content = new[]
                {
                    new[] { statLine(@"UR", ur is double u ? $"{u:0.#}" : @"-"), statLine(@"MEAN", ms(mean)), Empty() },
                    new[] { statLine(@"EARLY", events.Count > 0 ? ms(early) : @"-"), statLine(@"LATE", events.Count > 0 ? ms(late) : @"-"), Empty() },
                },
            };
        }

        private Drawable graphPanel(Vector2 position, Vector2 size, string title, out Container content)
        {
            var panel = (Container)rounded(position, size, panel_colour, 8);
            panel.Add(new FillFlowContainer
            {
                Position = new Vector2(16, 12),
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 0),
                Children = new Drawable[]
                {
                    new Box { Size = new Vector2(3, 16), Colour = Color4Extensions.FromHex(@"66ffcc") },
                    new OsuSpriteText { Text = title, Font = OsuFont.Torus.With(size: 15, weight: FontWeight.SemiBold) },
                },
            });
            panel.Add(content = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Top = 40, Bottom = 14, Horizontal = 18 },
            });
            return panel;
        }

        private void drawGraphs()
        {
            var events = score.HitEvents.Where(e => e.HitObject != null).ToList();

            if (events.Count == 0)
            {
                hitErrorGraph.Add(note(@"Watch the replay to see the hit errors."));
                accuracyGraph.Add(note(@"Watch the replay to see accuracy over time."));
                return;
            }

            double start = events.Min(e => e.HitObject.StartTime);
            double end = Math.Max(start + 1, events.Max(e => e.HitObject.StartTime));
            var timed = events.Where(HitEventExtensions.AffectsUnstableRate).ToList();
            double range = Math.Max(20, timed.Count > 0 ? timed.Max(e => Math.Abs(e.TimeOffset)) : 20);

            // hit error over time: a dot per hit (stepped on marathon maps, keeping every miss), cached to a single static FBO
            var dots = new Container { RelativeSizeAxes = Axes.Both };
            dots.Add(new Box { RelativeSizeAxes = Axes.X, Height = 1, RelativePositionAxes = Axes.Y, Y = 0.5f, Colour = Color4.White.Opacity(0.3f) });

            var hitSamples = new List<HitEvent>();
            var missSamples = new List<HitEvent>();

            foreach (var e in events)
            {
                // only real misses go along the top: ignored results (a spinner's ticks, slider ends) aren't misses
                bool miss = e.Result.IsBasic() && !e.Result.IsHit();
                if (miss)
                {
                    missSamples.Add(e);
                }
                else if (e.Result.IsHit() && HitEventExtensions.AffectsUnstableRate(e))
                {
                    hitSamples.Add(e);
                }
            }

            int hitStep = Math.Max(1, hitSamples.Count / max_hit_error_dots);

            for (int i = 0; i < hitSamples.Count; i += hitStep)
            {
                var e = hitSamples[i];
                dots.Add(new FastCircle
                {
                    RelativePositionAxes = Axes.Both,
                    Origin = Anchor.Centre,
                    X = (float)((e.HitObject.StartTime - start) / (end - start)),
                    Y = (float)(0.5 - 0.48 * Math.Clamp(e.TimeOffset / range, -1, 1)),
                    Size = new Vector2(3),
                    Colour = colours.ForHitResult(e.Result),
                });
            }

            foreach (var e in missSamples)
            {
                dots.Add(new FastCircle
                {
                    RelativePositionAxes = Axes.Both,
                    Origin = Anchor.Centre,
                    X = (float)((e.HitObject.StartTime - start) / (end - start)),
                    Y = 0.02f,
                    Size = new Vector2(4),
                    Colour = colours.ForHitResult(e.Result),
                });
            }

            hitErrorGraph.Add(new BufferedContainer(cachedFrameBuffer: true)
            {
                RelativeSizeAxes = Axes.Both,
                Child = dots,
            });

            // accuracy over time: the running accuracy of the judgements that count towards it, cached to a single static FBO
            var processorRuleset = score.Ruleset.CreateInstance();
            using var processor = processorRuleset.CreateScoreProcessor();
            double baseSum = 0, maxSum = 0;
            var points = new List<(float x, float y)>();

            foreach (var e in events.Where(e => e.Result.AffectsAccuracy()))
            {
                baseSum += processor.GetBaseScoreForResult(e.Result);
                maxSum += processor.GetBaseScoreForResult(e.HitObject.Judgement.MaxResult);
                double acc = maxSum > 0 ? baseSum / maxSum : 1;
                points.Add(((float)((e.HitObject.StartTime - start) / (end - start)), (float)acc));
            }

            var line = new Container { RelativeSizeAxes = Axes.Both };

            // zoomed to what the play went through (in 5% steps), not 0-100%: a play mostly above 90% was a flat line on top
            double lowest = points.Count > 0 ? points.Min(p => p.y) : 0;
            double floor = Math.Clamp(Math.Floor((lowest - 0.01) * 20) / 20, 0, 0.95);
            double yOf(double acc) => 1 - Math.Clamp((acc - floor) / (1 - floor), 0, 1);

            foreach (double level in new[] { 1, (1 + floor) / 2, floor })
            {
                line.Add(new Box { RelativeSizeAxes = Axes.X, Height = 1, RelativePositionAxes = Axes.Y, Y = (float)yOf(level), Colour = Color4.White.Opacity(0.15f) });
                line.Add(new OsuSpriteText
                {
                    RelativePositionAxes = Axes.Y,
                    Y = (float)yOf(level),
                    Origin = level >= 1 ? Anchor.TopLeft : Anchor.BottomLeft,
                    Text = $"{level * 100:0.#}%",
                    Font = OsuFont.Torus.With(size: 10, weight: FontWeight.SemiBold),
                    Colour = Color4.White.Opacity(0.45f),
                });
            }

            int step = Math.Max(1, points.Count / max_accuracy_dots);

            for (int i = 0; i < points.Count; i += step)
            {
                var (x, y) = points[i];
                line.Add(new FastCircle
                {
                    RelativePositionAxes = Axes.Both,
                    Origin = Anchor.Centre,
                    X = x,
                    Y = (float)yOf(y),
                    Size = new Vector2(3),
                    Colour = Interpolate(Color4Extensions.FromHex(@"ff5555"), Color4Extensions.FromHex(@"b3d943"), (float)Math.Clamp((y - 0.8) / 0.2, 0, 1)),
                });
            }

            accuracyGraph.Add(new BufferedContainer(cachedFrameBuffer: true)
            {
                RelativeSizeAxes = Axes.Both,
                Child = line,
            });
        }

        private static Color4 Interpolate(Color4 a, Color4 b, float t) => new Color4(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, 1);

        private Drawable bottomPanel(int index, string title, bool autoHeight)
        {
            var panel = new Container
            {
                Width = 435,
                CornerRadius = 8,
                Masking = true,
                Child = new Box { RelativeSizeAxes = Axes.Both, Colour = panel_colour },
            };

            if (autoHeight)
            {
                panel.AutoSizeAxes = Axes.Y;
                panel.Add(new Container { Width = 1, Height = bottom_panel_min_height });
            }
            else
            {
                panel.Height = bottom_panel_min_height;
            }

            panel.Add(new FillFlowContainer
            {
                Position = new Vector2(14, 10),
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 0),
                Children = new Drawable[]
                {
                    new Box { Size = new Vector2(3, 14), Colour = Color4Extensions.FromHex(@"66ffcc") },
                    new OsuSpriteText { Text = title, Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold) },
                },
            });

            panel.Add(bottomPanels[index] = autoHeight
                ? new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Padding = new MarginPadding { Top = 36, Bottom = 14, Horizontal = 14 },
                }
                : new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = 32, Bottom = 10, Horizontal = 12 },
                });

            return panel;
        }

        private static Drawable note(string text) => new OsuSpriteText
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Text = text,
            Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold),
            Colour = Color4.White.Opacity(0.6f),
        };

        private static Drawable rounded(Vector2 position, Vector2 size, ColourInfo colour, float radius) => new Container
        {
            Position = position,
            Size = size,
            CornerRadius = radius,
            Masking = true,
            Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
        };

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        /// <summary>A play just finished has no pp yet (the server works it out after): work it out here.</summary>
        private void calculatePerformance(OsuSpriteText target)
        {
            var token = cancellation.Token;

            Task.Run(async () =>
            {
                var attributes = await difficultyCache.GetDifficultyAsync(score.BeatmapInfo!, score.Ruleset, score.Mods, token).ConfigureAwait(false);
                if (attributes?.DifficultyAttributes == null)
                    return;

                var calculator = Somtum.Plara.PlaraCalculators.CreatePerformanceCalculator(score.Ruleset.CreateInstance());
                if (calculator == null)
                    return;

                var result = await calculator.CalculateAsync(score, attributes.Value.DifficultyAttributes, token).ConfigureAwait(false);
                Schedule(() => target.Text = $"{result.Total:N0}");
            }, token);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // TumThai: the star rating with this play's mods, as on the results page.
            var token = cancellation.Token;
            difficultyCache.GetDifficultyAsync(score.BeatmapInfo!, score.Ruleset, score.Mods, token)
                           .ContinueWith(t =>
                           {
                               // a map the calculator couldn't load comes back as 0 stars: keep the map's own rating then
                               if (t.GetResultSafely() is not StarDifficulty difficulty || (difficulty.Stars <= 0 && score.BeatmapInfo!.StarRating > 0))
                                   return;

                               Schedule(() =>
                               {
                                   if (token.IsCancellationRequested)
                                       return;

                                   starRating.Current.Value = difficulty;
                                   var colour = colours.ForStarDifficultyOnDark(difficulty.Stars);
                                   foreach (var d in difficultyLine)
                                       d.Colour = colour;
                               });
                           }, TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        protected override void Dispose(bool isDisposing)
        {
            cancellation.Cancel();
            base.Dispose(isDisposing);
        }

        /// <summary>
        /// Caches static chart drawables (e.g. <see cref="HitEventTimingDistributionGraph"/>) into an offscreen FBO
        /// once their initial scheduled layout and 300ms bar entrance animation settle.
        /// </summary>
        private partial class SettlingCachedBuffer : BufferedContainer
        {
            private double? startTime;
            private bool settled;

            public SettlingCachedBuffer()
                : base(cachedFrameBuffer: true)
            {
                RelativeSizeAxes = Axes.Both;
            }

            protected override void Update()
            {
                base.Update();

                startTime ??= Time.Current;

                if (Time.Current - startTime.Value <= 450)
                {
                    ForceRedraw();
                }
                else if (!settled)
                {
                    settled = true;
                    ForceRedraw();
                }
            }
        }
    }
}
