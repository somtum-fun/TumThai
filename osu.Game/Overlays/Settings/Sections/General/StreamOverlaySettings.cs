// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.IPC;

namespace osu.Game.Overlays.Settings.Sections.General
{
    /// <summary>
    /// TumThai: switch for <see cref="TumThaiOverlayDataSource"/> (tosu v2-compatible data for stream overlays).
    /// </summary>
    public partial class StreamOverlaySettings : SettingsSubsection
    {
        protected override LocalisableString Header => "Stream overlays";

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, Storage storage)
        {
            AddRange(new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Overlay data source (tosu compatible)",
                    HintText = "For stream overlays written for tosu (pp counters, now playing): TumThai itself answers ws://127.0.0.1:24050/websocket/v2 and /json/v2, on this PC only, "
                               + "so tosu isn't needed. It sends game state, beatmap, mods, score, hits, pp, your player name and rank; never password, e-mail, chat or file paths. "
                               + "tosu must not run at the same time (same port). Put overlays into the overlay folder; they are then at http://127.0.0.1:24050/<folder name>/.",
                    Current = config.GetBindable<bool>(OsuSetting.OverlayDataSource),
                })
                {
                    Keywords = new[] { @"tosu", @"overlay", @"stream", @"obs", @"websocket", @"pp counter", @"gosumemory", @"streamcompanion" },
                },
                new SettingsButtonV2
                {
                    Text = "Open overlay folder",
                    TooltipText = "Every subfolder here is one overlay (like tosu's static folder).",
                    Keywords = new[] { @"tosu", @"overlay", @"stream", @"obs" },
                    Action = () => storage.GetStorageForDirectory(TumThaiOverlayDataSource.OVERLAY_FOLDER).PresentExternally(),
                },
            });
        }
    }
}
