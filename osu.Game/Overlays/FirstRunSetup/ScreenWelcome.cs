// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;

namespace osu.Game.Overlays.FirstRunSetup
{
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.WelcomeTitle))]
    public partial class ScreenWelcome : SetupPage
    {
        protected override int Page => 1;

        internal SetupRow QuickChoice { get; private set; } = null!;

        private Bindable<Language> language = null!;
        private Bindable<float> scale = null!;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase game, OsuConfigManager config)
        {
            language = game.CurrentLanguage.GetBoundCopy();
            scale = config.GetBindable<float>(OsuSetting.UIScale);

            var locale = new SetupRow(FontAwesome.Solid.Globe, GeneralSettingsStrings.LanguageHeader,
                language.Value.GetDescription(), OpenDetail<ScreenLanguage>);
            var size = new SetupRow(FontAwesome.Solid.Expand, GraphicsSettingsStrings.UIScaling,
                scale.Value.ToString("0%"), OpenDetail<ScreenUIScale>);

            SetupRow custom = null!;
            QuickChoice = new SetupRow(FontAwesome.Solid.Bolt, SetupStrings.Quick, SetupStrings.QuickHint, () => choose(true));
            custom = new SetupRow(FontAwesome.Solid.SlidersH, SetupStrings.Custom, SetupStrings.CustomHint, () => choose(false));
            Content.Children = new Drawable[]
            {
                locale,
                size,
                new OsuSpriteText
                {
                    Text = SetupStrings.Mode, Colour = SetupPalette.Paper,
                    Font = OsuFont.GetFont(size: 20, weight: FontWeight.SemiBold),
                    Margin = new MarginPadding { Top = 14 },
                },
                Pair(QuickChoice, custom)
            };
            QuickChoice.Selected = Setup?.QuickSetup == true;
            custom.Selected = !QuickChoice.Selected;

            language.BindValueChanged(v => locale.Detail = v.NewValue.GetDescription());
            scale.BindValueChanged(v => size.Detail = v.NewValue.ToString("0%"));

            void choose(bool fast)
            {
                Setup?.SetQuickSetup(fast);
                QuickChoice.Selected = fast;
                custom.Selected = !fast;
                RefreshProgress();
            }
        }
    }
}
