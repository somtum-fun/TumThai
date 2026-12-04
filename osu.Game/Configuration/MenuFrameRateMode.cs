// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Configuration
{
    public enum MenuFrameRateMode
    {
        [Description("Same as gameplay")]
        SameAsGameplay = 0,

        [Description("120 Hz")]
        Hz120 = 120,

        [Description("90 Hz")]
        Hz90 = 90,

        [Description("60 Hz")]
        Hz60 = 60,

        [Description("30 Hz")]
        Hz30 = 30,
    }
}
