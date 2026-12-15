// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Menu
{
    /// <summary>
    /// TumThai!Next startup caution board (after <see cref="Disclaimer"/>, maimai DX "ATTENTION!" style), shown for
    /// <see cref="DISPLAY_DURATION"/> when <see cref="Configuration.OsuSetting.ShowStartupWarning"/> is on.
    /// Desktop shows keypad / mouse / pen tablet, mobile shows tapping and tracing on a phone / tablet.
    /// The illustrations are flat PNG layers made by assets/attention/generate.py (220x170 canvas per panel).
    /// </summary>
    public partial class StartupPrecautionsScreen : StartupScreen
    {
        public const double DISPLAY_DURATION = 3000;
        private const double skip_grace_period = 220;

        /// <summary>How long a key, mouse button or finger has to be held down to skip (a stray tap no longer skips).</summary>
        public const double HOLD_TO_SKIP_DURATION = 600;

        private const float panel_width = 220;
        private const float panel_height = 170;
        private const float panel_spacing = 26;
        private const float board_padding = 44;
        private const float board_height = 300;

        private static readonly Color4 hazard_yellow = Color4Extensions.FromHex(@"EFC324");
        private static readonly Color4 panel_yellow = Color4Extensions.FromHex(@"E5B71B");
        private static readonly Color4 hazard_black = Color4Extensions.FromHex(@"17181C");
        private static readonly Color4 danger_red = Color4Extensions.FromHex(@"C6252B");
        private static readonly Color4 banner_blue = Color4Extensions.FromHex(@"1B63C7");
        private static readonly Color4 osu_pink = Color4Extensions.FromHex(@"FF66AB");

        private readonly OsuScreen? nextScreen;
        private readonly bool? forceMobileOrTablet;

        private Container fitContainer = null!;
        private Container content = null!;
        private Container board = null!;
        private Drawable attentionHeader = null!;
        private FillFlowContainer panelFlow = null!;
        private Container bottomStack = null!;
        private Box timerFill = null!;
        private float minimumBoardWidth;

        private ScheduledDelegate? autoExitDelegate;
        private double enteredAtTime;
        private bool exiting;

        private CueRow cueRow = null!;
        private int heldInputs;
        private double holdStartTime;

        public bool IsMobileOrTablet { get; private set; }

        public StartupPrecautionsScreen(OsuScreen? nextScreen = null, bool? forceMobileOrTablet = null)
        {
            this.nextScreen = nextScreen;
            this.forceMobileOrTablet = forceMobileOrTablet;
            ValidForResume = false;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            IsMobileOrTablet = forceMobileOrTablet
                               ?? (RuntimeInfo.IsMobile || string.Equals(Environment.GetEnvironmentVariable(@"TUMTHAI_MOBILE_INTRO"), @"1", StringComparison.Ordinal));

            InternalChild = fitContainer = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
            };

            buildLayout();
        }

        private void buildLayout()
        {
            AttentionPanel[] panels = IsMobileOrTablet
                ? new AttentionPanel[] { new PhoneTapPanel(), new TabletTracePanel() }
                : new AttentionPanel[] { new KeypadPanel(), new MousePanel(), new PenTabletPanel() };

            minimumBoardWidth = panels.Length * panel_width + (panels.Length - 1) * panel_spacing + board_padding * 2;

            fitContainer.Child = content = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                Child = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 16),
                    Children = new Drawable[]
                    {
                        board = new Container
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Size = new Vector2(minimumBoardWidth, board_height),
                            Children = new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Masking = true,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = hazard_yellow,
                                        },
                                        new HazardTape(true)
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                        },
                                        panelFlow = new FillFlowContainer
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Y = 50,
                                            AutoSizeAxes = Axes.Both,
                                            Direction = FillDirection.Horizontal,
                                            Spacing = new Vector2(panel_spacing, 0),
                                            Children = panels,
                                        },
                                        new Container
                                        {
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft,
                                            RelativeSizeAxes = Axes.X,
                                            Height = 4,
                                            Y = -16,
                                            Children = new Drawable[]
                                            {
                                                new Box
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Colour = hazard_black.Opacity(0.12f),
                                                },
                                                timerFill = new Box
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Colour = danger_red,
                                                },
                                            },
                                        },
                                        new HazardTape(false)
                                        {
                                            Anchor = Anchor.BottomCentre,
                                            Origin = Anchor.BottomCentre,
                                        },
                                    },
                                },
                                attentionHeader = createHeader(@"ATTENTION!"),
                            },
                        },
                        bottomStack = new Container
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            AutoSizeAxes = Axes.Both,
                            Child = new FillFlowContainer
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 12),
                                Children = new Drawable[]
                                {
                                    new LightTouchBanner(),
                                    cueRow = new CueRow(IsMobileOrTablet),
                                },
                            },
                        },
                    },
                },
            };
        }

        /// <summary>
        /// "ATTENTION!" as a flat sign plate: plain red rounded tab with white text. No outline, no shadow.
        /// </summary>
        private static Drawable createHeader(string text) => new Container
        {
            Anchor = Anchor.TopCentre,
            Origin = Anchor.Centre,
            Y = 8,
            AutoSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = danger_red,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Margin = new MarginPadding { Horizontal = 30, Vertical = 6 },
                    Text = text,
                    Font = OsuFont.GetFont(Typeface.Torus, size: 38, weight: FontWeight.Bold),
                    Spacing = new Vector2(4f, 0),
                    Colour = Color4.White,
                },
            },
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (nextScreen != null)
                LoadComponentAsync(nextScreen);
        }

        protected override void Update()
        {
            base.Update();

            // keep everything on screen on small or narrow windows (never scale up), then stretch the yellow band
            // from edge to edge of the screen like an arcade caution band
            if (content.DrawHeight > 0 && DrawWidth > 0)
            {
                float neededWidth = Math.Max(minimumBoardWidth, bottomStack.DrawWidth);
                float scale = Math.Min(1, Math.Min(DrawWidth * 0.94f / neededWidth, DrawHeight * 0.94f / content.DrawHeight));

                fitContainer.Scale = new Vector2(scale);
                board.Width = DrawWidth / scale + 2;
            }

            if (exiting)
                return;

            if (heldInputs > 0 && Time.Current - enteredAtTime >= skip_grace_period)
            {
                float progress = (float)Math.Clamp((Time.Current - holdStartTime) / HOLD_TO_SKIP_DURATION, 0, 1);
                cueRow.SetHoldProgress(progress);

                if (progress >= 1)
                    finishAndPushNext();
            }
            else
                cueRow.SetHoldProgress(0);
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            enteredAtTime = Time.Current;
            playEntrance();
            autoExitDelegate = Scheduler.AddDelayed(finishAndPushNext, DISPLAY_DURATION);
        }

        private void playEntrance()
        {
            this.FadeInFromZero(200, Easing.OutQuint);

            board.ScaleTo(new Vector2(0.97f, 0.9f))
                 .ScaleTo(Vector2.One, 300, Easing.OutQuint);

            attentionHeader.ScaleTo(1.2f)
                           .ScaleTo(1f, 280, Easing.OutBack);

            // everything appears together; only the hands are offset a little so they don't all hit at once
            for (int i = 0; i < panelFlow.Count; i++)
                ((AttentionPanel)panelFlow[i]).StartLoop(200 + i * 180);

            timerFill.ResizeWidthTo(1f)
                     .ResizeWidthTo(0f, DISPLAY_DURATION);
        }

        protected override bool OnTouchDown(TouchDownEvent e)
        {
            // first touch on a desktop build that's actually a touchscreen: show the phone / tablet panels instead
            if (forceMobileOrTablet == null && !IsMobileOrTablet)
            {
                IsMobileOrTablet = true;
                double remaining = Math.Max(400, DISPLAY_DURATION - (Time.Current - enteredAtTime));
                buildLayout();
                playEntrance();
                timerFill.ClearTransforms();
                timerFill.ResizeWidthTo((float)(remaining / DISPLAY_DURATION)).ResizeWidthTo(0, remaining);
            }

            beginHold();
            return true;
        }

        protected override void OnTouchUp(TouchUpEvent e) => endHold();

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            beginHold();
            return true;
        }

        protected override void OnMouseUp(MouseUpEvent e) => endHold();

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Repeat)
                return true;

            beginHold();
            return true;
        }

        protected override void OnKeyUp(KeyUpEvent e) => endHold();

        private void beginHold()
        {
            if (heldInputs++ == 0)
                holdStartTime = Math.Max(Time.Current, enteredAtTime + skip_grace_period);
        }

        // releases of inputs pressed before this screen appeared are ignored by the clamp
        private void endHold() => heldInputs = Math.Max(0, heldInputs - 1);

        private void finishAndPushNext()
        {
            if (exiting)
                return;

            autoExitDelegate?.Cancel();

            if (nextScreen == null)
            {
                exiting = true;
                return;
            }

            if (nextScreen.LoadState < LoadState.Ready)
            {
                autoExitDelegate = Scheduler.AddDelayed(finishAndPushNext, 80);
                return;
            }

            exiting = true;

            content.ScaleTo(0.96f, 220, Easing.InQuint);
            this.FadeOut(220, Easing.InQuint)
                .Finally(_ => this.Push(nextScreen));
        }

        #region Panels

        /// <summary>
        /// A red-framed square with an illustration, a red prohibition slash and a red label underneath.
        /// The illustration is a 220x170 canvas; subclasses add layers and animate them in <see cref="RunCycle"/>.
        /// </summary>
        private abstract partial class AttentionPanel : CompositeDrawable
        {
            protected abstract string Label { get; }

            /// <summary>How long one loop of the animation takes.</summary>
            protected abstract double CyclePeriod { get; }

            protected Container Art { get; private set; } = null!;

            [Resolved]
            private LargeTextureStore textures { get; set; } = null!;

            protected AttentionPanel()
            {
                AutoSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                float slashAngle = MathF.Atan2(panel_width, panel_height) * (180f / MathF.PI);

                InternalChild = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 10),
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            Size = new Vector2(panel_width, panel_height),
                            Masking = true,
                            CornerRadius = 14,
                            BorderThickness = 6,
                            BorderColour = danger_red,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = panel_yellow,
                                },
                                Art = new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                },
                                new Box
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Size = new Vector2(6, 300),
                                    Rotation = slashAngle,
                                    Colour = danger_red,
                                },
                            },
                        },
                        new Container
                        {
                            Size = new Vector2(panel_width, 32),
                            Masking = true,
                            CornerRadius = 16,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = danger_red,
                                },
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Text = Label,
                                    Font = OsuFont.GetFont(Typeface.Torus, size: 17.5f, weight: FontWeight.Bold),
                                    Colour = Color4.White,
                                },
                            },
                        },
                    },
                };

                CreateArt();
            }

            protected abstract void CreateArt();

            protected abstract void RunCycle();

            /// <summary>
            /// A full-canvas illustration layer that can be moved around (in canvas units).
            /// </summary>
            protected Container AddLayer(string name)
            {
                var layer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Texture = textures.Get($@"Intro/Attention/{name}"),
                    },
                };

                Art.Add(layer);
                return layer;
            }

            public void StartLoop(double delay)
            {
                Scheduler.AddDelayed(() =>
                {
                    RunCycle();
                    Scheduler.AddDelayed(RunCycle, CyclePeriod, true);
                }, delay);
            }

            /// <summary>The direction pointing back up the finger / pen, for a drawing rotated by <paramref name="angle"/> degrees.</summary>
            protected static Vector2 Away(float angle)
            {
                float rad = angle * MathF.PI / 180f;
                return new Vector2(MathF.Sin(rad), -MathF.Cos(rad));
            }

            protected static void Shake(Drawable drawable, float amount = 2.5f)
            {
                drawable.ClearTransforms();
                drawable.MoveToX(-amount, 35, Easing.OutQuad)
                        .Then().MoveToX(amount, 45)
                        .Then().MoveToX(-amount * 0.4f, 45)
                        .Then().MoveToX(0, 70, Easing.OutQuad);
            }
        }

        /// <summary>
        /// A finger comes down hard on a device: wind up, slam, impact lines and a shake, lift.
        /// </summary>
        private abstract partial class StrikePanel : AttentionPanel
        {
            private const double wind_up = 300;
            private const double slam = 75;
            private const double hold = 150;

            protected abstract string DeviceLayer { get; }
            protected abstract string HandLayer { get; }
            protected abstract Vector2 Contact { get; }
            protected abstract float HandAngle { get; }
            protected virtual float[] ImpactAngles => new[] { 150f, 192f, 234f, 22f };

            protected override double CyclePeriod => 1500;

            protected Container Device { get; private set; } = null!;
            protected Container Hand { get; private set; } = null!;
            private ImpactLines impact = null!;

            private Vector2 raised => Away(HandAngle) * 15;

            protected override void CreateArt()
            {
                Device = AddLayer(DeviceLayer);
                CreateUnderHand();
                Hand = AddLayer(HandLayer);
                Hand.Position = raised;
                Art.Add(impact = new ImpactLines(ImpactAngles) { Position = Contact });
            }

            /// <summary>Layers between the device and the hand (a key cap, a ripple on a screen).</summary>
            protected virtual void CreateUnderHand()
            {
            }

            protected override void RunCycle()
            {
                Hand.ClearTransforms();
                Hand.Position = raised;
                Hand.MoveTo(raised * 1.2f, wind_up, Easing.OutSine)
                    .Then().MoveTo(Vector2.Zero, slam, Easing.InQuad)
                    .Then().Delay(hold).MoveTo(raised, 380, Easing.OutQuint);

                Scheduler.AddDelayed(() =>
                {
                    impact.Fire();
                    OnImpact();
                }, wind_up + slam);
            }

            protected virtual void OnImpact() => Shake(Device);
        }

        private partial class KeypadPanel : StrikePanel
        {
            protected override string Label => @"Do NOT smash keys";
            protected override string DeviceLayer => @"keypad-device";
            protected override string HandLayer => @"keypad-hand";
            protected override Vector2 Contact => new Vector2(82, 99);
            protected override float HandAngle => 24;

            private Container key = null!;

            protected override void CreateUnderHand() => key = AddLayer(@"keypad-key");

            protected override void OnImpact()
            {
                base.OnImpact();

                key.ClearTransforms();
                key.MoveToY(4, 40, Easing.OutQuad)
                   .Then().Delay(110).MoveToY(0, 220, Easing.OutQuint);
            }
        }

        private partial class MousePanel : StrikePanel
        {
            protected override string Label => @"Do NOT click hard";
            protected override string DeviceLayer => @"mouse-device";
            protected override string HandLayer => @"mouse-hand";
            protected override Vector2 Contact => new Vector2(86, 86);
            protected override float HandAngle => 34;
            protected override float[] ImpactAngles => new[] { 145f, 188f, 230f, 95f };
        }

        private partial class PhoneTapPanel : StrikePanel
        {
            protected override string Label => @"Do NOT hit hard";
            protected override string DeviceLayer => @"phone-device";
            protected override string HandLayer => @"phone-hand";
            protected override Vector2 Contact => new Vector2(100, 95);
            protected override float HandAngle => 22;

            private ScreenRipple ripple = null!;

            protected override void CreateUnderHand() => Art.Add(ripple = new ScreenRipple { Position = Contact });

            protected override void OnImpact()
            {
                base.OnImpact();
                ripple.Fire();
            }
        }

        /// <summary>
        /// A hand pushes a pen nib down into a drawing tablet, hard.
        /// </summary>
        private partial class PenTabletPanel : AttentionPanel
        {
            private const float pen_angle = 34;
            private static readonly Vector2 nib = new Vector2(104, 120);

            protected override string Label => @"Do NOT press pen hard";
            protected override double CyclePeriod => 1600;

            private Container tablet = null!;
            private Container pen = null!;
            private ImpactLines impact = null!;

            private static Vector2 raised => Away(pen_angle) * 16;

            protected override void CreateArt()
            {
                tablet = AddLayer(@"tablet-device");
                pen = AddLayer(@"tablet-pen");
                pen.Position = raised;
                Art.Add(impact = new ImpactLines(new[] { 160f, 200f, 20f, 340f }) { Position = nib });
            }

            protected override void RunCycle()
            {
                Vector2 pressed = -Away(pen_angle) * 2.5f;

                pen.ClearTransforms();
                pen.Position = raised;
                pen.MoveTo(Vector2.Zero, 420, Easing.InOutSine)
                   .Then().MoveTo(pressed, 90, Easing.OutQuad)
                   .Then().MoveTo(pressed + new Vector2(1.5f, 0), 45)
                   .Then().MoveTo(pressed - new Vector2(1.5f, 0), 45)
                   .Then().MoveTo(pressed, 45)
                   .Then().Delay(120).MoveTo(raised, 420, Easing.OutQuint);

                Scheduler.AddDelayed(() =>
                {
                    impact.Fire();
                    tablet.ClearTransforms();
                    tablet.MoveToY(2, 50, Easing.OutQuad)
                          .Then().MoveToY(0, 260, Easing.OutQuint);
                }, 420 + 90);
            }
        }

        /// <summary>
        /// A finger drags along a slider on a tablet while pressing down too hard (friction marks behind it).
        /// </summary>
        private partial class TabletTracePanel : AttentionPanel
        {
            private const float hand_angle = 18;
            private const double press = 260;
            private const double drag = 720;

            private static readonly Vector2 start = new Vector2(66, 100);
            private static readonly Vector2 end = new Vector2(154, 100);

            protected override string Label => @"Do NOT trace hard";
            protected override double CyclePeriod => 1900;

            private Container device = null!;
            private Container hand = null!;
            private CircularContainer ball = null!;
            private Container friction = null!;
            private ImpactLines impact = null!;

            private static Vector2 raised => Away(hand_angle) * 15;

            protected override void CreateArt()
            {
                device = AddLayer(@"trace-device");

                Art.Add(ball = new CircularContainer
                {
                    Origin = Anchor.Centre,
                    Position = start,
                    Size = new Vector2(19),
                    Masking = true,
                    BorderThickness = 3.5f,
                    BorderColour = osu_pink,
                    Alpha = 0,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White,
                    },
                });

                Art.Add(friction = new Container
                {
                    Position = start,
                    Alpha = 0,
                    Children = new Drawable[]
                    {
                        frictionMark(new Vector2(-17, -8), -18),
                        frictionMark(new Vector2(-23, 0), 0),
                        frictionMark(new Vector2(-17, 8), 18),
                    },
                });

                hand = AddLayer(@"trace-hand");
                hand.Position = raised;

                Art.Add(impact = new ImpactLines(new[] { 150f, 195f, 240f }) { Position = start });
            }

            private static Drawable frictionMark(Vector2 position, float rotation) => new Container
            {
                Origin = Anchor.CentreRight,
                Position = position,
                Rotation = rotation,
                Size = new Vector2(9, 3.2f),
                Masking = true,
                CornerRadius = 1.6f,
                Child = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = danger_red,
                },
            };

            protected override void LoadComplete()
            {
                base.LoadComplete();

                foreach (var mark in friction.Children)
                {
                    mark.Loop(m => m.FadeTo(0.35f, 60).Then().FadeTo(1, 60));
                }
            }

            protected override void RunCycle()
            {
                Vector2 travel = end - start;

                hand.ClearTransforms();
                hand.Position = raised;
                hand.MoveTo(Vector2.Zero, press, Easing.InQuad)
                    .Then().MoveTo(travel, drag, Easing.InOutSine)
                    .Then().MoveTo(travel + raised, 260, Easing.OutQuint)
                    .Then().MoveTo(raised, 420, Easing.InOutSine);

                Scheduler.AddDelayed(() =>
                {
                    impact.Fire();
                    Shake(device, 1.5f);

                    ball.ClearTransforms();
                    ball.Position = start;
                    ball.FadeIn(60)
                        .MoveTo(end, drag, Easing.InOutSine)
                        .Then().FadeOut(160);

                    friction.ClearTransforms();
                    friction.Position = start;
                    friction.Delay(80).FadeIn(80)
                            .MoveTo(end, drag - 80, Easing.InOutSine)
                            .Then().FadeOut(120);
                }, press);
            }
        }

        #endregion

        #region Effects

        /// <summary>Flat manga-style red impact lines bursting out of a point.</summary>
        private partial class ImpactLines : CompositeDrawable
        {
            public ImpactLines(float[] angles)
            {
                Origin = Anchor.Centre;
                Alpha = 0;

                foreach (float angle in angles)
                {
                    float rad = angle * MathF.PI / 180f;

                    AddInternal(new Container
                    {
                        Origin = Anchor.CentreLeft,
                        Position = new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * 13,
                        Rotation = angle,
                        Size = new Vector2(11, 3.5f),
                        Masking = true,
                        CornerRadius = 1.75f,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = danger_red,
                        },
                    });
                }
            }

            public void Fire()
            {
                ClearTransforms();
                this.ScaleTo(0.65f).FadeTo(1)
                    .ScaleTo(1.2f, 260, Easing.OutQuint)
                    .Then().FadeOut(180, Easing.OutQuad);
            }
        }

        /// <summary>A pink ring spreading over a touch screen from where it was hit.</summary>
        private partial class ScreenRipple : CircularContainer
        {
            public ScreenRipple()
            {
                Origin = Anchor.Centre;
                Size = new Vector2(30);
                Masking = true;
                BorderThickness = 3;
                BorderColour = osu_pink;
                Alpha = 0;
                Child = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                    AlwaysPresent = true,
                };
            }

            public void Fire()
            {
                ClearTransforms();
                this.ScaleTo(0.9f).FadeTo(1)
                    .ScaleTo(2.1f, 420, Easing.OutQuint)
                    .FadeOut(420, Easing.OutQuad);
            }
        }

        /// <summary>Black and yellow diagonal tape, scrolling.</summary>
        private partial class HazardTape : CompositeDrawable
        {
            private const float period = 28;

            private readonly bool scrollRight;
            private Container stripes = null!;

            public HazardTape(bool scrollRight)
            {
                this.scrollRight = scrollRight;
                RelativeSizeAxes = Axes.X;
                Height = 16;
                Masking = true;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = hazard_yellow,
                    },
                    stripes = new Container
                    {
                        RelativeSizeAxes = Axes.Y,
                        Width = 4100,
                    },
                };

                for (float x = -period * 2; x < 4060; x += period)
                {
                    stripes.Add(new Box
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.Centre,
                        X = x,
                        Size = new Vector2(13.5f, 40f),
                        Rotation = 32f,
                        Colour = hazard_black,
                    });
                }
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                stripes.Loop(s => s.MoveToX(0).MoveToX(scrollRight ? period : -period, 700));
            }
        }

        #endregion

        #region Bottom cues

        /// <summary>Blue speech capsule: "GO EASY, a gentle tap is all you need!".</summary>
        private partial class LightTouchBanner : CompositeDrawable
        {
            private CircularContainer pulse = null!;

            public LightTouchBanner()
            {
                Anchor = Anchor.TopCentre;
                Origin = Anchor.TopCentre;
                Size = new Vector2(560, 54);
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                InternalChildren = new Drawable[]
                {
                    new Triangle
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Size = new Vector2(22, 11),
                        Colour = Color4.White,
                    },
                    new Container
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Size = new Vector2(560, 46),
                        Masking = true,
                        CornerRadius = 23,
                        BorderThickness = 3.2f,
                        BorderColour = Color4.White,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = banner_blue,
                            },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(12, 0),
                                Children = new Drawable[]
                                {
                                    new Container
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(20),
                                        Children = new Drawable[]
                                        {
                                            pulse = new CircularContainer
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                Size = new Vector2(12),
                                                Masking = true,
                                                BorderThickness = 2f,
                                                BorderColour = Color4.White,
                                                Child = new Box
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Alpha = 0,
                                                    AlwaysPresent = true,
                                                },
                                            },
                                            new Circle
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                Size = new Vector2(8),
                                                Colour = Color4Extensions.FromHex(@"9EE8FF"),
                                            },
                                        },
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(6, 0),
                                        Children = new Drawable[]
                                        {
                                            new OsuSpriteText
                                            {
                                                Text = @"GO EASY,",
                                                Font = OsuFont.GetFont(Typeface.Torus, size: 22, weight: FontWeight.Bold),
                                                Spacing = new Vector2(1f, 0),
                                                Colour = Color4Extensions.FromHex(@"FFF3A1"),
                                            },
                                            new OsuSpriteText
                                            {
                                                Text = @"a gentle tap is all you need!",
                                                Font = OsuFont.GetFont(Typeface.Torus, size: 22, weight: FontWeight.Bold),
                                                Colour = Color4.White,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                    new Triangle
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Y = 4f,
                        Size = new Vector2(16, 9),
                        Colour = banner_blue,
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                pulse.Loop(p => p.ScaleTo(0.8f).FadeTo(0.95f)
                                 .ScaleTo(1.9f, 1100, Easing.OutQuint)
                                 .FadeOut(1100, Easing.OutQuint));
            }
        }

        /// <summary>Two small cues (headphones, eye strain) and the skip hint.</summary>
        private partial class CueRow : CompositeDrawable
        {
            private readonly bool isMobileOrTablet;
            private readonly Container[] bars = new Container[3];
            private Sprite eye = null!;
            private OsuSpriteText skipHint = null!;
            private Box holdFill = null!;

            /// <summary>0..1 fill of the hold-to-skip bar under the hint.</summary>
            public void SetHoldProgress(float progress)
            {
                if (holdFill == null)
                    return;

                holdFill.Width = progress;
                skipHint.Alpha = progress > 0 ? 0.85f : 0.4f;
            }

            [Resolved]
            private LargeTextureStore textures { get; set; } = null!;

            public CueRow(bool isMobileOrTablet)
            {
                this.isMobileOrTablet = isMobileOrTablet;
                Anchor = Anchor.TopCentre;
                Origin = Anchor.TopCentre;
                AutoSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                InternalChild = new FillFlowContainer
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 8),
                    Children = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            AutoSizeAxes = Axes.Both,
                            Direction = isMobileOrTablet ? FillDirection.Vertical : FillDirection.Horizontal,
                            Spacing = new Vector2(12, 8),
                            Children = new[]
                            {
                                createPill(createHeadphones(), @"Play best with headphones"),
                                createPill(createEye(), @"Eyes dry or sore? Take a break right away!"),
                            },
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 5),
                            Children = new Drawable[]
                            {
                                skipHint = new OsuSpriteText
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Text = isMobileOrTablet ? @"Hold anywhere to skip" : @"Hold any key or mouse button to skip",
                                    Font = OsuFont.GetFont(Typeface.Torus, size: 13.5f),
                                    Colour = Color4.White,
                                    Alpha = 0.4f,
                                },
                                new Container
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Size = new Vector2(120, 3),
                                    Masking = true,
                                    CornerRadius = 1.5f,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = Color4.White.Opacity(0.12f),
                                        },
                                        holdFill = new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Width = 0,
                                            Colour = Color4.White,
                                        },
                                    },
                                },
                            },
                        },
                    },
                };
            }

            private static Drawable createPill(Drawable icon, string text) => new Container
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                AutoSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 18,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"1A212C"),
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(10, 0),
                        Padding = new MarginPadding { Horizontal = 18, Vertical = 7 },
                        Children = new[]
                        {
                            icon,
                            new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = text,
                                Font = OsuFont.GetFont(Typeface.Torus, size: 17.5f, weight: FontWeight.SemiBold),
                                Colour = Color4.White,
                            },
                        },
                    },
                },
            };

            /// <summary>The flat eye icon (assets/attention/generate.py), blinking now and then.</summary>
            private Drawable createEye() => new Container
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Size = new Vector2(30, 22),
                Child = eye = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Texture = textures.Get(@"Intro/Attention/eye"),
                },
            };

            private Drawable createHeadphones()
            {
                var icon = new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(28, 22),
                };

                // headband: the top half of a ring
                icon.Add(new Container
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Size = new Vector2(24, 12),
                    Masking = true,
                    Child = new CircularContainer
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Size = new Vector2(22),
                        Masking = true,
                        BorderThickness = 2.8f,
                        BorderColour = Color4.White,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                            AlwaysPresent = true,
                        },
                    },
                });

                foreach (var side in new[] { Anchor.BottomLeft, Anchor.BottomRight })
                {
                    icon.Add(new CircularContainer
                    {
                        Anchor = side,
                        Origin = side,
                        X = side == Anchor.BottomLeft ? 1 : -1,
                        Y = -1,
                        Size = new Vector2(6, 11),
                        Masking = true,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.White,
                        },
                    });
                }

                var eq = new FillFlowContainer
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Y = -2,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(2, 0),
                };

                float[] heights = { 5f, 9f, 6f };

                for (int i = 0; i < 3; i++)
                {
                    eq.Add(bars[i] = new CircularContainer
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Size = new Vector2(2.4f, heights[i]),
                        Masking = true,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4Extensions.FromHex(@"86B06C"),
                        },
                    });
                }

                icon.Add(eq);
                return icon;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                float[] peaks = { 8f, 11f, 9f };
                float[] lows = { 4f, 5f, 4f };

                eye.Loop(e => e.Delay(900).ScaleTo(new Vector2(1, 0.1f), 70, Easing.InQuad)
                               .Then().ScaleTo(Vector2.One, 110, Easing.OutQuad)
                               .Then().Delay(700));

                for (int i = 0; i < 3; i++)
                {
                    int index = i;
                    Scheduler.AddDelayed(() => bars[index].Loop(b => b.ResizeHeightTo(peaks[index], 240, Easing.OutQuad)
                                                                      .Then().ResizeHeightTo(lows[index], 240, Easing.InOutQuad)), index * 90);
                }
            }
        }

        #endregion
    }
}
