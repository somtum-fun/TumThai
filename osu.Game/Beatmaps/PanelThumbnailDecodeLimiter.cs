// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
// Optimisation concept credited to Morasooma (https://github.com/morasooma/mosu) / GooGuTeam.

using System;
using System.Threading;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// Bounds concurrent Song Select carousel thumbnail decodes so sudden viewport jumps do not saturate
    /// the thread pool or allocate dozens of transient decode buffers simultaneously.
    /// </summary>
    internal static class PanelThumbnailDecodeLimiter
    {
        public static readonly SemaphoreSlim Gate = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
    }
}
