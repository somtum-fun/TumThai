// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Logging;

namespace osu.Game.Performance
{
    public class HighPerformanceSessionManager : IHighPerformanceSessionManager
    {
        public bool IsSessionActive => activeSessions > 0;

        private int activeSessions;

        private GCLatencyMode originalGCMode;
        private GCLatencyMode? sessionGCMode;

        public IDisposable BeginSession()
        {
            enterSession();
            return new InvokeOnDisposal<HighPerformanceSessionManager>(this, static m => m.exitSession());
        }

        private void enterSession()
        {
            if (Interlocked.Increment(ref activeSessions) > 1)
            {
                Logger.Log($"High performance session requested ({activeSessions} running in total)");
                return;
            }

            Logger.Log("Starting high performance session");

            originalGCMode = GCSettings.LatencyMode;
            sessionGCMode = null;

            try
            {
                // Workstation GC's LowLatency mode shrinks the Gen 0 allocation budget and disables background
                // concurrent Gen 2 sweeps, causing 7-50 ms stop-the-world GC freezes mid-song in Unlimited mode.
                // SustainedLowLatency suppresses blocking Gen 2 pauses while keeping background concurrent Gen 2 active.
                GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
                sessionGCMode = GCSettings.LatencyMode;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to set GC LatencyMode to {GCLatencyMode.SustainedLowLatency}");
            }
        }

        private void exitSession()
        {
            if (Interlocked.Decrement(ref activeSessions) > 0)
            {
                Logger.Log($"High performance session finished ({activeSessions} others remain)");
                return;
            }

            Logger.Log("Ending high performance session");

            if (sessionGCMode.HasValue && GCSettings.LatencyMode == sessionGCMode.Value)
            {
                try
                {
                    GCSettings.LatencyMode = originalGCMode;
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Failed to restore GC LatencyMode to {originalGCMode}");
                }
            }

            // No GC.Collect() as we were already collecting concurrently during gameplay.
        }
    }
}
