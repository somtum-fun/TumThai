// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;

namespace osu.Game.Overlays.BeatmapSet
{
    public partial class AiGeneratedBeatmapBadge : BeatmapBadge
    {
        [BackgroundDependencyLoader]
        private void load()
        {
            BadgeText = @"AI";
            BadgeColour = Color4Extensions.FromHex(@"E08A1E");
        }
    }
}
