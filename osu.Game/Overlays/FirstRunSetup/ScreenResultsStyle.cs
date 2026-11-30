// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai: pick the results screen, with a live preview of each.
    /// </summary>
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.ResultsScreen))]
    public partial class ScreenResultsStyle : WizardScreen
    {
        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            const float preview_width = 640;

            Content.Children = new Drawable[]
            {
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Text = FirstRunSetupOverlayStrings.ResultsScreenDescription,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                new SettingsEnumDropdown<ResultsScreenStyle>
                {
                    LabelText = UserInterfaceStrings.ResultsScreenStyle,
                    Current = config.GetBindable<ResultsScreenStyle>(OsuSetting.ResultsScreenStyle),
                },
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE * 0.8f))
                {
                    Text = FirstRunSetupOverlayStrings.ResultsAutoNote,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Alpha = 0.7f,
                },
                new Container
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Size = new Vector2(preview_width, preview_width / 16f * 9),
                    Child = new ResultsStylePreview { RelativeSizeAxes = Axes.Both },
                },
            };
        }
    }
}
