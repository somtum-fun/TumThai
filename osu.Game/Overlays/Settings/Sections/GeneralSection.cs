// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Overlays.Settings.Sections.General;
using osu.Game.Updater;

namespace osu.Game.Overlays.Settings.Sections
{
    public partial class GeneralSection : SettingsSection
    {
        public override LocalisableString Header => CommonStrings.General;

        public override Drawable CreateIcon() => new SpriteIcon
        {
            Icon = OsuIcon.Settings
        };

        [BackgroundDependencyLoader]
        private void load(UpdateManager? updateManager)
        {
            Add(new QuickActionSettings());
            Add(new LanguageSettings());
            if (updateManager?.CanCheckForUpdate == true)
                Add(new UpdateSettings());
            if (RuntimeInfo.IsDesktop)
            {
                Add(new InstallationSettings());
                // TumThai: tosu-compatible data source for stream overlays
                Add(new StreamOverlaySettings());
                // TumThai: custom rulesets load from disk, which lazer only does on desktop; a server that isn't TomYum has none.
                if (TumThaiClient.IsTomYumServer)
                    Add(new CustomRulesetsSettings());
            }
        }
    }
}
