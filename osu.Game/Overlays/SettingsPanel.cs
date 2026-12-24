// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using osuTK;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Settings;
using osu.Game.Performance;
using osuTK.Graphics;

namespace osu.Game.Overlays
{
    [Cached]
    public abstract partial class SettingsPanel : OsuFocusedOverlayContainer
    {
        public const float CONTENT_MARGINS = 20;

        // extra right padding to give room to the revert-to-default button in settings controls.
        public static readonly MarginPadding CONTENT_PADDING = new MarginPadding { Left = 12, Right = 22 };

        public const float TRANSITION_LENGTH = 600;

        private const float sidebar_width = SettingsSidebar.EXPANDED_WIDTH;

        /// <summary>
        /// The width of the settings panel content, excluding the sidebar.
        /// </summary>
        public const float PANEL_WIDTH = 400;

        /// <summary>
        /// The full width of the settings panel, including the sidebar.
        /// </summary>
        public const float WIDTH = sidebar_width + PANEL_WIDTH;

        protected Container<Drawable> ContentContainer;

        protected override Container<Drawable> Content => ContentContainer;

        protected SettingsSidebar Sidebar;
        private SidebarIconButton selectedSidebarButton;

        public SettingsSectionsContainer SectionsContainer { get; private set; }

        protected SeekLimitedSearchTextBox SearchTextBox { get; private set; }

        protected override string PopInSampleName => "UI/settings-pop-in";
        protected override double PopInOutSampleBalance => -OsuGameBase.SFX_STEREO_STRENGTH;

        private readonly bool showBackButton;

        private LoadingLayer loading;
        private Box panelBackground;
        private StableBackButton stableBackButton;
        private IBindable<InterfaceTheme> interfaceTheme;

        private readonly List<SettingsSection> loadableSections = new List<SettingsSection>();

        private Task sectionsLoadingTask;

        public IBindable<SettingsSection> CurrentSection = new Bindable<SettingsSection>();

        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Pink);

        protected SettingsPanel(bool showBackButton)
        {
            this.showBackButton = showBackButton;
            RelativeSizeAxes = Axes.Y;
            AutoSizeAxes = Axes.X;
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            interfaceTheme = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);

            // TumThai: somtum.fun's lime on the lazer theme (upstream's is purple); pink stays the osu!stable theme's.
            // Changing the theme needs a restart, so once is enough.
            if (!interfaceTheme.Value.IsThemed())
                colourProvider.ChangeColourScheme(OverlayColourScheme.Lime);

            InternalChild = ContentContainer = new NonMaskedContent
            {
                X = -WIDTH + ExpandedPosition,
                Width = PANEL_WIDTH,
                RelativeSizeAxes = Axes.Y,
                Children = new Drawable[]
                {
                    panelBackground = new Box
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        Scale = new Vector2(2, 1), // over-extend to the left for transitions
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background4,
                        Alpha = 1,
                    },
                    loading = new LoadingLayer
                    {
                        State = { Value = Visibility.Visible }
                    }
                }
            };

            Add(new PopoverContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = SectionsContainer = new SettingsSectionsContainer
                {
                    Masking = true,
                    EdgeEffect = new EdgeEffectParameters
                    {
                        Colour = Color4.Black.Opacity(0),
                        Type = EdgeEffectType.Shadow,
                        Hollow = true,
                        Radius = 10
                    },
                    MaskingSmoothness = 0,
                    RelativeSizeAxes = Axes.Both,
                    ExpandableHeader = CreateHeader(),
                    SelectedSection = { BindTarget = CurrentSection },
                    FixedHeader = new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding
                        {
                            Vertical = 6,
                            Left = CONTENT_PADDING.Left,
                            Right = CONTENT_PADDING.Right,
                        },
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Child = SearchTextBox = new SettingsSearchTextBox
                        {
                            RelativeSizeAxes = Axes.X,
                            Origin = Anchor.TopCentre,
                            Anchor = Anchor.TopCentre,
                        }
                    },
                    Footer = CreateFooter().With(f => f.Alpha = 0)
                }
            });

            AddInternal(Sidebar = new SettingsSidebar(showBackButton)
            {
                BackButtonAction = Hide,
                Width = sidebar_width
            });

            AddInternal(stableBackButton = new StableBackButton
            {
                Action = Hide,
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Alpha = 0,
            });

            interfaceTheme.BindValueChanged(t =>
            {
                bool isThemed = t.NewValue.IsThemed();
                panelBackground.Colour = isThemed ? Color4.Black.Opacity(0.85f) : colourProvider.Background4;
                if (SectionsContainer.HeaderBackground != null)
                    SectionsContainer.HeaderBackground.Colour = isThemed ? Color4.Black.Opacity(0.92f) : colourProvider.Background5;
                if (stableBackButton != null)
                    stableBackButton.Alpha = isThemed ? 1f : 0f;
            }, true);
        }

        protected void AddSection(SettingsSection section)
        {
            if (IsLoaded)
                // just to keep things simple. can be accommodated for if we ever need it.
                throw new InvalidOperationException("All sections must be added before the panel is loaded.");

            loadableSections.Add(section);
        }

        /// <summary>
        /// Appends a section dynamically even after the panel has already been constructed or opened
        /// (for example, when a custom ruleset such as <c>touhosu</c> is installed in-game without restarting).
        /// </summary>
        protected void AddSectionDynamic(SettingsSection section)
        {
            if (sectionsLoadingTask == null)
            {
                loadableSections.Add(section);
                return;
            }

            sectionsLoadingTask.ContinueWith(_ => Schedule(() =>
            {
                LoadComponentAsync(section, loaded =>
                {
                    SectionsContainer.Add(loaded);

                    if (Sidebar != null)
                    {
                        var button = new SidebarIconButton
                        {
                            Section = loaded,
                            Action = () =>
                            {
                                if (!SectionsContainer.IsLoaded)
                                    return;

                                SectionsContainer.ScrollTo(loaded);
                            },
                        };

                        LoadComponentAsync(button, loadedButton =>
                        {
                            Sidebar.Add(loadedButton);
                            loadedButton.FadeInFromZero(PotatoMode.UltraActive ? 0 : fade_in_duration, Easing.OutQuint);
                        });
                    }
                });
            }), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        protected virtual Drawable CreateHeader() => new Container();

        protected virtual Drawable CreateFooter() => new Container();

        protected override void PopIn()
        {
            double transitionLength = PotatoMode.UltraActive ? 0 : TRANSITION_LENGTH;
            double waveDuration = PotatoMode.UltraActive ? 0 : WaveContainer.APPEAR_DURATION;

            ContentContainer.MoveToX(ExpandedPosition, transitionLength, Easing.OutQuint);

            SectionsContainer.FadeEdgeEffectTo(WaveContainer.SHADOW_OPACITY, waveDuration, Easing.Out);

            // delay load enough to ensure it doesn't overlap with the initial animation.
            // this is done as there is still a brief stutter during load completion which is more visible if the transition is in progress.
            // the eventual goal would be to remove the need for this by splitting up load into smaller work pieces, or fixing the remaining
            // load complete overheads.
            Scheduler.AddDelayed(loadSections, transitionLength / 3);

            Sidebar?.MoveToX(0, transitionLength, Easing.OutQuint);
            this.FadeTo(1, transitionLength / 2, Easing.OutQuint);

            SearchTextBox.TakeFocus();
            SearchTextBox.HoldFocus = true;
        }

        protected virtual float ExpandedPosition => 0;

        protected override void PopOut()
        {
            base.PopOut();

            double transitionLength = PotatoMode.UltraActive ? 0 : TRANSITION_LENGTH;
            double waveDuration = PotatoMode.UltraActive ? 0 : WaveContainer.DISAPPEAR_DURATION;

            SectionsContainer.FadeEdgeEffectTo(0, waveDuration, Easing.In);
            ContentContainer.MoveToX(-WIDTH + ExpandedPosition, transitionLength, Easing.OutQuint);

            Sidebar?.MoveToX(-sidebar_width, transitionLength, Easing.OutQuint);
            this.FadeTo(0, transitionLength / 2, Easing.OutQuint);

            SearchTextBox.HoldFocus = false;
            if (SearchTextBox.HasFocus)
                GetContainingFocusManager()!.ChangeFocus(null);
        }

        public override bool AcceptsFocus => true;

        protected override void OnFocus(FocusEvent e)
        {
            SearchTextBox.TakeFocus();
            base.OnFocus(e);
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            ContentContainer.Margin = new MarginPadding { Left = Sidebar?.DrawWidth ?? 0 };
        }

        private const double fade_in_duration = 500;

        private void loadSections()
        {
            if (sectionsLoadingTask != null)
                return;

            sectionsLoadingTask = LoadComponentsAsync(loadableSections, sections =>
            {
                double fadeDuration = PotatoMode.UltraActive ? 0 : fade_in_duration;
                SectionsContainer.AddRange(sections);
                SectionsContainer.Footer.FadeInFromZero(fadeDuration, Easing.OutQuint);
                SectionsContainer.SearchContainer.FadeInFromZero(fadeDuration, Easing.OutQuint);

                loading.Hide();

                SearchTextBox.Current.BindValueChanged(term => SectionsContainer.SearchTerm = term.NewValue, true);

                loadSidebarButtons();
            });
        }

        private void loadSidebarButtons()
        {
            if (Sidebar == null)
                return;

            LoadComponentsAsync(createSidebarButtons(), buttons =>
            {
                float delay = 0;
                double fadeDuration = PotatoMode.UltraActive ? 0 : fade_in_duration;

                foreach (var button in buttons)
                {
                    Sidebar.Add(button);

                    if (PotatoMode.UltraActive)
                        button.Alpha = 1;
                    else
                    {
                        button.FadeOut()
                              .Delay(delay)
                              .FadeInFromZero(fadeDuration, Easing.OutQuint);

                        delay += 40;
                    }
                }

                SectionsContainer.SelectedSection.BindValueChanged(section =>
                {
                    selectedSidebarButton?.Selected = false;

                    var iconButtons = Sidebar.Children.OfType<SidebarIconButton>().ToList();
                    var match = iconButtons.FirstOrDefault(b => b.Section == section.NewValue);

                    if (match != null && match.Section.UseSmallerSidebarButton && interfaceTheme.Value.IsThemed())
                    {
                        int idx = iconButtons.IndexOf(match);
                        for (int i = idx - 1; i >= 0; i--)
                        {
                            if (!iconButtons[i].Section.UseSmallerSidebarButton)
                            {
                                match = iconButtons[i];
                                break;
                            }
                        }
                    }

                    selectedSidebarButton = match;
                    selectedSidebarButton?.Selected = true;
                }, true);
            });
        }

        private IEnumerable<SidebarIconButton> createSidebarButtons()
        {
            foreach (var section in SectionsContainer)
            {
                yield return new SidebarIconButton
                {
                    Section = section,
                    Action = () =>
                    {
                        if (!SectionsContainer.IsLoaded)
                            return;

                        SectionsContainer.ScrollTo(section);
                    },
                };
            }
        }

        private partial class NonMaskedContent : Container<Drawable>
        {
            // masking breaks the pan-out transform with nested sub-settings panels.
            protected override bool ComputeIsMaskedAway(RectangleF maskingBounds) => false;
        }

        public partial class SettingsSectionsContainer : SectionsContainer<SettingsSection>
        {
            public SearchContainer<SettingsSection> SearchContainer;

            public string SearchTerm
            {
                get => SearchContainer.SearchTerm;
                set => SearchContainer.SearchTerm = value;
            }

            protected override FlowContainer<SettingsSection> CreateScrollContentContainer()
                => SearchContainer = new SearchContainer<SettingsSection>
                {
                    AutoSizeAxes = Axes.Y,
                    RelativeSizeAxes = Axes.X,
                    Direction = FillDirection.Vertical,
                };

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                HeaderBackground = new Box
                {
                    Colour = colourProvider.Background5,
                    RelativeSizeAxes = Axes.Both
                };

                SearchContainer.FilterCompleted += InvalidateScrollPosition;
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                // no null check because the usage of this class is strict
                HeaderBackground!.Alpha = -ExpandableHeader!.Y / ExpandableHeader.LayoutSize.Y;
            }
        }
    }
}
