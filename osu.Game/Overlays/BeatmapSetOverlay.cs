// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Audio;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays.BeatmapSet;
using osu.Game.Overlays.BeatmapSet.Scores;
using osu.Game.Overlays.Comments;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays
{
    public partial class BeatmapSetOverlay : OnlineOverlay<BeatmapSetHeader>
    {
        public const float Y_PADDING = 25;
        public const float RIGHT_WIDTH = 275;

        private readonly Bindable<APIBeatmapSet> beatmapSet = new Bindable<APIBeatmapSet>();

        [Resolved]
        private IAPIProvider api { get; set; }

        [Resolved]
        private OsuConfigManager config { get; set; }

        [Resolved(CanBeNull = true)]
        private PreviewTrackManager previewTrackManager { get; set; }

        private IBindable<APIUser> apiUser;
        private IBindable<bool> showAiGenerated;

        private readonly HashSet<int> acknowledgedAiSetIds = new HashSet<int>();
        private APIBeatmapSet acknowledgedAiSetInstance;

        private readonly AiGeneratedWarningBanner aiWarningBanner;
        private readonly AiContentAlertGate aiAlertGate;

        private (BeatmapSetLookupType type, int id)? lastLookup;

        public BeatmapSetOverlay()
            : base(OverlayColourScheme.Blue)
        {
            Info info;
            CommentsSection comments;

            Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 20),
                Children = new Drawable[]
                {
                    aiWarningBanner = new AiGeneratedWarningBanner(),
                    info = new Info
                    {
                        Beatmap = { BindTarget = Header.HeaderContent.Picker.Beatmap }
                    },
                    new ScoresContainer
                    {
                        Beatmap = { BindTarget = Header.HeaderContent.Picker.Beatmap },
                        // TumThai: a custom ruleset's tab shows its board.
                        SomtumRuleset = { BindTarget = Header.Ruleset },
                    },
                    comments = new CommentsSection()
                }
            };

            Waves.Add(aiAlertGate = new AiContentAlertGate(
                acknowledgeCurrentSet,
                alwaysShowAiBeatmaps,
                Hide));

            Header.BeatmapSet.BindTo(beatmapSet);
            info.BeatmapSet.BindTo(beatmapSet);
            comments.BeatmapSet.BindTo(beatmapSet);
            aiWarningBanner.BeatmapSet.BindTo(beatmapSet);

            Header.HeaderContent.Picker.Beatmap.ValueChanged += _ => ScrollFlow.ScrollToStart();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            apiUser = api.LocalUser.GetBoundCopy();
            apiUser.BindValueChanged(_ => Schedule(() =>
            {
                if (api.IsLoggedIn)
                    performFetch();
            }));

            showAiGenerated = config.GetBindable<bool>(OsuSetting.ShowOnlineAiGeneratedContent);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            beatmapSet.BindValueChanged(_ => updateAiState());
            showAiGenerated.BindValueChanged(_ => updateAiState(), true);
        }

        private bool isSetAcknowledged(APIBeatmapSet set)
        {
            if (set == null)
                return false;

            if (ReferenceEquals(set, acknowledgedAiSetInstance))
                return true;

            return set.OnlineID > 0 && acknowledgedAiSetIds.Contains(set.OnlineID);
        }

        private void acknowledgeCurrentSet()
        {
            var current = beatmapSet.Value;
            if (current == null)
                return;

            acknowledgedAiSetInstance = current;
            if (current.OnlineID > 0)
                acknowledgedAiSetIds.Add(current.OnlineID);

            updateAiState();
        }

        private void alwaysShowAiBeatmaps()
        {
            config.SetValue(OsuSetting.ShowOnlineAiGeneratedContent, true);
            updateAiState();
        }

        private void updateAiState()
        {
            var set = beatmapSet.Value;
            bool shouldGate = set != null && set.HasAiGeneratedContent && showAiGenerated?.Value != true && !isSetAcknowledged(set);

            if (shouldGate)
            {
                previewTrackManager?.StopAnyPlaying();
                ScrollFlow.ScrollToStart(false);
                aiAlertGate.UpdatePolicyUrl($"{api.Endpoints.WebsiteUrl}/wiki/Rules/AI_policy");
                aiAlertGate.Show();
            }
            else
            {
                aiAlertGate.Hide();
            }
        }

        protected override BeatmapSetHeader CreateHeader() => new BeatmapSetHeader();

        protected override Color4 BackgroundColour => ColourProvider.Background6;

        protected override void PopOutComplete()
        {
            base.PopOutComplete();
            beatmapSet.Value = null;
        }

        public void FetchAndShowBeatmap(int beatmapId)
        {
            lastLookup = (BeatmapSetLookupType.BeatmapId, beatmapId);
            beatmapSet.Value = null;

            performFetch();
            Show();
        }

        public void FetchAndShowBeatmapSet(int beatmapSetId)
        {
            lastLookup = (BeatmapSetLookupType.SetId, beatmapSetId);

            beatmapSet.Value = null;

            performFetch();
            Show();
        }

        /// <summary>
        /// Show an already fully-populated beatmap set.
        /// </summary>
        /// <param name="set">The set to show.</param>
        public void ShowBeatmapSet(APIBeatmapSet set)
        {
            beatmapSet.Value = set;
            Show();
        }

        private void performFetch()
        {
            if (!api.IsLoggedIn)
                return;

            if (lastLookup == null)
                return;

            var req = new GetBeatmapSetRequest(lastLookup.Value.id, lastLookup.Value.type);
            req.Success += res =>
            {
                beatmapSet.Value = res;
                if (lastLookup.Value.type == BeatmapSetLookupType.BeatmapId)
                    Header.HeaderContent.Picker.Beatmap.Value = Header.BeatmapSet.Value.Beatmaps.First(b => b.OnlineID == lastLookup.Value.id);
            };
            API.Queue(req);
        }

        public partial class AiGeneratedWarningBanner : Container
        {
            public readonly Bindable<APIBeatmapSet> BeatmapSet = new Bindable<APIBeatmapSet>();

            private readonly LinkFlowContainer textFlow;

            [Resolved]
            private IAPIProvider api { get; set; }

            public AiGeneratedWarningBanner()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Alpha = 0;

                Color4 accent = Color4Extensions.FromHex(@"E08A1E");

                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"2B1D0E"),
                    },
                    new Box
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Height = 2,
                        Colour = accent.Opacity(0.75f),
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding
                        {
                            Vertical = 12,
                            Horizontal = HORIZONTAL_PADDING,
                        },
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(18),
                                Icon = FontAwesome.Solid.ExclamationTriangle,
                                Colour = accent,
                            },
                            textFlow = new LinkFlowContainer(s => s.Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold))
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Padding = new MarginPadding { Left = 28 },
                            },
                        },
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                BeatmapSet.BindValueChanged(set =>
                {
                    if (set.NewValue?.HasAiGeneratedContent == true)
                    {
                        rebuildText();
                        Show();
                    }
                    else
                    {
                        Hide();
                    }
                }, true);
            }

            private void rebuildText()
            {
                textFlow.Clear();
                textFlow.AddText(@"This beatmap is marked as AI-generated. It can be played for fun, but cannot be Ranked or Loved. ", t => t.Colour = Color4Extensions.FromHex(@"FFE2B8"));
                textFlow.AddLink(@"Read AI policy", $"{api.Endpoints.WebsiteUrl}/wiki/Rules/AI_policy");
            }
        }

        public partial class AiContentAlertGate : Container
        {
            public bool IsGated { get; private set; }

            public override bool HandlePositionalInput => IsGated;
            public override bool PropagatePositionalInputSubTree => IsGated;

            private readonly Box background;
            private readonly Box cardBackground;
            private readonly RoundedButton showButton;
            private readonly RoundedButton alwaysShowButton;
            private readonly RoundedButton closeButton;
            private readonly LinkFlowContainer policyLinkFlow;

            public AiContentAlertGate(Action onShowBeatmap, Action onAlwaysShow, Action onClose)
            {
                RelativeSizeAxes = Axes.Both;
                Alpha = 0;

                Color4 accent = Color4Extensions.FromHex(@"E08A1E");

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Width = 500,
                        AutoSizeAxes = Axes.Y,
                        Masking = true,
                        CornerRadius = 10,
                        BorderThickness = 1.5f,
                        BorderColour = accent.Opacity(0.65f),
                        Children = new Drawable[]
                        {
                            cardBackground = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                            },
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Padding = new MarginPadding(30),
                                Spacing = new Vector2(0, 14),
                                Children = new Drawable[]
                                {
                                    new SpriteIcon
                                    {
                                        Anchor = Anchor.TopCentre,
                                        Origin = Anchor.TopCentre,
                                        Size = new Vector2(40),
                                        Icon = FontAwesome.Solid.ExclamationTriangle,
                                        Colour = accent,
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.TopCentre,
                                        Origin = Anchor.TopCentre,
                                        Text = @"Warning: AI-Generated Content",
                                        Font = OsuFont.GetFont(size: 22, weight: FontWeight.Bold),
                                    },
                                    new OsuTextFlowContainer(s => s.Font = OsuFont.GetFont(size: 15))
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        TextAnchor = Anchor.TopCentre,
                                        Text = @"This beatmap has been marked as containing AI-generated content. AI-generated beatmaps may be uploaded to play for fun, but cannot be Ranked or Loved.",
                                    },
                                    policyLinkFlow = new LinkFlowContainer(s => s.Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold))
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        TextAnchor = Anchor.TopCentre,
                                    },
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 8),
                                        Margin = new MarginPadding { Top = 6 },
                                        Children = new Drawable[]
                                        {
                                            showButton = new RoundedButton
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 40,
                                                Text = @"Show beatmap",
                                                Action = onShowBeatmap,
                                            },
                                            alwaysShowButton = new RoundedButton
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 40,
                                                Text = @"Always show AI-generated beatmaps",
                                                Action = onAlwaysShow,
                                            },
                                            closeButton = new RoundedButton
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 40,
                                                Text = @"Close",
                                                Action = onClose,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                };
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider, OsuColour colours)
            {
                background.Colour = colourProvider.Background6;
                cardBackground.Colour = colourProvider.Background5;
                showButton.BackgroundColour = colourProvider.Colour3;
                alwaysShowButton.BackgroundColour = colourProvider.Background3;
                closeButton.BackgroundColour = colours.DangerousButtonColour;
            }

            public void UpdatePolicyUrl(string url)
            {
                policyLinkFlow.Clear();
                policyLinkFlow.AddLink(@"Read AI policy", url);
            }

            public override void Show()
            {
                IsGated = true;
                this.FadeIn(150, Easing.OutQuint);
            }

            public override void Hide()
            {
                IsGated = false;
                this.FadeOut(150, Easing.OutQuint);
            }

            protected override bool OnHover(HoverEvent e) => true;

            protected override bool OnMouseDown(MouseDownEvent e) => true;

            protected override bool OnClick(ClickEvent e) => true;

            protected override bool OnScroll(ScrollEvent e) => true;
        }

        private partial class CommentsSection : BeatmapSetLayoutSection
        {
            public readonly Bindable<APIBeatmapSet> BeatmapSet = new Bindable<APIBeatmapSet>();

            public CommentsSection()
            {
                CommentsContainer comments;

                Add(comments = new CommentsContainer());

                BeatmapSet.BindValueChanged(beatmapSet =>
                {
                    if (beatmapSet.NewValue?.OnlineID > 0)
                    {
                        Show();
                        comments.ShowComments(CommentableType.Beatmapset, beatmapSet.NewValue.OnlineID);
                    }
                    else
                    {
                        Hide();
                    }
                }, true);
            }
        }
    }
}
