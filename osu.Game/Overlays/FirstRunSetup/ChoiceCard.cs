// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai: one answer in a first-run setup choice: a picture (if there is one), a title and a line of text.
    /// The picked one gets a highlighted border.
    /// </summary>
    public partial class ChoiceCard : OsuClickableContainer
    {
        private readonly LocalisableString title;
        private readonly LocalisableString description;
        private readonly string? previewTexture;

        internal Func<Drawable>? FallbackPreview { get; init; }

        private Box background = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private bool selected;

        public bool Selected
        {
            get => selected;
            set
            {
                selected = value;

                if (IsLoaded)
                    updateState();
            }
        }

        public ChoiceCard(LocalisableString title, LocalisableString description, string? previewTexture, Action onPicked)
        {
            this.title = title;
            this.description = description;
            this.previewTexture = previewTexture;

            Action = onPicked;
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Masking = true;
            CornerRadius = 10;
        }

        [BackgroundDependencyLoader]
        private void load(LargeTextureStore textures)
        {
            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Padding = new MarginPadding(10),
                Spacing = new Vector2(6),
            };

            Texture? preview = previewTexture != null ? textures.Get(previewTexture) : null;

            if (preview != null)
            {
                flow.Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 160,
                    Masking = true,
                    CornerRadius = 6,
                    Child = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        FillMode = FillMode.Fill,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Texture = preview,
                    },
                });
            }
            else if (FallbackPreview != null)
            {
                flow.Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 220,
                    Child = FallbackPreview(),
                });
            }

            flow.AddRange(new Drawable[]
            {
                new OsuSpriteText
                {
                    Text = title,
                    Font = OsuFont.Default.With(size: 20, weight: FontWeight.Bold),
                },
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: 14))
                {
                    Text = description,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
            });

            Children = new Drawable[]
            {
                background = new Box { RelativeSizeAxes = Axes.Both },
                flow,
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateState();
        }

        protected override bool OnHover(HoverEvent e)
        {
            updateState();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            updateState();
            base.OnHoverLost(e);
        }

        private void updateState()
        {
            BorderThickness = selected ? 3 : 0;
            BorderColour = colourProvider.Highlight1;
            background.FadeColour(selected ? colourProvider.Background3 : IsHovered ? colourProvider.Background4 : colourProvider.Background5, 150, Easing.OutQuint);
        }
    }
}
