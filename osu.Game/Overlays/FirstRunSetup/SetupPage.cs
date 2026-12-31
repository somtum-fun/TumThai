// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    internal static class SetupPalette
    {
        public static readonly Colour4 Ink = Colour4.FromHex("142122");
        public static readonly Colour4 Surface = Colour4.FromHex("233233");
        public static readonly Colour4 Hover = Colour4.FromHex("344848");
        public static readonly Colour4 Paper = Colour4.FromHex("F2F8EF");
        public static readonly Colour4 Mist = Colour4.FromHex("B7C8C6");
        public static readonly Colour4 Pink = Colour4.FromHex("FF66AA");
        public static readonly Colour4 Lime = Colour4.FromHex("CCFA76");
        public static readonly Colour4 LimeShade = Colour4.FromHex("9DDC60");
        public static readonly Colour4 Peach = Colour4.FromHex("FFB486");
        public static readonly Colour4 Lilac = Colour4.FromHex("CAB9FF");
    }

    /// <summary>The three short pages share a layout. Detailed settings use their own full-size wizard screens.</summary>
    public abstract partial class SetupPage : WizardScreen
    {
        [Resolved(canBeNull: true)]
        protected FirstRunSetupOverlay? Setup { get; private set; }

        protected abstract int Page { get; }

        protected void OpenDetail<T>() where T : WizardScreen, new() => Setup?.OpenDetail<T>();

        private Container cover = null!;
        private Container body = null!;
        private Container padding = null!;
        private FillFlowContainer progress = null!;
        private OsuSpriteText step = null!;
        private Container hint = null!;
        private Container viewport = null!;
        private (bool Narrow, bool Short)? layout;

        protected override void CreateLayout()
        {
            var accent = Page == 1 ? SetupPalette.Pink : Page == 2 ? SetupPalette.Peach : SetupPalette.Lilac;
            InternalChildren = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Ink },
                cover = new Container
                {
                    Masking = true,
                    RelativeSizeAxes = Axes.Both,
                    CornerRadius = 14,
                    Width = 0.36f,
                    Child = new SetupArtwork(Page),
                },
                body = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Width = 0.64f,
                    Child = padding = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 36,
                                Children = new Drawable[]
                                {
                                    progress = new FillFlowContainer
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(5, 0)
                                    },
                                    step = new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                                        Colour = accent,
                                    },
                                    new OsuClickableContainer
                                    {
                                        Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight,
                                        Size = new Vector2(38), Action = () => Setup?.Hide(),
                                        TooltipText = SetupStrings.Close,
                                        Child = new SpriteIcon
                                        {
                                            Anchor = Anchor.Centre, Origin = Anchor.Centre,
                                            Icon = FontAwesome.Solid.Times,
                                            Size = new Vector2(17), Colour = SetupPalette.Mist,
                                        }
                                    }
                                }
                            },
                            hint = new Container
                            {
                                RelativeSizeAxes = Axes.X, Height = 42,
                                Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft,
                                Children = new Drawable[]
                                {
                                    new Box { RelativeSizeAxes = Axes.X, Height = 1, Colour = SetupPalette.Hover },
                                    new SpriteIcon
                                    {
                                        Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft, Y = -3,
                                        Size = new Vector2(17), Icon = FontAwesome.Solid.InfoCircle, Colour = accent
                                    },
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Padding = new MarginPadding { Left = 28 },
                                        Child = new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X, Font = OsuFont.GetFont(size: 16),
                                            Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft, Y = -2,
                                            Text = SetupStrings.Hint(Page), Colour = SetupPalette.Mist,
                                        }
                                    }
                                }
                            },
                            viewport = new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = new OsuScrollContainer(Direction.Vertical)
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ScrollbarOverlapsContent = false,
                                    Child = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Children = new Drawable[]
                                        {
                                            new OsuTextFlowContainer(c => c.Font = OsuFont.GetFont(size: 43, weight: FontWeight.Bold))
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Colour = SetupPalette.Paper,
                                                Text = SetupStrings.Title(Page),
                                            },
                                            new OsuTextFlowContainer(c => c.Font = OsuFont.GetFont(size: 20))
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Margin = new MarginPadding { Top = 6, Bottom = 26 },
                                                Colour = SetupPalette.Mist,
                                                Text = SetupStrings.Description(Page),
                                            },
                                            Content = new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X, AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Vertical,
                                                Spacing = new Vector2(0, 14)
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            RefreshProgress();
        }

        protected void RefreshProgress()
        {
            int count = Setup?.QuickSetup == true ? 2 : 3;
            progress.Clear();
            for (int i = 1; i <= count; i++)
                progress.Add(new Container
                {
                    Size = new Vector2(26, 5),
                    CornerRadius = 2.5f,
                    Masking = true,
                    Child = new Box { RelativeSizeAxes = Axes.Both, Colour = i <= Page ? step.Colour : SetupPalette.Hover }
                });

            step.X = count * 31 + 10;
            step.Text = SetupStrings.Progress(Page, count);
        }

        protected override void Update()
        {
            base.Update();
            bool small = DrawWidth < 810 || DrawWidth < DrawHeight;
            bool shortScreen = DrawHeight < 535;
            if (layout == (small, shortScreen))
                return;

            layout = (small, shortScreen);
            hint.Alpha = shortScreen ? 0 : 1;
            viewport.Padding = shortScreen ? new MarginPadding { Top = 42 } : new MarginPadding { Top = 62, Bottom = 48 };
            cover.Alpha = small ? 0 : 1;
            body.Width = small ? 1 : 0.64f;
            padding.Padding = new MarginPadding { Horizontal = small ? 20 : 36, Vertical = shortScreen ? 8 : small ? 12 : 24 };
        }

        protected static Drawable Pair(Drawable left, Drawable right) => new GridContainer
        {
            RelativeSizeAxes = Axes.X, AutoSizeAxes = Axes.Y,
            ColumnDimensions = new[] { new Dimension(), new Dimension(GridSizeMode.Absolute, 12), new Dimension() },
            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
            Content = new[] { new[] { left, Empty(), right } },
        };
    }

    public partial class SetupRow : OsuClickableContainer
    {
        private readonly OsuSpriteText detail;
        private readonly Box background;
        private readonly SpriteIcon arrow;
        private readonly Colour4 accent;
        private bool selected;

        public LocalisableString Detail
        {
            get => detail.Text;
            set => detail.Text = value;
        }

        public bool Selected
        {
            get => selected;
            set
            {
                selected = value;
                applyState();
            }
        }

        public SetupRow(IconUsage icon, LocalisableString title, LocalisableString subtitle, Action action, Colour4? tint = null)
        {
            Action = action;
            RelativeSizeAxes = Axes.X;
            Height = 74;
            Masking = true;
            CornerRadius = 14;
            BorderColour = accent = tint ?? SetupPalette.Pink;
            Children = new Drawable[]
            {
                background = new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Surface },
                new Circle
                {
                    Size = new Vector2(38), Origin = Anchor.CentreLeft, Anchor = Anchor.CentreLeft,
                    X = 14, Colour = accent.Opacity(0.11f)
                },
                new SpriteIcon
                {
                    Size = new Vector2(19), Origin = Anchor.Centre, Anchor = Anchor.CentreLeft,
                    X = 33, Icon = icon, Colour = accent,
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = 66, Right = 38 },
                    Children = new Drawable[]
                    {
                        new TruncatingSpriteText
                        {
                            Font = OsuFont.GetFont(size: 19, weight: FontWeight.SemiBold),
                            Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft, Y = -10,
                            RelativeSizeAxes = Axes.X,
                            Text = title, Colour = SetupPalette.Paper,
                        },
                        detail = new TruncatingSpriteText
                        {
                            Font = OsuFont.GetFont(size: 16),
                            Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft, Y = 11,
                            RelativeSizeAxes = Axes.X,
                            Text = subtitle, Colour = SetupPalette.Mist,
                        },
                    }
                },
                arrow = new SpriteIcon
                {
                    Anchor = Anchor.CentreRight, Origin = Anchor.Centre,
                    Size = new Vector2(13), X = -22, Colour = SetupPalette.Mist,
                    Icon = FontAwesome.Solid.ChevronRight
                }
            };
        }

        protected override bool OnHover(HoverEvent e)
        {
            applyState();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);
            applyState();
        }

        private void applyState()
        {
            BorderThickness = selected ? 2 : 0;
            background.FadeColour(IsHovered ? SetupPalette.Hover : SetupPalette.Surface, 120, Easing.OutQuint);
            arrow.Icon = selected ? FontAwesome.Solid.Check : FontAwesome.Solid.ChevronRight;
            arrow.Colour = selected || IsHovered ? accent : SetupPalette.Mist;
        }
    }
}
