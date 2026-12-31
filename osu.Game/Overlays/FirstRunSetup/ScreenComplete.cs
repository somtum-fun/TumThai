// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Screens;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Performance;
using osu.Game.Screens.Menu;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    public partial class ScreenComplete : WizardScreen
    {
        private Container logo = null!;

        internal Sprite LogoSprite { get; private set; } = null!;

        protected override void CreateLayout()
        {
            InternalChildren = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Ink },
                new DrawSizePreservingFillContainer
                {
                    TargetDrawSize = new Vector2(460, 620),
                    Child = new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Padding = new MarginPadding { Horizontal = 20 },
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Size = new Vector2(300),
                                Margin = new MarginPadding { Bottom = 24 },
                                Child = logo = createLogo(),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Font = OsuFont.GetFont(size: 56, weight: FontWeight.Bold),
                                Colour = SetupPalette.Paper,
                                Text = SetupStrings.Greeting,
                            },
                            new OsuTextFlowContainer(t => t.Font = OsuFont.GetFont(size: 21))
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                TextAnchor = Anchor.TopCentre,
                                Colour = SetupPalette.Mist,
                                Margin = new MarginPadding { Top = 8 },
                                Text = SetupStrings.FirstSong,
                            }
                        }
                    }
                }
            };
        }

        private Container createLogo() => new Container
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            RelativeSizeAxes = Axes.Both,
            Children = new Drawable[]
            {
                new Circle
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Scale = OsuLogo.SCALE_ADJUST,
                    Colour = ColourInfo.GradientVertical(Colour4.FromHex("86B06C"), Colour4.FromHex("5F824B")),
                },
                LogoSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = Dependencies.Get<TextureStore>().Get(@"Menu/logo"),
                }
            }
        };

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            if (!PotatoMode.UltraActive)
                logo.ScaleTo(0.9f).ScaleTo(1, 420, Easing.OutBack);
        }
    }
}
