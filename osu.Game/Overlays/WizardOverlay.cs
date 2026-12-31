// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Overlays.Mods;
using osu.Game.Screens.Footer;

namespace osu.Game.Overlays
{
    public partial class WizardOverlay : ShearedOverlayContainer
    {
        private ScreenStack? stack;
        private bool inDetail;

        protected virtual Dimension PanelWidth => new Dimension(minSize: 640, maxSize: 800);
        protected virtual float PanelPadding => 20;
        protected virtual IReadOnlyList<Type> Steps => steps;
        protected virtual LocalisableString? NextLabel => null;
        protected virtual LocalisableString DetailLabel => CommonStrings.Back;

        public ShearedButton? NextButton => DisplayedFooterContent?.NextButton;

        protected int? CurrentStepIndex { get; private set; }

        /// <summary>
        /// The currently displayed screen, if any.
        /// </summary>
        public WizardScreen? CurrentScreen => (WizardScreen?)stack?.CurrentScreen;

        private readonly List<Type> steps = new List<Type>();

        private Container screenContent = null!;

        private Container content = null!;

        private LoadingSpinner loading = null!;
        private ScheduledDelegate? loadingShowDelegate;

        public bool Completed { get; private set; }

        protected WizardOverlay(OverlayColourScheme scheme)
            : base(scheme)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            MainAreaContent.AddRange(new Drawable[]
            {
                content = new PopoverContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Bottom = 20 },
                    Child = new GridContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                        ColumnDimensions = new[]
                        {
                            new Dimension(),
                            PanelWidth,
                            new Dimension(),
                        },
                        Content = new[]
                        {
                            new[]
                            {
                                Empty(),
                                new InputBlockingContainer
                                {
                                    Masking = true,
                                    CornerRadius = 14,
                                    RelativeSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = ColourProvider.Background6,
                                        },
                                        loading = new LoadingSpinner(),
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Padding = new MarginPadding { Vertical = PanelPadding },
                                            Child = screenContent = new Container { RelativeSizeAxes = Axes.Both, },
                                        },
                                    },
                                },
                                Empty(),
                            },
                        }
                    }
                },
            });
        }

        [Resolved]
        private ScreenFooter footer { get; set; } = null!;

        public new WizardFooterContent? DisplayedFooterContent => base.DisplayedFooterContent as WizardFooterContent;

        public override VisibilityContainer CreateFooterContent()
        {
            var footerContent = new WizardFooterContent
            {
                ShowNextStep = ShowNextStep,
            };

            footerContent.OnLoadComplete += _ => UpdateButtons();
            return footerContent;
        }

        public override bool OnBackButton()
        {
            if (!inDetail && CurrentStepIndex == 0)
                return false;

            Debug.Assert(stack != null);

            loadingShowDelegate?.Cancel();
            loading.Hide();
            stack.Exit();
            if (inDetail)
                inDetail = false;
            else
                CurrentStepIndex--;

            UpdateButtons();
            return true;
        }

        public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (!e.Repeat)
            {
                switch (e.Action)
                {
                    case GlobalAction.Select:
                        DisplayedFooterContent?.NextButton.TriggerClick();
                        return true;

                    case GlobalAction.Back:
                        footer.BackButton.TriggerClick();
                        return false;
                }
            }

            return base.OnPressed(e);
        }

        protected override void PopIn()
        {
            base.PopIn();

            content.ScaleTo(0.99f)
                   .ScaleTo(1, 400, Easing.OutQuint);

            if (CurrentStepIndex == null)
                showFirstStep();
        }

        protected override void PopOut()
        {
            base.PopOut();

            content.ScaleTo(0.99f, 400, Easing.OutQuint);

            if (CurrentStepIndex == null)
            {
                stack?.FadeOut(100)
                     .Expire();
            }
        }

        protected void AddStep<T>()
            where T : WizardScreen
        {
            steps.Add(typeof(T));
        }

        /// <summary>
        /// TumThai: <see cref="AddStep{T}"/> for a step type known only at runtime.
        /// </summary>
        protected void AddStep(Type step)
        {
            if (!typeof(WizardScreen).IsAssignableFrom(step))
                throw new ArgumentException($@"{step} is not a {nameof(WizardScreen)}", nameof(step));

            steps.Add(step);
        }

        /// <summary>
        /// TumThai: forgets the steps, so another set can be added (only while no step is showing).
        /// </summary>
        protected void ClearSteps()
        {
            Debug.Assert(CurrentStepIndex == null);
            steps.Clear();
        }

        private void showFirstStep()
        {
            Debug.Assert(CurrentStepIndex == null);
            Completed = false;

            screenContent.Child = stack = new ScreenStack
            {
                RelativeSizeAxes = Axes.Both,
            };

            CurrentStepIndex = -1;
            ShowNextStep();
        }

        // A detail page sits on the same stack without advancing the parent wizard.
        protected void ShowDetail(WizardScreen screen)
        {
            if (CurrentStepIndex == null || inDetail || CurrentScreen?.IsLoaded != true)
                return;

            inDetail = true;
            pushScreen(screen);
            UpdateButtons();
        }

        private void pushScreen(Screen screen)
        {
            loadingShowDelegate?.Cancel();
            var show = loadingShowDelegate = Scheduler.AddDelayed(() => loading.Show(), 200);
            screen.OnLoadComplete += _ =>
            {
                if (loadingShowDelegate != show)
                    return;

                show.Cancel();
                loading.Hide();
            };

            stack!.Push(screen);
        }

        protected virtual void ShowNextStep()
        {
            Debug.Assert(CurrentStepIndex != null);
            Debug.Assert(stack != null);

            if (inDetail)
            {
                OnBackButton();
                return;
            }

            CurrentStepIndex++;

            if (CurrentStepIndex < Steps.Count)
            {
                pushScreen((Screen)Activator.CreateInstance(Steps[CurrentStepIndex.Value])!);
            }
            else
            {
                CurrentStepIndex = null;
                Completed = true;
                Hide();
            }

            UpdateButtons();
        }

        protected void UpdateButtons()
        {
            var footerContent = DisplayedFooterContent;
            if (footerContent == null)
                return;

            if (CurrentStepIndex != null && (inDetail || NextLabel != null))
            {
                footerContent.NextButton.Enabled.Value = true;
                footerContent.NextButton.Text = inDetail ? DetailLabel : NextLabel!.Value;
            }
            else
                footerContent.UpdateButtons(CurrentStepIndex, CurrentScreen, Steps);
        }

        public partial class WizardFooterContent : VisibilityContainer
        {
            public ShearedButton NextButton { get; private set; } = null!;

            public Action? ShowNextStep;

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                RelativeSizeAxes = Axes.Both;

                Padding = new MarginPadding { Right = OsuGame.SCREEN_EDGE_MARGIN };

                InternalChild = NextButton = new ShearedButton
                {
                    RelativeSizeAxes = Axes.X,
                    Text = FirstRunSetupOverlayStrings.GetStarted,
                    DarkerColour = colourProvider.Colour3,
                    LighterColour = colourProvider.Colour2,
                    Action = () => ShowNextStep?.Invoke(),
                };
            }

            public void UpdateButtons(int? currentStep, WizardScreen? currentScreen, IReadOnlyList<Type> steps)
            {
                NextButton.Enabled.Value = currentStep != null;

                if (currentStep == null)
                    return;

                bool isLastStep = currentStep == steps.Count - 1;

                if (currentScreen?.NextStepText != null)
                    NextButton.Text = currentScreen.NextStepText.Value;
                else
                {
                    NextButton.Text = isLastStep
                        ? CommonStrings.Finish
                        : LocalisableString.Interpolate($@"{CommonStrings.Next} ({steps[currentStep.Value + 1].GetLocalisableDescription()})");
                }
            }

            protected override void PopIn()
            {
                this.FadeIn();
            }

            protected override void PopOut()
            {
                this.Delay(400).FadeOut();
            }
        }
    }
}
