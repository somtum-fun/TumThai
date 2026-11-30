// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Input;
using osu.Game.Localisation;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai: on a touch device, whether song select starts with osu!droid mode picked (<see cref="OsuSetting.DroidByDefault"/>).
    /// </summary>
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.Droid))]
    public partial class ScreenDroid : WizardScreen
    {
        /// <summary>
        /// Only phones, tablets and touch-screen computers (once a finger has touched the screen) are asked.
        /// </summary>
        public static bool IsAvailable => RuntimeInfo.IsMobile || TouchScreen.Detected;

        private readonly Bindable<bool> droidByDefault = new Bindable<bool>();

        private ChoiceCard yes = null!;
        private ChoiceCard no = null!;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            config.BindWith(OsuSetting.DroidByDefault, droidByDefault);

            Content.Children = new Drawable[]
            {
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Text = FirstRunSetupOverlayStrings.DroidDescription,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE, weight: FontWeight.Bold))
                {
                    Text = FirstRunSetupOverlayStrings.DroidQuestion,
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
                            yes = new ChoiceCard(FirstRunSetupOverlayStrings.DroidYes, "Song select starts with osu!droid mode picked.", null, () => droidByDefault.Value = true),
                            Empty(),
                            no = new ChoiceCard(FirstRunSetupOverlayStrings.DroidNo, "Play like on a computer; pick osu!droid in the mods when you want it.", null,
                                () => droidByDefault.Value = false),
                        },
                    },
                },
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE * 0.8f))
                {
                    Text = FirstRunSetupOverlayStrings.DroidLater,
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

            droidByDefault.BindValueChanged(v =>
            {
                yes.Selected = v.NewValue;
                no.Selected = !v.NewValue;
            }, true);
        }
    }
}
