// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings.Sections.UserInterface;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai: pick the interface theme. It applies after one restart, which <see cref="FirstRunSetupOverlay"/> offers when setup ends.
    /// </summary>
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.Theme))]
    public partial class ScreenTheme : WizardScreen
    {
        private Bindable<InterfaceTheme> theme = null!;

        private ChoiceCard tumThai = null!;
        private ChoiceCard stable = null!;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            theme = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);

            // The osu!droid theme is gone; a setting still saying so is osu!stable (as in Settings).
            if (theme.Value == InterfaceTheme.OsuDroid)
                InterfaceThemeRestartCoordinator.SetWithoutPrompt(theme, InterfaceTheme.OsuStable);

            Content.Children = new Drawable[]
            {
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Text = FirstRunSetupOverlayStrings.ThemeDescription,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    ColumnDimensions = new[] { new Dimension(), new Dimension(GridSizeMode.Absolute, 10), new Dimension() },
                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            tumThai = new ChoiceCard(UserInterfaceStrings.ThemeTumThai, "The modern osu!lazer look, in TumThai's colours.", @"FirstRun/theme-tumthai",
                                () => pick(InterfaceTheme.TumThai))
                            {
                                FallbackPreview = () => new ResultsStylePreview { RelativeSizeAxes = Axes.Both, FixedStyle = ResultsScreenStyle.Lazer }
                            },
                            Empty(),
                            stable = new ChoiceCard(UserInterfaceStrings.ThemeOsuStable, "Classic osu! song select, HUD and results, with your osu!stable skins.", @"FirstRun/theme-stable",
                                () => pick(InterfaceTheme.OsuStable))
                            {
                                FallbackPreview = () => new ResultsStylePreview { RelativeSizeAxes = Axes.Both, FixedStyle = ResultsScreenStyle.Stable }
                            },
                        },
                    },
                },
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE * 0.8f))
                {
                    Text = FirstRunSetupOverlayStrings.ThemeRestartNote,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Alpha = 0.7f,
                    Margin = new MarginPadding { Top = 5 },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            theme.BindValueChanged(v =>
            {
                tumThai.Selected = !v.NewValue.IsThemed();
                stable.Selected = v.NewValue.IsThemed();
            }, true);
        }

        // No restart prompt here: setup asks once, at the end.
        private void pick(InterfaceTheme value) => InterfaceThemeRestartCoordinator.SetWithoutPrompt(theme, value);
    }
}
