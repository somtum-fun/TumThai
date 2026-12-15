// Copyright (c) GooGuTeam & Torii. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Ranking
{
    public partial class V2ResultsFooter : CompositeDrawable
    {
        public const float DESIGN_HEIGHT = ScreenFooter.HEIGHT;

        public Action? BackAction { get; init; }
        public Action? RankingAction { get; init; }
        public Action? DetailsAction { get; init; }
        public Action? RetryAction { get; init; }
        public ScoreInfo? Score { get; init; }

        /// <summary>
        /// TumThai: the Rev 11 mockups' footer: Watch Replay, Download, Screenshot, Ranking, More Info, and Play Again as a
        /// big button on the right.
        /// </summary>
        public bool Rev11Layout { get; init; }
        public bool AllowWatchingReplay { get; init; }

        public readonly BindableBool DetailsVisible = new BindableBool();
        public readonly BindableBool LeaderboardVisible = new BindableBool();

        public ScreenBackButton BackButton { get; private set; } = null!;
        public ScreenFooterButton ExportButton { get; private set; } = null!;
        public ScreenFooterButton RankingButton { get; private set; } = null!;
        public ScreenFooterButton DetailsButton { get; private set; } = null!;
        public ScreenFooterButton ReplayButton { get; private set; } = null!;
        public ScreenFooterButton RetryButton { get; private set; } = null!;

        protected override void Update()
        {
            base.Update();
            fitRetryButton();
        }

        private const float retry_full_width = 320;
        private const float retry_min_width = 160;
        private const float retry_gap = 16;

        /// <summary>
        /// TumThai: Rev 11's "Play again" is pinned to the bottom right at 320 wide and the footer buttons run from the left, so on
        /// a narrow layout (phones) they ran into each other. It now takes what's left of the row, and when that's too little it
        /// sits just above the footer instead.
        /// </summary>
        private void fitRetryButton()
        {
            if (rev11RetryButton == null || buttonsFlow.Count == 0)
                return;

            float flowRight = ToLocalSpace(buttonsFlow.ScreenSpaceDrawQuad.TopRight).X;
            float available = DrawWidth - OsuGame.SCREEN_EDGE_MARGIN - flowRight - retry_gap;
            bool fitsInRow = available >= retry_min_width;

            float width = fitsInRow ? Math.Min(retry_full_width, available) : retry_min_width;
            float bottom = fitsInRow ? OsuGame.SCREEN_EDGE_MARGIN : DrawHeight + OsuGame.SCREEN_EDGE_MARGIN;

            if (Math.Abs(rev11RetryButton.Width - width) > 0.5f)
                rev11RetryButton.Width = width;
            if (Math.Abs(rev11RetryButton.Margin.Bottom - bottom) > 0.5f)
                rev11RetryButton.Margin = new MarginPadding { Right = OsuGame.SCREEN_EDGE_MARGIN, Bottom = bottom };
        }

        private ShearedButton? rev11RetryButton;

        private const int padding = 60;
        private const float delay_per_button = 30;

        // ���� ScreenFooter���ر����ֲü�����Ϊ��ťԲ�ǺͶ����ᳬ�� 50px �ĵ����߶�
        public override bool UpdateSubTreeMasking() => false;

        private FillFlowContainer<ScreenFooterButton> buttonsFlow = null!;
        private Box background = null!;
        private ScreenFooterButton screenshotButton = null!;
        private bool screenshotUploadMode;

        private readonly Bindable<DownloadState> replayState = new Bindable<DownloadState>();
        private bool exportWhenDownloaded;

        [Resolved]
        private ScoreManager scoreManager { get; set; } = null!;

        [Resolved]
        private ScoreModelDownloader downloader { get; set; } = null!;

        [Resolved]
        private OsuGame? game { get; set; }

        [Resolved]
        private OverlayColourProvider? colourProvider { get; set; }

        [Resolved(canBeNull: true)]
        private IAPIProvider? api { get; set; }

        public V2ResultsFooter()
        {
            RelativeSizeAxes = Axes.X;
            Height = ScreenFooter.HEIGHT;
            Anchor = Anchor.BottomLeft;
            Origin = Anchor.BottomLeft;
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, ScreenshotManager? screenshots)
        {
            ScreenFooterButton[] buttons =
            {
                ExportButton = new ScreenFooterButton
                {
                    Text = GlobalActionKeyBindingStrings.SaveReplay,
                    Icon = FontAwesome.Solid.Download,
                    AccentColour = colours.Blue2,
                    Hotkey = GlobalAction.ExportReplay,
                    Action = exportReplay,
                },
                screenshotButton = new ScreenFooterButton
                {
                    Text = ResultsScreenStrings.Screenshot,
                    Icon = FontAwesome.Solid.Camera,
                    AccentColour = colours.Pink1,
                    Action = () => _ = screenshots?.TakeScreenshotAsync(),
                    Enabled = { Value = screenshots != null },
                    TooltipText = GlobalActionKeyBindingStrings.TakeScreenshot,
                },
                RankingButton = new ScreenFooterButton
                {
                    Text = SongSelectStrings.Ranking,
                    Icon = FontAwesome.Solid.Sitemap,
                    AccentColour = colours.Purple1,
                    Action = () => RankingAction?.Invoke(),
                    Enabled = { Value = RankingAction != null },
                    TooltipText = SongSelectStrings.Ranking,
                },
                DetailsButton = new ScreenFooterButton
                {
                    Text = ResultsScreenStrings.MoreInfo,
                    Icon = FontAwesome.Solid.InfoCircle,
                    AccentColour = colours.Purple2,
                    Action = () => DetailsAction?.Invoke(),
                    Enabled = { Value = DetailsAction != null },
                    TooltipText = ResultsScreenStrings.MoreInfo,
                },
                ReplayButton = new ScreenFooterButton
                {
                    Text = ResultsScreenStrings.WatchReplay,
                    Icon = FontAwesome.Solid.Film,
                    AccentColour = colours.Yellow,
                    Hotkey = GlobalAction.SaveReplay,
                    Action = watchReplay,
                },
                RetryButton = new ScreenFooterButton
                {
                    Text = ResultsScreenStrings.PlayAgain,
                    Icon = FontAwesome.Solid.Redo,
                    AccentColour = colours.Green1,
                    Hotkey = GlobalAction.QuickRetry,
                    Action = () => RetryAction?.Invoke(),
                    Enabled = { Value = RetryAction != null },
                    TooltipText = ResultsScreenStrings.PlayAgain,
                },
            };

            if (Rev11Layout)
            {
                buttons = new[] { ReplayButton, ExportButton, screenshotButton, RankingButton, DetailsButton, RetryButton };
                ExportButton.Text = ResultsScreenStrings.Download;
            }

            InternalChildren = new Drawable[]
            {
                // 1. ������ɫ�ĵף����� ScreenFooter��
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider?.Background5 ?? Colour4.FromHex("#1C2125"),
                },
                // 2. ��ť��������λ�á������ȫ���� ScreenFooter��
                new Container
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Padding = new MarginPadding { Left = OsuGame.SCREEN_EDGE_MARGIN + ScreenBackButton.BUTTON_WIDTH + padding },
                    AutoSizeAxes = Axes.Both,
                    Child = buttonsFlow = new FillFlowContainer<ScreenFooterButton>
                    {
                        Name = "Visible footer buttons",
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Y = ScreenFooterButton.CORNER_RADIUS,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(7, 0),
                        AutoSizeAxes = Axes.Both,
                    }
                },
                // 3. ���ذ�ť����ȫ���� ScreenFooter��
                BackButton = new ScreenBackButton
                {
                    Margin = new MarginPadding { Bottom = OsuGame.SCREEN_EDGE_MARGIN, Left = OsuGame.SCREEN_EDGE_MARGIN },
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Action = () => BackAction?.Invoke(),
                },
                // 4. ȫ�� ESC ���ؼ�����������ȫ���� ScreenFooter��
                new ScreenFooter.InputReceptor
                {
                    OnBackPressed = () => BackButton.TriggerClick(),
                }
            };

            // ���Ӱ�ť������ ScreenFooter һģһ������������볡����
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                // AppearFromBottom fades the button back in, so alpha alone cannot hide unavailable actions.
                if (button == RetryButton && (RetryAction == null || Rev11Layout))
                    continue;

                buttonsFlow.Add(button);

                int index = i;
                button.OnLoadComplete += _ => button.AppearFromBottom(index * delay_per_button);
            }

            if (Score != null && AllowWatchingReplay)
                AddInternal(new ScoreDownloadTracker(Score) { State = { BindTarget = replayState } });

            if (Rev11Layout && RetryAction != null)
            {
                AddInternal(rev11RetryButton = new ShearedButton
                {
                    Width = retry_full_width,
                    Anchor = Anchor.BottomRight,
                    Origin = Anchor.BottomRight,
                    Margin = new MarginPadding { Right = OsuGame.SCREEN_EDGE_MARGIN, Bottom = OsuGame.SCREEN_EDGE_MARGIN },
                    Text = ResultsScreenStrings.PlayAgain,
                    LighterColour = Colour4.FromHex(@"4ab6f0"),
                    DarkerColour = Colour4.FromHex(@"2a8fd6"),
                    Action = () => RetryAction?.Invoke(),
                });
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            replayState.BindValueChanged(_ => updateReplayState(), true);
            DetailsVisible.BindValueChanged(visible =>
            {
                DetailsButton.Text = visible.NewValue ? ResultsScreenStrings.ScoreOverview : ResultsScreenStrings.MoreInfo;
                DetailsButton.TooltipText = visible.NewValue ? ResultsScreenStrings.ScoreOverview : ResultsScreenStrings.MoreInfo;
                DetailsButton.OverlayState.Value = visible.NewValue ? Visibility.Visible : Visibility.Hidden;
            }, true);
            LeaderboardVisible.BindValueChanged(visible =>
            {
                RankingButton.OverlayState.Value = visible.NewValue ? Visibility.Visible : Visibility.Hidden;
            }, true);
        }

        private void updateReplayState()
        {
            bool local = replayState.Value == DownloadState.LocallyAvailable;
            bool busy = replayState.Value is DownloadState.Downloading or DownloadState.Importing;
            bool available = AllowWatchingReplay && Score != null && (local || Score.HasOnlineReplay);

            if (replayState.Value == DownloadState.NotDownloaded)
                exportWhenDownloaded = false;

            ExportButton.Enabled.Value = available && !busy;
            ReplayButton.Enabled.Value = available && !busy;
            ReplayButton.TooltipText = busy ? ResultsScreenStrings.DownloadingReplay : available ? ResultsScreenStrings.WatchReplay : ResultsScreenStrings.ReplayUnavailable;
            ExportButton.TooltipText = busy ? ResultsScreenStrings.DownloadingReplay : available ? GlobalActionKeyBindingStrings.ExportReplay : ResultsScreenStrings.ReplayUnavailable;

            if (local && exportWhenDownloaded)
            {
                exportWhenDownloaded = false;
                _ = scoreManager.Export(Score!);
            }
        }

        private void watchReplay()
        {
            if (Score == null)
                return;

            if (replayState.Value == DownloadState.LocallyAvailable)
                game?.PresentScore(Score, ScorePresentType.Gameplay);
            else
                downloader.Download(Score);
        }

        private void exportReplay()
        {
            if (!ExportButton.Enabled.Value || Score == null)
                return;

            if (replayState.Value == DownloadState.LocallyAvailable)
                _ = scoreManager.Export(Score);
            else
            {
                exportWhenDownloaded = true;
                downloader.Download(Score);
            }
        }
    }
}
