// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Online;
using UIKit;

namespace osu.iOS
{
    /// <summary>
    /// iOS's machine details for <see cref="TumThaiClient"/>: <c>IdentifierForVendor</c>, which stays the same for
    /// TumThai on this device until all apps from the same vendor are uninstalled. iOS has no osu!(stable).
    /// </summary>
    public class TumThaiIOSMachine : ITumThaiMachineInfo
    {
        public string? StableUninstallId => null;

        public string? MachineId => UIDevice.CurrentDevice.IdentifierForVendor?.AsString();
    }
}
