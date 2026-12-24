// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Screens;
using osu.Framework.Timing;
using osu.Framework.Utils;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Screens.Menu;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Seasonal
{
    public partial class IntroChristmas : IntroScreen
    {
        // nekodex - circle the halls
        public const string CHRISTMAS_BEATMAP_SET_HASH = "7e26183e72a496f672c3a21292e6b469fdecd084d31c259ea10a31df5b46cd77";

        protected override string BeatmapHash => CHRISTMAS_BEATMAP_SET_HASH;

        protected override string BeatmapFile => "christmas2024.osz";

        private const double beat_length = 60000 / 172.0;
        private const double offset = 5924;

        protected override string SeeyaSampleName => "Intro/Welcome/seeya";

        protected override bool ForceThemedIntro => true;

        protected override bool UsesSeeyaVoice => false;

        protected override double IntroTimeoutDelay => 15000;

        private readonly bool? forceSomtumServer;

        public bool IsSomtumServer { get; private set; }

        public string WelcomeGreeting => IsSomtumServer ? @"Welcome to Somtum!" : @"Welcome to TumThai!";

        private TrianglesIntroSequence intro = null!;

        public IntroChristmas(Func<MainMenu>? createNextScreen = null, bool? forceSomtumServer = null)
            : base(createNextScreen)
        {
            this.forceSomtumServer = forceSomtumServer;
        }

        [BackgroundDependencyLoader]
        private void load(IAPIProvider api)
        {
            IsSomtumServer = forceSomtumServer ?? SomtumEndpointConfiguration.IsSomtumServer(api.Endpoints.APIUrl);
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            if (!resuming)
            {
                PrepareMenuLoad();

                var decouplingClock = new DecouplingFramedClock(UsingThemedIntro ? Track : null);

                LoadComponentAsync(intro = new TrianglesIntroSequence(logo, () => FadeInBackground(), WelcomeGreeting)
                {
                    RelativeSizeAxes = Axes.Both,
                    Clock = new InterpolatingFramedClock(decouplingClock),
                    LoadMenu = LoadMenu
                }, _ =>
                {
                    AddInternal(intro);

                    // There is a chance that the intro timed out before being displayed, and this scheduled callback could
                    // happen during the outro rather than intro.
                    // In such a scenario, we don't want to play the intro sample, nor attempt to start the intro track
                    // (that may have already been since disposed by MusicController).
                    if (DidLoadMenu)
                        return;

                    // If the user has requested no theme, fallback to the same intro voice and delay as IntroCircles.
                    // The triangles intro voice and theme are combined which makes it impossible to use.
                    StartTrack();

                    // no-op for the case of themed intro, no harm in calling for both scenarios as a safety measure.
                    decouplingClock.Start();
                });
            }
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            base.OnSuspending(e);

            // important as there is a clock attached to a track which will likely be disposed before returning to this screen.
            intro.Expire();
        }

        private partial class TrianglesIntroSequence : CompositeDrawable
        {
            private readonly OsuLogo logo;
            private readonly Action showBackgroundAction;
            private readonly string welcomeGreeting;
            private OsuSpriteText welcomeText = null!;
            private FillFlowContainer holidaySubRow = null!;

            private Container logoContainerSecondary = null!;
            private LazerLogo lazerLogo = null!;

            private Drawable triangles = null!;
            private FallingSnowOverlay snowfall = null!;

            public Action LoadMenu = null!;

            [Resolved]
            private OsuGameBase game { get; set; } = null!;

            public TrianglesIntroSequence(OsuLogo logo, Action showBackgroundAction, string welcomeGreeting)
            {
                this.logo = logo;
                this.showBackgroundAction = showBackgroundAction;
                this.welcomeGreeting = welcomeGreeting;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                InternalChildren = new[]
                {
                    snowfall = new FallingSnowOverlay
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    welcomeText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Padding = new MarginPadding { Bottom = 10 },
                        Font = OsuFont.GetFont(weight: FontWeight.Light, size: 42),
                        Alpha = 1,
                        Spacing = new Vector2(5),
                    },
                    holidaySubRow = new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Y = 38,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(10, 0),
                        Alpha = 0,
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(15),
                                Icon = FontAwesome.Solid.Snowflake,
                                Colour = SeasonalUIConfig.AMBIENT_COLOUR_1.Opacity(0.85f),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Text = @"Happy Holidays",
                                Font = OsuFont.GetFont(weight: FontWeight.Regular, size: 17),
                                Colour = SeasonalUIConfig.AMBIENT_COLOUR_1.Opacity(0.85f),
                                Spacing = new Vector2(3, 0),
                            },
                            new SpriteIcon
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(15),
                                Icon = FontAwesome.Solid.Snowflake,
                                Colour = SeasonalUIConfig.AMBIENT_COLOUR_1.Opacity(0.85f),
                            },
                        },
                    },
                    triangles = new CircularContainer
                    {
                        Alpha = 0,
                        Masking = true,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(960),
                        Child = new GlitchingTriangles
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                    },
                    logoContainerSecondary = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Child = lazerLogo = new LazerLogo
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre
                        }
                    }
                };
            }

            private static double getTimeForBeat(int beat) => offset + beat_length * beat;

            protected override void LoadComplete()
            {
                base.LoadComplete();

                lazerLogo.Hide();

                using (BeginAbsoluteSequence(0))
                {
                    using (BeginDelayedSequence(getTimeForBeat(-16)))
                    {
                        welcomeText.FadeColour(Color4.White).FadeIn().OnComplete(t => t.Text = welcomeGreeting);
                    }

                    using (BeginDelayedSequence(getTimeForBeat(-15)))
                        welcomeText.FadeIn().OnComplete(t => t.Text = string.Empty);

                    using (BeginDelayedSequence(getTimeForBeat(-14)))
                    {
                        welcomeText.FadeColour(Color4.White).FadeIn().OnComplete(t => t.Text = welcomeGreeting);
                    }

                    using (BeginDelayedSequence(getTimeForBeat(-13)))
                        welcomeText.FadeIn().OnComplete(t => t.Text = string.Empty);

                    using (BeginDelayedSequence(getTimeForBeat(-12)))
                    {
                        welcomeText.FadeColour(SeasonalUIConfig.AMBIENT_COLOUR_1).FadeIn().OnComplete(t => t.Text = @"Merry Christmas!");
                        holidaySubRow.FadeIn(120, Easing.OutQuint);
                    }

                    using (BeginDelayedSequence(getTimeForBeat(-11)))
                    {
                        welcomeText.FadeIn().OnComplete(t => t.Text = string.Empty);
                        holidaySubRow.FadeOut(80);
                    }

                    using (BeginDelayedSequence(getTimeForBeat(-10)))
                    {
                        welcomeText.FadeColour(SeasonalUIConfig.AMBIENT_COLOUR_1).FadeIn().OnComplete(t => t.Text = @"Merry Christmas!");
                        holidaySubRow.FadeIn(120, Easing.OutQuint);
                    }

                    using (BeginDelayedSequence(getTimeForBeat(-9)))
                    {
                        welcomeText.FadeIn().OnComplete(t => t.Text = string.Empty);
                        holidaySubRow.FadeOut(80);
                    }

                    lazerLogo.Scale = new Vector2(0.2f);
                    triangles.Scale = new Vector2(0.2f);

                    for (int i = 0; i < 8; i++)
                    {
                        using (BeginDelayedSequence(getTimeForBeat(-8 + i)))
                        {
                            triangles.FadeIn();

                            lazerLogo.ScaleTo(new Vector2(0.2f + (i + 1) / 8f * 0.3f), beat_length * 1, Easing.OutQuint);
                            triangles.ScaleTo(new Vector2(0.2f + (i + 1) / 8f * 0.3f), beat_length * 1, Easing.OutQuint);
                            lazerLogo.FadeTo((i + 1) * 0.06f);
                            lazerLogo.TransformTo(nameof(LazerLogo.Progress), (i + 1) / 10f);
                        }
                    }

                    GameWideFlash flash = new GameWideFlash();

                    using (BeginDelayedSequence(getTimeForBeat(-2)))
                    {
                        lazerLogo.FadeIn().OnComplete(_ =>
                        {
                            if (!IsDisposed && IsAlive && lazerLogo.Parent == logoContainerSecondary)
                                game.Add(flash);
                        });
                    }

                    flash.FadeInCompleted = () =>
                    {
                        if (IsDisposed || lazerLogo.Parent != logoContainerSecondary)
                            return;

                        logoContainerSecondary.Remove(lazerLogo, true);
                        triangles.FadeOut();
                        snowfall.FadeOut(300);
                        logo.FadeIn();
                        showBackgroundAction();
                        LoadMenu();
                    };
                }
            }

            private partial class GameWideFlash : Box
            {
                public Action? FadeInCompleted;

                public GameWideFlash()
                {
                    Colour = Color4.White;
                    RelativeSizeAxes = Axes.Both;
                    Blending = BlendingParameters.Additive;
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();

                    Alpha = 0;

                    this.FadeTo(0.5f, beat_length * 2, Easing.In)
                        .OnComplete(_ => FadeInCompleted?.Invoke());

                    this.Delay(beat_length * 2)
                        .Then()
                        .FadeOutFromOne(3000, Easing.OutQuint)
                        .Expire();
                }
            }

            private partial class LazerLogo : CompositeDrawable
            {
                private LogoAnimation highlight = null!;
                private LogoAnimation background = null!;

                public float Progress
                {
                    get => background.AnimationProgress;
                    set
                    {
                        background.AnimationProgress = value;
                        highlight.AnimationProgress = value;
                    }
                }

                public LazerLogo()
                {
                    Size = new Vector2(960);
                }

                [BackgroundDependencyLoader]
                private void load(LargeTextureStore textures)
                {
                    InternalChildren = new Drawable[]
                    {
                        highlight = new LogoAnimation
                        {
                            RelativeSizeAxes = Axes.Both,
                            Texture = textures.Get(@"Intro/Triangles/logo-highlight"),
                            Colour = Color4.White,
                        },
                        background = new LogoAnimation
                        {
                            RelativeSizeAxes = Axes.Both,
                            Texture = textures.Get(@"Intro/Triangles/logo-background"),
                            Colour = OsuColour.Gray(0.6f),
                        },
                    };
                }
            }

            private partial class GlitchingTriangles : BeatSyncedContainer
            {
                private int beatsHandled;

                protected override void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
                {
                    base.OnNewBeat(beatIndex, timingPoint, effectPoint, amplitudes);

                    Divisor = beatsHandled < 4 ? 1 : 4;

                    for (int i = 0; i < (beatsHandled + 1); i++)
                    {
                        float angle = (float)(RNG.NextDouble() * 2 * Math.PI);
                        float randomRadius = (float)(Math.Sqrt(RNG.NextDouble()));

                        float x = 0.5f + 0.5f * randomRadius * (float)Math.Cos(angle);
                        float y = 0.5f + 0.5f * randomRadius * (float)Math.Sin(angle);

                        Color4 christmasColour = RNG.NextBool() ? SeasonalUIConfig.PRIMARY_COLOUR_1 : SeasonalUIConfig.PRIMARY_COLOUR_2;

                        Drawable triangle = new Triangle
                        {
                            Size = new Vector2(RNG.NextSingle() + 1.2f) * 80,
                            Origin = Anchor.Centre,
                            RelativePositionAxes = Axes.Both,
                            Position = new Vector2(x, y),
                            Colour = christmasColour
                        };

                        if (beatsHandled >= 10)
                            triangle.Blending = BlendingParameters.Additive;

                        AddInternal(triangle);
                        triangle
                            .ScaleTo(0.9f)
                            .ScaleTo(1, beat_length / 2, Easing.Out);
                        triangle.FadeInFromZero(100, Easing.OutQuint);
                    }

                    beatsHandled += 1;
                }
            }

            private partial class FallingSnowOverlay : CompositeDrawable
            {
                private const int flake_count = 36;

                [BackgroundDependencyLoader]
                private void load()
                {
                    for (int i = 0; i < flake_count; i++)
                    {
                        float size = 3f + RNG.NextSingle() * 5f;
                        float startX = RNG.NextSingle();
                        float startY = RNG.NextSingle();
                        float driftX = (RNG.NextSingle() - 0.5f) * 0.14f;
                        double fallDuration = 3400 + RNG.NextDouble() * 2600;

                        var flake = new FastCircle
                        {
                            RelativePositionAxes = Axes.Both,
                            Position = new Vector2(startX, startY),
                            Origin = Anchor.Centre,
                            Size = new Vector2(size),
                            Colour = (i % 4 == 0 ? SeasonalUIConfig.AMBIENT_COLOUR_1 : Color4.White).Opacity(0.18f + RNG.NextSingle() * 0.28f),
                        };

                        AddInternal(flake);

                        double initialDuration = fallDuration * (1f - startY);
                        flake.MoveTo(new Vector2(Math.Clamp(startX + driftX * (1f - startY), 0f, 1f), 1.05f), Math.Max(200, initialDuration))
                             .OnComplete(f => loopFlake(f, startX, driftX, fallDuration));
                    }
                }

                private static void loopFlake(FastCircle flake, float baseX, float driftX, double duration)
                {
                    flake.Loop(f => f
                        .MoveTo(new Vector2(baseX, -0.05f))
                        .MoveTo(new Vector2(Math.Clamp(baseX + driftX, 0f, 1f), 1.05f), duration));
                }
            }
        }
    }
}
