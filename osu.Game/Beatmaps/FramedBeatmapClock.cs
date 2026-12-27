// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.Linq;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Timing;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Screens.Play;

namespace osu.Game.Beatmaps
{
    internal interface ITimestampClockMapper
    {
        bool TryMapWallTimeToBeatmapTime(long wallTicks, out double beatmapTime);

        void MarkClockDiscontinuity();
    }

    /// <summary>
    /// A clock intended to be the single source-of-truth for beatmap timing.
    ///
    /// It provides some functionality:
    ///  - Optionally applies (and tracks changes of) online, beatmap, user, and platform offsets (see ctor argument applyOffsets).
    ///  - Adjusts <see cref="Seek"/> operations to account for any applied offsets, seeking in raw "beatmap" time values.
    ///  - Exposes track length.
    ///  - Allows changing the source to a new track (for cases like editor track updating).
    /// </summary>
    public partial class FramedBeatmapClock : Component, IFrameBasedClock, IAdjustableClock, ISourceChangeableClock, ITimestampClockMapper
    {
        private const int anchor_capacity = 256;
        private const double max_extrapolation_ms = 200;

        private readonly record struct ClockAnchor(long WallTicks, double BeatmapTime, double Rate);

        private readonly ClockAnchor[] anchors = new ClockAnchor[anchor_capacity];
        private int anchorHead;
        private int anchorCount;
        private bool hasDiscontinuityBoundary;
        private readonly bool applyOffsets;

        private readonly OffsetCorrectionClock? platformOffsetClock;
        private readonly OffsetCorrectionClock? onlineOffsetClock;
        private readonly OffsetCorrectionClock? userGlobalOffsetClock;
        private readonly FramedOffsetClock? userBeatmapOffsetClock;

        private readonly IFrameBasedClock finalClockSource;

        private Bindable<double>? userAudioOffset;

        private IDisposable? beatmapOffsetSubscription;

        private readonly DecouplingFramedClock decoupledTrack;
        private readonly InterpolatingFramedClock interpolatedTrack;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private AudioManager audioManager { get; set; } = null!;

        private Bindable<bool> experimentalAudio = null!;

        /// <summary>
        /// Store seek target for any <see cref="Seek"/> performed before <see cref="LoadState.Loaded"/>.
        /// </summary>
        /// <remarks>
        /// Initial seeks must be delayed until the <see cref="FramedBeatmapClock"/> instance is fully loaded.
        ///
        /// If not, <see cref="TotalAppliedOffset"/> will not be in a correct state and result in a potentially
        /// incorrect seek target.</remarks>
        private double? initialSeek;

        public bool IsRewinding { get; private set; }

        public FramedBeatmapClock(bool applyOffsets, bool requireDecoupling, IClock? source = null)
        {
            this.applyOffsets = applyOffsets;

            decoupledTrack = new DecouplingFramedClock(source) { AllowDecoupling = requireDecoupling };

            // An interpolating clock is used to ensure precise time values even when the host audio subsystem is not reporting
            // high precision times (on windows there's generally only 5-10ms reporting intervals, as an example).
            interpolatedTrack = new InterpolatingFramedClock(decoupledTrack)
            {
                DriftRecoveryHalfLife = 80,
            };

            if (applyOffsets)
            {
                platformOffsetClock = new OffsetCorrectionClock(interpolatedTrack);

                onlineOffsetClock = new OffsetCorrectionClock(platformOffsetClock);

                // User global offset (set in settings) should also be applied.
                userGlobalOffsetClock = new OffsetCorrectionClock(onlineOffsetClock);

                // User per-beatmap offset will be applied to this final clock.
                finalClockSource = userBeatmapOffsetClock = new FramedOffsetClock(userGlobalOffsetClock);
            }
            else
            {
                finalClockSource = interpolatedTrack;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (applyOffsets)
            {
                Debug.Assert(userBeatmapOffsetClock != null);
                Debug.Assert(onlineOffsetClock != null);
                Debug.Assert(userGlobalOffsetClock != null);

                userAudioOffset = config.GetBindable<double>(OsuSetting.AudioOffset);
                userAudioOffset.BindValueChanged(offset =>
                {
                    userGlobalOffsetClock.Offset = offset.NewValue;
                    MarkClockDiscontinuity();
                }, true);

                experimentalAudio = audioManager.UseExperimentalWasapi.GetBoundCopy();
                experimentalAudio.BindValueChanged(_ => updatePlatformOffset(), true);

                // TODO: this doesn't update when using ChangeSource() to change beatmap.
                beatmapOffsetSubscription = realm.RegisterForNotifications(
                    r => r.All<BeatmapInfo>().Where(b => b.ID == beatmap.Value.BeatmapInfo.ID),
                    (result, _) =>
                    {
                        var beatmapInfo = result.SingleOrDefault();

                        // for reasoning behind minus sign, see https://github.com/peppy/osu-stable-reference/blob/fa1197b286f491fbb80653332234675acd705b67/osu!/Audio/AudioEngine.cs#L825-L836
                        // the minus sign isn't applied to the user offset because in that case directionality is arbitrary,
                        // doesn't need to match across clients, and changing it would break existing user settings
                        onlineOffsetClock.Offset = -beatmapInfo?.BeatmapSet?.OnlineOffset ?? 0;

                        userBeatmapOffsetClock.Offset = beatmapInfo?.UserSettings.Offset ?? 0;
                        MarkClockDiscontinuity();
                    });
            }

            if (initialSeek != null)
            {
                double position = initialSeek.Value;
                initialSeek = null;
                Seek(position);
            }
        }

        /// <summary>
        /// Audio timings in general with newer BASS versions don't match stable.
        /// This only seems to be required on windows. We need to eventually figure out why, with a bit of luck.
        /// </summary>
        public const double WINDOWS_BASE_AUDIO_OFFSET = 15;

        /// <summary>
        /// An additional offset applied to account for experimental mode being much better.
        /// </summary>
        public const double WINDOWS_EXPERIMENTAL_AUDIO_OFFSET = -25;

        private void updatePlatformOffset()
        {
            if (!applyOffsets)
                return;

            Debug.Assert(platformOffsetClock != null);

            switch (RuntimeInfo.OS)
            {
                case RuntimeInfo.Platform.Windows:
                    platformOffsetClock.Offset = WINDOWS_BASE_AUDIO_OFFSET;

                    if (audioManager.UseExperimentalWasapi.Value)
                        platformOffsetClock.Offset += WINDOWS_EXPERIMENTAL_AUDIO_OFFSET;
                    break;

                default:
                    platformOffsetClock.Offset = 0;
                    break;
            }

            MarkClockDiscontinuity();
        }

        private bool processedForInput;

        internal void ProcessFrameForInput()
        {
            if (processedForInput)
                return;

            processClockFrame();
            processedForInput = true;
        }

        protected override void Update()
        {
            base.Update();

            if (processedForInput)
            {
                processedForInput = false;
                return;
            }

            processClockFrame();
        }

        private void processClockFrame()
        {
            finalClockSource.ProcessFrame();

            if (ElapsedFrameTime != 0)
                IsRewinding = ElapsedFrameTime < 0;

            recordClockAnchor();
        }

        public void MarkClockDiscontinuity()
        {
            anchorCount = 0;
            anchorHead = 0;
            hasDiscontinuityBoundary = true;
        }

        private void recordClockAnchor()
        {
            if (!finalClockSource.IsRunning || initialSeek != null)
            {
                if (anchorCount > 0)
                    MarkClockDiscontinuity();

                return;
            }

            long wallTicks = Stopwatch.GetTimestamp();
            double beatmapTime = finalClockSource.CurrentTime;
            double rate = finalClockSource.Rate;

            if (anchorCount > 0)
            {
                int latestIndex = (anchorHead - 1 + anchor_capacity) % anchor_capacity;
                var latest = anchors[latestIndex];

                if (wallTicks <= latest.WallTicks)
                {
                    anchors[latestIndex] = new ClockAnchor(latest.WallTicks, beatmapTime, rate);
                    return;
                }

                double dtMs = (wallTicks - latest.WallTicks) * 1000.0 / Stopwatch.Frequency;
                double expectedDelta = 0.5 * (latest.Rate + rate) * dtMs;
                double actualDelta = beatmapTime - latest.BeatmapTime;

                // Start a fresh anchor segment on unannounced underlying clock jumps/seeks.
                if ((actualDelta < 0 && rate >= 0) || Math.Abs(actualDelta - expectedDelta) > Math.Max(250.0, Math.Abs(expectedDelta) * 2.0))
                    MarkClockDiscontinuity();
            }

            if (anchorCount == anchor_capacity)
                hasDiscontinuityBoundary = false;

            anchors[anchorHead] = new ClockAnchor(wallTicks, beatmapTime, rate);
            anchorHead = (anchorHead + 1) % anchor_capacity;

            if (anchorCount < anchor_capacity)
                anchorCount++;
        }

        public bool TryMapWallTimeToBeatmapTime(long wallTicks, out double beatmapTime)
        {
            if (anchorCount == 0 || initialSeek != null || wallTicks <= 0)
            {
                beatmapTime = 0;
                return false;
            }

            double ticksToMs = 1000.0 / Stopwatch.Frequency;

            int newestIndex = (anchorHead - 1 + anchor_capacity) % anchor_capacity;
            var newest = anchors[newestIndex];

            if (wallTicks >= newest.WallTicks)
            {
                double dtMs = Math.Min((wallTicks - newest.WallTicks) * ticksToMs, max_extrapolation_ms);
                beatmapTime = newest.BeatmapTime + dtMs * newest.Rate;
                return true;
            }

            int oldestIndex = (anchorHead - anchorCount + anchor_capacity) % anchor_capacity;
            var oldest = anchors[oldestIndex];

            if (wallTicks <= oldest.WallTicks)
            {
                if (hasDiscontinuityBoundary)
                {
                    beatmapTime = oldest.BeatmapTime;
                    return true;
                }

                double dtMs = Math.Min((oldest.WallTicks - wallTicks) * ticksToMs, max_extrapolation_ms);
                beatmapTime = oldest.BeatmapTime - dtMs * oldest.Rate;
                return true;
            }

            for (int i = anchorCount - 1; i >= 1; i--)
            {
                int idx1 = (oldestIndex + i) % anchor_capacity;
                int idx0 = (oldestIndex + i - 1) % anchor_capacity;
                var a0 = anchors[idx0];

                if (wallTicks >= a0.WallTicks)
                {
                    var a1 = anchors[idx1];
                    long span = a1.WallTicks - a0.WallTicks;
                    double frac = span > 0 ? (double)(wallTicks - a0.WallTicks) / span : 1.0;
                    beatmapTime = a0.BeatmapTime + (a1.BeatmapTime - a0.BeatmapTime) * frac;
                    return true;
                }
            }

            beatmapTime = oldest.BeatmapTime;
            return true;
        }

        public double TotalAppliedOffset
        {
            get
            {
                if (!applyOffsets)
                    return 0;

                Debug.Assert(userGlobalOffsetClock != null);
                Debug.Assert(userBeatmapOffsetClock != null);
                Debug.Assert(onlineOffsetClock != null);
                Debug.Assert(platformOffsetClock != null);

                return userGlobalOffsetClock.RateAdjustedOffset + userBeatmapOffsetClock.Offset + onlineOffsetClock.RateAdjustedOffset + platformOffsetClock.RateAdjustedOffset;
            }
        }

        #region Delegation of IAdjustableClock / ISourceChangeableClock to decoupled clock.

        public void ChangeSource(IClock? source)
        {
            decoupledTrack.ChangeSource(source);
            MarkClockDiscontinuity();
        }

        public IClock Source => decoupledTrack.Source;

        public void Reset()
        {
            decoupledTrack.Reset();
            finalClockSource.ProcessFrame();
            MarkClockDiscontinuity();
        }

        public void Start()
        {
            MarkClockDiscontinuity();
            decoupledTrack.Start();
            finalClockSource.ProcessFrame();
            recordClockAnchor();
        }

        public void Stop()
        {
            decoupledTrack.Stop();
            finalClockSource.ProcessFrame();
            MarkClockDiscontinuity();
        }

        public bool Seek(double position)
        {
            // TotalAppliedOffset will not be correct until fully loaded.
            if (applyOffsets && !IsLoaded)
            {
                initialSeek = position;
                MarkClockDiscontinuity();
                return true;
            }

            MarkClockDiscontinuity();
            bool success = decoupledTrack.Seek(position - TotalAppliedOffset);
            finalClockSource.ProcessFrame();
            recordClockAnchor();

            return success;
        }

        public void ResetSpeedAdjustments()
        {
            decoupledTrack.ResetSpeedAdjustments();
            MarkClockDiscontinuity();
        }

        public double Rate
        {
            get => decoupledTrack.Rate;
            set
            {
                if (decoupledTrack.Rate == value)
                    return;

                decoupledTrack.Rate = value;
                MarkClockDiscontinuity();
            }
        }

        #endregion

        #region Delegation of IFrameBasedClock to clock with all offsets applied

        public double CurrentTime => initialSeek ?? finalClockSource.CurrentTime;

        public bool IsRunning => finalClockSource.IsRunning;

        public void ProcessFrame()
        {
            // Noop to ensure an external consumer doesn't process the internal clock an extra time.
        }

        public double ElapsedFrameTime => finalClockSource.ElapsedFrameTime;

        public double FramesPerSecond => finalClockSource.FramesPerSecond;

        #endregion

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            beatmapOffsetSubscription?.Dispose();
        }

        public string GetSnapshot()
        {
            return
                $"originalSource: {output(Source)}\n" +
                $"platformOffsetClock: {output(platformOffsetClock)}\n" +
                $"onlineOffsetClock: {output(onlineOffsetClock)}\n" +
                $"userGlobalOffsetClock: {output(userGlobalOffsetClock)}\n" +
                $"userBeatmapOffsetClock: {output(userBeatmapOffsetClock)}\n" +
                $"interpolatedTrack: {output(interpolatedTrack)}\n" +
                $"decoupledTrack: {output(decoupledTrack)}\n" +
                $"finalClockSource: {output(finalClockSource)}\n";

            string output(IClock? clock)
            {
                if (clock == null)
                    return "null";

                if (clock is IFrameBasedClock framed)
                    return $"current: {clock.CurrentTime:N2} running: {clock.IsRunning} rate: {clock.Rate} elapsed: {framed.ElapsedFrameTime:N2}";

                return $"current: {clock.CurrentTime:N2} running: {clock.IsRunning} rate: {clock.Rate}";
            }
        }
    }
}
