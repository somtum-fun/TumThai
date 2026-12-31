// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Performance;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>Flat illustrations with separate moving parts. SVG sources are in assets/first-run.</summary>
    internal partial class SetupArtwork : CompositeDrawable
    {
        private static readonly Colour4 playfield = Colour4.FromHex("32232F");
        private readonly int page;
        private readonly Container scene = new Container
        {
            Size = new Vector2(400),
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
        };

        public SetupArtwork(int page)
        {
            this.page = page;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(LargeTextureStore textures)
        {
            AddInternal(new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = page == 3 ? Colour4.FromHex("483E62") : playfield,
            });
            AddInternal(new DrawSizePreservingFillContainer { TargetDrawSize = new Vector2(444), Child = scene });

            switch (page)
            {
                case 1:
                    addHitCircle();
                    break;

                case 2:
                    addSlider();
                    break;

                case 3:
                    scene.Rotation = -9;
                    scene.Add(new Container
                    {
                        Position = new Vector2(47, 62),
                        Size = new Vector2(316),
                        Masking = true,
                        CornerRadius = 36,
                        Child = new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Ink.Opacity(0.19f) }
                    });
                    scene.Add(new Sprite { Texture = textures.Get("FirstRun/mixer"), Size = scene.Size });
                    addControls();
                    break;
            }
        }

        private void addHitCircle()
        {
            const float diameter = 254;
            var approach = new CircularContainer
            {
                Name = "Approach ring",
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(diameter),
                Scale = new Vector2(1.35f),
                Masking = true,
                BorderThickness = 4,
                BorderColour = SetupPalette.Pink,
                Child = new Box { RelativeSizeAxes = Axes.Both, Colour = playfield },
            };
            if (!PotatoMode.UltraActive)
            {
                approach.OnLoadComplete += d => d.ScaleTo(1.54f).FadeInFromZero(240)
                    .ScaleTo(1, 1650).Then().FadeOut(140).Then().Delay(550).Loop();
            }

            scene.Add(approach);
            scene.Add(new CircularContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(diameter),
                Masking = true,
                BorderThickness = 12,
                BorderColour = Colour4.White,
                Children = new Drawable[]
                {
                    new Box { Name = "Hit circle fill", RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Pink },
                    // Keep the oversized numeral sharp at every UI scale.
                    new SmoothPath
                    {
                        Name = "Hit circle 1",
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        X = -6,
                        AutoSizeAxes = Axes.Both,
                        PathRadius = 11,
                        Vertices = new[] { new Vector2(0, 17), new Vector2(22, 0), new Vector2(22, 72) },
                        Colour = Colour4.White,
                    },
                },
            });
        }

        private void addSlider()
        {
            // A linear X and a sine-eased Y trace the same curve in both directions.
            static Vector2 point(float t) => new Vector2(76 + 248 * t, 200 + 98 * MathF.Cos(MathF.PI * t));

            // Path bounds include the origin. Centre both strokes around it so their radii stay concentric.
            var vertices = new Vector2[65];
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = point((float)i / (vertices.Length - 1)) - scene.Size / 2;

            addTrack(55, Colour4.White);
            addTrack(49, Colour4.FromHex("69364F"));

            for (int i = 1; i < 4; i++)
            {
                scene.Add(new Circle
                {
                    Origin = Anchor.Centre,
                    Position = point(i / 4f),
                    Size = new Vector2(12),
                    Colour = SetupPalette.Peach,
                });
            }

            var start = point(0);
            var end = point(1);
            scene.Add(new SpriteIcon { Origin = Anchor.Centre, Position = start, Icon = FontAwesome.Solid.ArrowRight, Size = new Vector2(42) });
            scene.Add(new SpriteIcon { Origin = Anchor.Centre, Position = end, Icon = FontAwesome.Solid.ArrowLeft, Size = new Vector2(42) });

            var ball = new CircularContainer
            {
                Name = "Slider ball",
                Origin = Anchor.Centre,
                Position = start,
                Size = new Vector2(136),
                Masking = true,
                BorderThickness = 3,
                BorderColour = SetupPalette.Pink,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Pink.Opacity(0.18f) },
                    new Circle { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new Vector2(92) },
                    new Circle { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new Vector2(82), Colour = SetupPalette.Pink },
                }
            };
            if (!PotatoMode.UltraActive)
            {
                const double duration = 1450;
                ball.OnLoadComplete += d => d.MoveToX(end.X, duration).MoveToY(end.Y, duration, Easing.InOutSine)
                    .Then().Delay(180).MoveToX(start.X, duration).MoveToY(start.Y, duration, Easing.InOutSine)
                    .Then().Delay(180).Loop();
            }

            scene.Add(ball);

            void addTrack(float radius, Colour4 colour) => scene.Add(new SmoothPath
            {
                Name = "Slider track",
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                PathRadius = radius,
                Vertices = vertices,
                Colour = colour,
            });
        }

        private void addControls()
        {
            // A decorative waveform, independent of the player's audio and volume settings.
            int[] heights = { 8, 14, 22, 16, 34, 54, 29, 18, 9, 18, 26, 38, 54, 46, 22, 12, 8, 18, 36, 50, 30, 15, 9 };
            for (int i = 0; i < heights.Length; i++)
            {
                int peak = heights[i];
                var bar = new Circle
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(90 + 10 * i, 122),
                    Size = new Vector2(6, peak),
                    Colour = SetupPalette.Lime
                };
                if (!PotatoMode.UltraActive)
                {
                    double duration = 260 + 37 * (i % 5);
                    bar.OnLoadComplete += d => d.ResizeHeightTo(8, duration, Easing.InOutSine).Then()
                        .ResizeHeightTo(peak, duration, Easing.InOutSine).Loop();
                }

                scene.Add(bar);
            }

            addFader(113, 228, SetupPalette.Lilac);
            addFader(200, 291, SetupPalette.Peach);
            addFader(287, 249, Colour4.FromHex("FFFDE7"));

            void addFader(float x, float y, Colour4 colour)
            {
                var cap = new Container
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(x, y),
                    Size = new Vector2(52, 36),
                    Masking = true,
                    CornerRadius = 10,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = colour },
                        new Circle
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Size = new Vector2(25, 5),
                            Colour = SetupPalette.Ink,
                        },
                    }
                };
                if (!PotatoMode.UltraActive)
                    cap.OnLoadComplete += d => d.MoveToY(260).MoveToY(y, 660, Easing.OutQuint);

                scene.Add(cap);
            }
        }
    }
}
