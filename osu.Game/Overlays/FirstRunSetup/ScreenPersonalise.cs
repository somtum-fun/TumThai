// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Localisation;

namespace osu.Game.Overlays.FirstRunSetup
{
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.Theme))]
    public partial class ScreenPersonalise : SetupPage
    {
        protected override int Page => 3;

        private Bindable<InterfaceTheme> theme = null!;
        private Bindable<ResultsScreenStyle> results = null!;
        private Bindable<PerformancePreset> performance = null!;
        private Bindable<bool>? touch;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, GameHost host)
        {
            theme = config.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);
            results = config.GetBindable<ResultsScreenStyle>(OsuSetting.ResultsScreenStyle);
            performance = config.GetBindable<PerformancePreset>(OsuSetting.PerformancePreset);

            var colours = new SetupRow(FontAwesome.Solid.Palette, FirstRunSetupOverlayStrings.Theme,
                theme.Value.GetLocalisableDescription(), OpenDetail<ScreenTheme>, SetupPalette.Lilac);
            var style = new SetupRow(FontAwesome.Solid.Trophy, FirstRunSetupOverlayStrings.ResultsScreen,
                results.Value.GetLocalisableDescription(), OpenDetail<ScreenResultsStyle>, SetupPalette.Lilac);
            Content.Add(Pair(colours, style));

            var suggested = PerformancePresetHelper.RecommendForCurrentDevice(host.Renderer.GpuAdapterDescription).Preset;
            var speed = new SetupRow(FontAwesome.Solid.TachometerAlt, FirstRunSetupOverlayStrings.Performance,
                "", OpenDetail<ScreenPerformance>, SetupPalette.Lilac);
            Content.Add(speed);
            Content.Add(new SetupRow(FontAwesome.Solid.Gamepad, FirstRunSetupOverlayStrings.Behaviour,
                SetupStrings.Classic, OpenDetail<ScreenBehaviour>, SetupPalette.Lilac));

            if (ScreenDroid.IsAvailable)
            {
                touch = config.GetBindable<bool>(OsuSetting.DroidByDefault);
                var droid = new SetupRow(FontAwesome.Solid.HandPointer, SetupStrings.Android,
                    "", OpenDetail<ScreenDroid>, SetupPalette.Lilac);
                touch.BindValueChanged(v => droid.Detail = v.NewValue ? FirstRunSetupOverlayStrings.DroidYes : FirstRunSetupOverlayStrings.DroidNo, true);
                Content.Add(droid);
            }

            theme.BindValueChanged(v => colours.Detail = v.NewValue.GetLocalisableDescription());
            results.BindValueChanged(v => style.Detail = v.NewValue.GetLocalisableDescription());
            performance.BindValueChanged(v => speed.Detail = LocalisableString.Interpolate(
                $"{v.NewValue.GetDescription()}  ·  {SetupStrings.Recommended(suggested.GetDescription())}"), true);
        }
    }
}
