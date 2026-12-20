// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime;
using System.Threading;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Logging;

namespace osu.Game.Performance
{
    public class HighPerformanceSessionManager : IHighPerformanceSessionManager
    {
        public bool IsSessionActive => activeSessions > 0;

        private int activeSessions;

        private GCLatencyMode originalGCMode;
        private GCLatencyMode? appliedGCMode;

        public IDisposable BeginSession()
        {
            enterSession();
            return new InvokeOnDisposal<HighPerformanceSessionManager>(this, static m => m.exitSession());
        }

        /// <summary>
        /// Retained for platform subclass compatibility; <see cref="HighPerformanceSessionManager"/> now always uses
        /// <see cref="GCLatencyMode.SustainedLowLatency"/> across gameplay sessions.
        /// </summary>
        protected virtual bool PreferSustainedLowLatencyGC => true;

        /// <summary>
        /// Invoked on the transition from zero to one active high-performance session so platform
        /// subclasses (Android ADPF / thread priority, Desktop MMCSS / power throttling) can engage
        /// hardware performance hints for gameplay.
        /// </summary>
        protected virtual void OnSessionStarted()
        {
        }

        /// <summary>
        /// Invoked when the last active high-performance session finishes so platform subclasses can
        /// release gameplay-specific OS scheduling and power boosts.
        /// </summary>
        protected virtual void OnSessionEnded()
        {
        }

        private void enterSession()
        {
            if (Interlocked.Increment(ref activeSessions) > 1)
            {
                Logger.Log($"High performance session requested ({activeSessions} running in total)");
                return;
            }

            Logger.Log("Starting high performance session");

            if (PotatoMode.UltraActive)
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }

            originalGCMode = GCSettings.LatencyMode;
            appliedGCMode = null;

            try
            {
                // Workstation GC's LowLatency mode shrinks the Gen 0 allocation budget drastically and forbids
                // background concurrent Gen 2 sweeps, causing 7-50 ms stop-the-world freezes mid-map in Unlimited mode.
                // SustainedLowLatency suppresses blocking Gen 2 pauses while permitting concurrent background Gen 2 sweeps.
                GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
                appliedGCMode = GCSettings.LatencyMode;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to set GC LatencyMode to {GCLatencyMode.SustainedLowLatency}");
            }

            try
            {
                OnSessionStarted();
            }
            catch (Exception ex)
            {
                Logger.Log($"Platform high-performance session hook failed on start: {ex.Message}", LoggingTarget.Performance);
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

            try
            {
                OnSessionEnded();
            }
            catch (Exception ex)
            {
                Logger.Log($"Platform high-performance session hook failed on exit: {ex.Message}", LoggingTarget.Performance);
            }

            if (appliedGCMode.HasValue && GCSettings.LatencyMode == appliedGCMode.Value)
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

            if (PotatoMode.UltraActive)
                GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
        }
    }
}
