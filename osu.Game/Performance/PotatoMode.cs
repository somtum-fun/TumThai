// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Performance
{
    /// <summary>
    /// TumThai: the performance modes are TumThai!Next's (they need its osu!framework). Code shared with TumThai!Next still asks
    /// about them, so here they are always off.
    /// </summary>
    public static class PotatoMode
    {
        public static bool Active => false;

        public static bool UltraActive => false;
    }
}
