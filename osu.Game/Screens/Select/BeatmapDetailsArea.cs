// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Performance;
using osuTK;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// The left portion of the song select screen which houses the metadata or leaderboards wedge, along with controls
    /// to switch between them and adjust specifics.
    /// </summary>
    public partial class BeatmapDetailsArea : VisibilityContainer
    {
        private Header header = null!;
        private Container contentContainer = null!;
        private IBindable<InterfaceTheme> interfaceTheme = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        public BeatmapDetailsArea()
        {
            RelativeSizeAxes = Axes.X;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            const float header_height = 35f;

            InternalChildren = new Drawable[]
            {
                new ShearAligningWrapper(header = new Header
                {
                    Shear = -OsuGame.SHEAR,
                    RelativeSizeAxes = Axes.X,
                    Height = header_height,
                }),
                new ShearAligningWrapper(contentContainer = new Container
                {
                    Shear = -OsuGame.SHEAR,
                    Padding = new MarginPadding { Top = header_height },
                    RelativeSizeAxes = Axes.Both,
                })
                {
                    Depth = 1f,
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            interfaceTheme = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);
            interfaceTheme.BindValueChanged(t =>
            {
                bool isStable = t.NewValue.IsThemed();
                header.Shear = isStable ? Vector2.Zero : -OsuGame.SHEAR;
                contentContainer.Shear = isStable ? Vector2.Zero : -OsuGame.SHEAR;
                contentContainer.Padding = new MarginPadding { Top = isStable ? 42f : 35f };
            }, true);

            header.Type.BindValueChanged(_ => updateDisplay(), true);
        }

        protected override void PopIn()
        {
            double duration = PotatoMode.UltraActive ? 0 : SongSelect.ENTER_DURATION;
            this.MoveToX(0, duration, Easing.OutQuint)
                .FadeIn(duration / 3, Easing.In);
        }

        protected override void PopOut()
        {
            double duration = PotatoMode.UltraActive ? 0 : SongSelect.ENTER_DURATION;
            this.MoveToX(-150, duration, Easing.OutQuint)
                .FadeOut(duration / 3, Easing.In);
        }

        private Drawable? currentContent;

        private void updateDisplay()
        {
            if (currentContent != null)
            {
                currentContent.Hide();
                currentContent.Expire();
            }

            switch (header.Type.Value)
            {
                default:
                case Header.Selection.Details:
                    currentContent = new MetadataScrollWrapper(new BeatmapMetadataWedge());
                    break;

                case Header.Selection.Ranking:
                    currentContent = new BeatmapLeaderboardWedge
                    {
                        Scope = { BindTarget = header.Scope },
                        Sorting = { BindTarget = header.Sorting },
                        FilterBySelectedMods = { BindTarget = header.FilterBySelectedMods },
                        Variant = { BindTarget = header.Variant },
                    };

                    break;
            }

            contentContainer.Add(currentContent);
            currentContent.Show();
        }

        public void Refresh()
        {
            if (currentContent is BeatmapLeaderboardWedge leaderboardWedge)
                leaderboardWedge.RefetchScores();
        }

        private sealed partial class MetadataScrollWrapper : OsuScrollContainer
        {
            private readonly BeatmapMetadataWedge wedge;

            public MetadataScrollWrapper(BeatmapMetadataWedge wedge)
            {
                this.wedge = wedge;
                RelativeSizeAxes = Axes.Both;
                ScrollbarVisible = false;
                ClampExtension = 20;
                Child = wedge;
            }

            public override void Show() => wedge.Show();

            public override void Hide() => wedge.Hide();
        }
    }
}
