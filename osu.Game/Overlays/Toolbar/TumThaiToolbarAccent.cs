// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Configuration;
using osuTK.Graphics;

namespace osu.Game.Overlays.Toolbar
{
    /// <summary>
    /// TumThai: the toolbar's accents (the open panel's button, the clock) in somtum.fun's lime, the settings panel's
    /// highlight, on the lazer theme; the osu!stable theme keeps osu!'s colours. The theme only changes with a restart.
    /// </summary>
    public static class TumThaiToolbarAccent
    {
        private static readonly Color4 lime = new OverlayColourProvider(OverlayColourScheme.Lime).Highlight1;

        public static Color4 Or(Color4 osuColour, OsuConfigManager? config)
            => config != null && !config.Get<InterfaceTheme>(OsuSetting.InterfaceTheme).IsThemed() ? lime : osuColour;
    }
}
