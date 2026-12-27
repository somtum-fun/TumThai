// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Performance;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public abstract partial class Panel : PoolableDrawable, ICarouselPanel, IHasContextMenu
    {
        public const float CORNER_RADIUS = 10;

        /// <summary>
        /// TumThai: a song row's height in the stable theme. With its menu-button-background drawn at 1.22x the row, this
        /// matches osu!stable's row (~120px at 1080p); <see cref="BeatmapCarousel"/> spaces rows like stable around it.
        /// </summary>
        public const float STABLE_ROW_HEIGHT = 76f;

        private const float active_x_offset = 25f;

        protected const float DURATION = 400;

        protected float PanelXOffset { get; init; }

        private Container backgroundContainer = null!;
        private Container iconContainer = null!;

        private Drawable activationFlash = null!;
        private Drawable hoverLayer = null!;

        private Drawable keyboardSelectionLayer = null!;

        private PulsatingBox selectionLayer = null!;

        public Container TopLevelContent { get; private set; } = null!;

        private Container contentPaddingContainer = null!;
        protected Container Content { get; private set; } = null!;

        public Drawable Background
        {
            set => backgroundContainer.Child = value;
        }

        public Drawable Icon
        {
            set => iconContainer.Child = value;
        }

        private Color4? accentColour;

        public Color4? AccentColour
        {
            get => accentColour;
            set
            {
                if (value == accentColour)
                    return;

                accentColour = value;
                updateAccentColour();
            }
        }

        public sealed override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            if (item == null)
                return TopLevelContent.ReceivePositionalInputAt(screenSpacePos);

            var inputRectangle = TopLevelContent.DrawRectangle;

            // Cover the gaps introduced by the spacing between panels so that user mis-aims don't result in no-ops.
            inputRectangle = inputRectangle.Inflate(new MarginPadding
            {
                Top = item.CarouselInputLenienceAbove,
                Bottom = item.CarouselInputLenienceBelow,
            });

            return inputRectangle.Contains(TopLevelContent.ToLocalSpace(screenSpacePos));
        }

        [Resolved]
        private BeatmapCarousel? carousel { get; set; }

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved(canBeNull: true)]
        protected SkinManager? SkinManager { get; private set; }

        private readonly Bindable<InterfaceTheme> interfaceTheme = new Bindable<InterfaceTheme>();
        private IBindable<osu.Game.Skinning.Skin>? currentSkin;

        // TumThai: the interface theme currently selected (osu!stable / osu!droid recolour the listing).
        protected InterfaceTheme CurrentInterfaceTheme => interfaceTheme.Value.Effective();

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider, OsuColour colours)
        {
            config.BindWith(OsuSetting.InterfaceTheme, interfaceTheme);

            Anchor = Anchor.TopRight;
            Origin = Anchor.TopRight;

            RelativeSizeAxes = Axes.X;
            Height = CarouselItem.DEFAULT_HEIGHT;

            InternalChild = TopLevelContent = new Container
            {
                Masking = true,
                CornerRadius = CORNER_RADIUS,
                RelativeSizeAxes = Axes.Both,
                X = CORNER_RADIUS,
                Children = new[]
                {
                    backgroundContainer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    iconContainer = new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.Both,
                    },
                    contentPaddingContainer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = Content = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            CornerRadius = CORNER_RADIUS,
                            Masking = true,
                        },
                    },
                    hoverLayer = new Box
                    {
                        Alpha = 0,
                        Colour = colours.Blue.Opacity(0.1f),
                        Blending = BlendingParameters.Additive,
                        RelativeSizeAxes = Axes.Both,
                    },
                    selectionLayer = new PulsatingBox
                    {
                        Alpha = 0,
                        RelativeSizeAxes = Axes.Both,
                        Width = 0.8f,
                        Blending = BlendingParameters.Additive,
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                    },
                    keyboardSelectionLayer = new Box
                    {
                        Alpha = 0,
                        Colour = ColourInfo.GradientHorizontal(colourProvider.Highlight1.Opacity(0.1f), colourProvider.Highlight1.Opacity(0.4f)),
                        Blending = BlendingParameters.Additive,
                        RelativeSizeAxes = Axes.Both,
                    },
                    activationFlash = new Box
                    {
                        Colour = Color4.White.Opacity(0.4f),
                        Blending = BlendingParameters.Additive,
                        Alpha = 0f,
                        RelativeSizeAxes = Axes.Both,
                    },
                    new HoverSounds(),
                }
            };
        }

        public partial class PulsatingBox : BeatSyncedContainer
        {
            public int DepthLayer;

            private readonly Box box;

            public PulsatingBox()
            {
                EarlyActivationMilliseconds = 40;

                InternalChildren = new Drawable[]
                {
                    box = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                };
            }

            protected override void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
            {
                base.OnNewBeat(beatIndex, timingPoint, effectPoint, amplitudes);

                if (PotatoMode.UltraActive || Alpha == 0)
                    return;

                if (beatIndex % getFlashInterval(timingPoint.TimeSignature.Numerator) != 0)
                    return;

                double length = timingPoint.BeatLength;

                while (length < 250)
                    length *= 2;

                box
                    .FadeTo(0.8f, 40, Easing.Out)
                    .Then()
                    .FadeTo(0.4f, length, Easing.Out);
            }

            /// <summary>
            /// Returns the interval between flashes for this panel as a number of beats.
            /// </summary>
            /// <remarks>
            /// Interval has the following properties:
            /// <list type="number">
            /// <item><description>stay bar aligned</description></item>
            /// <item><description>higher DepthLayers flash less often than lower DepthLayers</description></item>
            /// <item><description>higher DepthLayers only flash when lower DepthLayers flash as well</description></item>
            /// <item><description>next smallest possible value to fulfill 1, 2 and 3</description></item>
            /// </list>
            /// </remarks>
            private long getFlashInterval(int beatsPerBar)
            {
                long beatsPerFlash = 1;
                int remainingBar = beatsPerBar;

                for (int i = 0; i < DepthLayer; i++)
                {
                    int factor = smallestPrimeFactor(remainingBar);

                    // when running out of prime factors, use 2 for higher multiple of beatsPerBar
                    if (factor <= 1)
                        factor = 2;

                    beatsPerFlash *= factor;

                    // divide out factor just used, so next iteration takes the next smallest prime factor
                    if (remainingBar % factor == 0)
                        remainingBar /= factor;
                }

                return beatsPerFlash;
            }

            private static int smallestPrimeFactor(int value)
            {
                for (int i = 2; i <= value / i; i++)
                {
                    if (value % i == 0)
                        return i;
                }

                return value;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (SkinManager != null)
            {
                currentSkin = SkinManager.CurrentSkin.GetBoundCopy();
                currentSkin.BindValueChanged(_ => ApplyInterfaceTheme());
            }

            interfaceTheme.BindValueChanged(_ => ApplyInterfaceTheme(), true);

            Expanded.BindValueChanged(_ =>
            {
                updateSelectedState();
                updateXOffset();
                ApplyInterfaceTheme();
            });

            Selected.BindValueChanged(_ =>
            {
                updateSelectedState();
                updateXOffset();
                ApplyInterfaceTheme();
            }, true);

            KeyboardSelected.BindValueChanged(selected =>
            {
                if (PotatoMode.UltraActive)
                {
                    keyboardSelectionLayer.ClearTransforms();
                    keyboardSelectionLayer.Alpha = selected.NewValue && !CurrentInterfaceTheme.IsThemed() ? 0.5f : 0f;
                    updateXOffset(animated: false);
                    return;
                }

                if (selected.NewValue && !CurrentInterfaceTheme.IsThemed())
                {
                    keyboardSelectionLayer.FadeIn(80, Easing.Out)
                                          .Then()
                                          .FadeTo(0.5f, 2000, Easing.OutQuint);
                }
                else
                    keyboardSelectionLayer.FadeOut(1000, Easing.OutQuint);

                updateXOffset();
            }, true);
        }

        protected virtual void ApplyInterfaceTheme()
        {
            bool isThemed = CurrentInterfaceTheme.IsThemed();

            if (isThemed)
            {
                TopLevelContent.ClearTransforms(false, nameof(EdgeEffect));
                TopLevelContent.EdgeEffect = default;
                TopLevelContent.BorderThickness = 0;
                Content.ClearTransforms(false, nameof(EdgeEffect));
                Content.EdgeEffect = default;
                Content.BorderThickness = 0;
            }

            TopLevelContent.CornerRadius = isThemed ? 0 : CORNER_RADIUS;
            TopLevelContent.Masking = !isThemed;
            Content.CornerRadius = isThemed ? 0 : CORNER_RADIUS;
            Content.Masking = !isThemed;
            iconContainer.Alpha = isThemed ? 0 : 1;
            backgroundContainer.Alpha = isThemed ? 0 : 1;
            if (isThemed)
            {
                selectionLayer.ClearTransforms();
                selectionLayer.Alpha = 0;
                keyboardSelectionLayer.ClearTransforms();
                keyboardSelectionLayer.Alpha = 0;
            }
            else if (Item != null)
            {
                updateSelectedState(animated: false);
            }
        }

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            // Slightly offset the flash animation based on the panel depth.
            // This assumes a minimum depth of -2 (groups).
            selectionLayer.DepthLayer = -Item!.DepthLayer;

            updateAccentColour();

            updateXOffset(animated: false);
            updateSelectedState(animated: false);

            if (PotatoMode.UltraActive)
                Alpha = 1;
            else
                this.FadeIn(DURATION, Easing.OutQuint);
        }

        protected override void FreeAfterUse()
        {
            CancelPendingLoads();
            base.FreeAfterUse();

            Hide();

            // Important to set this to null to handle reuse scenarios correctly, see `Item` implementation.
            item = null;
        }

        protected override bool OnClick(ClickEvent e)
        {
            // Item may be set to null before actual `FreeAfterUse`.
            // This is because Carousel knows to do this ahead of time and let the drawable fade/animate away.
            // See https://github.com/ppy/osu/blob/033e13cb3b79e6195ddcd9f659b04095aa52fd2f/osu.Game/Graphics/Carousel/Carousel.cs#L1132-L1135.
            if (item != null)
                carousel?.Activate(item);

            return true;
        }

        private void updateAccentColour()
        {
            var backgroundColour = accentColour ?? Color4.White;

            selectionLayer.Colour = ColourInfo.GradientHorizontal(backgroundColour.Opacity(0), backgroundColour.Opacity(0.5f));

            updateSelectedState(animated: false);
        }

        private void updateSelectedState(bool animated = true)
        {
            if (CurrentInterfaceTheme.IsThemed())
            {
                TopLevelContent.ClearTransforms(false, nameof(EdgeEffect));
                TopLevelContent.EdgeEffect = default;
                TopLevelContent.BorderThickness = 0;
                selectionLayer.ClearTransforms();
                selectionLayer.Alpha = 0;
                return;
            }

            bool selectedOrExpanded = Expanded.Value || Selected.Value;

            if (PotatoMode.UltraActive)
            {
                TopLevelContent.ClearTransforms(false, nameof(EdgeEffect));
                TopLevelContent.EdgeEffect = default;
                selectionLayer.ClearTransforms();
                selectionLayer.Alpha = selectedOrExpanded ? 1f : 0f;
                return;
            }

            var edgeEffectColour = accentColour ?? Color4Extensions.FromHex(@"4EBFFF");

            if (selectedOrExpanded)
            {
                TopLevelContent.EdgeEffect = new EdgeEffectParameters
                {
                    Type = EdgeEffectType.Shadow,
                    Radius = 2f,
                    Hollow = true,
                };
            }
            else
            {
                TopLevelContent.EdgeEffect = new EdgeEffectParameters
                {
                    Type = EdgeEffectType.Shadow,
                    Radius = 4f,
                    Hollow = true,
                    Offset = new Vector2(0f, 1f),
                };
            }

            TopLevelContent.FadeEdgeEffectTo(selectedOrExpanded ? edgeEffectColour.Opacity(0.8f) : Color4.Black.Opacity(0.2f), animated ? DURATION : 0, Easing.OutQuint);

            if (selectedOrExpanded)
                selectionLayer.FadeIn(100, Easing.OutQuint);
            else
                selectionLayer.FadeOut(200, Easing.OutQuint);
        }

        private void updateXOffset(bool animated = true)
        {
            float x = PanelXOffset + CORNER_RADIUS;

            if (!Expanded.Value && !Selected.Value)
            {
                if (this is PanelBeatmap || this is PanelBeatmapStandalone)
                    x += active_x_offset * 2;
                else
                    x += active_x_offset * 4;
            }

            if (!KeyboardSelected.Value)
                x += active_x_offset;

            if (IsHovered && CurrentInterfaceTheme.IsThemed())
                x -= 28f;

            TopLevelContent.MoveToX(x, animated && !PotatoMode.UltraActive ? DURATION : 0, Easing.OutQuint);
        }

        protected override bool OnHover(HoverEvent e)
        {
            hoverLayer.FadeIn(PotatoMode.UltraActive ? 0 : 100, Easing.OutQuint);
            if (CurrentInterfaceTheme.IsThemed())
                updateXOffset();
            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hoverLayer.FadeOut(PotatoMode.UltraActive ? 0 : 1000, Easing.OutQuint);
            if (CurrentInterfaceTheme.IsThemed())
                updateXOffset();
            base.OnHoverLost(e);
        }

        /// <summary>
        /// osu!stable theme: shrinks a row's text block (anchored at its vertical centre) so it stays inside the row, as
        /// stable's text does: a skin's row image can draw a thinner visible bar than the row, and the text would spill out.
        /// </summary>
        /// <param name="block">The text block, anchored and originated at its left centre.</param>
        /// <param name="fraction">How much of the row's height it may take.</param>
        protected void FitStableTextBlock(Drawable block, float fraction = 0.8f)
        {
            float available = DrawHeight * fraction;
            float height = block.DrawHeight;
            float scale = height > available && height > 0 ? available / height : 1;

            if (Math.Abs(block.Scale.X - scale) > 0.005f)
                block.Scale = new Vector2(scale);
        }

        /// <summary>
        /// TumThai!Next: where osu!stable puts a song row's text (x 75) and thumbnail (x 5.2) on menu-button-background,
        /// as a share of the image's own width, so they follow the image however wide it's drawn here. A skin's image often
        /// has a frame for the thumbnail on its left; fixed offsets would put the text inside that frame.
        /// </summary>
        /// <param name="background">The row's menu-button-background sprite.</param>
        /// <param name="stableX">The x in osu!stable's 640x480 units.</param>
        /// <param name="fallback">Used when there's no image (or before it's laid out).</param>
        protected static float StableRowOffset(Drawable background, float stableX, float fallback)
        {
            if (background is not Sprite { Texture: not null } sprite || sprite.DrawWidth <= 0)
                return fallback;

            return stableX * 1.6f / sprite.Texture.DisplayWidth * sprite.DrawWidth;
        }

        protected override void Update()
        {
            base.Update();

            float targetLeft = CurrentInterfaceTheme.IsThemed() ? 0 : iconContainer.DrawWidth;
            if (Math.Abs(contentPaddingContainer.Padding.Left - targetLeft) > 0.05f)
                contentPaddingContainer.Padding = contentPaddingContainer.Padding with { Left = targetLeft };
        }

        public abstract MenuItem[]? ContextMenuItems { get; }

        #region ICarouselPanel

        private CarouselItem? item;

        public CarouselItem? Item
        {
            get => item;
            set
            {
                if (ReferenceEquals(item, value))
                    return;

                // A panel can fade out or be rebound before it returns to the pool.
                if (item != null)
                    CancelPendingLoads();

                // If a new item is set and we already have an item, this is a special case of reuse.
                // See https://github.com/ppy/osu/blob/033e13cb3b79e6195ddcd9f659b04095aa52fd2f/osu.Game/Graphics/Carousel/Carousel.cs#L1071
                // To keep things simple, assume that we need to do a full refresh.
                //
                // In the future, this could be more contextual and check whether the associated model has actually changed.
                if (item != null && value != null)
                {
                    item = value;
                    PrepareForUse();
                }
                else
                    item = value;
            }
        }

        protected virtual void CancelPendingLoads()
        {
        }

        public BindableBool Selected { get; } = new BindableBool();
        public BindableBool Expanded { get; } = new BindableBool();
        public BindableBool KeyboardSelected { get; } = new BindableBool();

        public double DrawYPosition { get; set; }

        public virtual void Activated()
        {
            if (PotatoMode.UltraActive)
                return;

            activationFlash.FadeOutFromOne(1000, Easing.OutQuint);
        }

        #endregion
    }
}
