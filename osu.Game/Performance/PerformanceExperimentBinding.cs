// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Input;
using osu.Game.Configuration;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;

namespace osu.Game.Performance
{
    public sealed class PerformanceExperimentBinding : IDisposable
    {
        private readonly Bindable<bool> timestamps;
        private readonly Bindable<bool> throttle;
        private readonly Bindable<bool> pause;
        private readonly IBindable<LocalUserPlayingState> playing;

        public PerformanceExperimentBinding(OsuConfigManager config, IBindable<LocalUserPlayingState> playingState)
        {
            timestamps = config.GetBindable<bool>(OsuSetting.PerformanceExperimentTimestampedInput);
            throttle = config.GetBindable<bool>(OsuSetting.ThrottleAudioAnalysis);
            pause = config.GetBindable<bool>(OsuSetting.PauseAudioDevicePolling);
            playing = playingState.GetBoundCopy();

            timestamps.BindValueChanged(e => InputManager.UseTimestampedInput = FrameStabilityContainer.UseTimestampedInput = e.NewValue, true);
            throttle.BindValueChanged(e => BassAmplitudeProcessor.ThrottleUpdates = e.NewValue, true);
            pause.BindValueChanged(_ => updatePolling());
            playing.BindValueChanged(_ => updatePolling(), true);
        }

        private void updatePolling() => AudioManager.PauseDevicePolling = pause.Value && playing.Value == LocalUserPlayingState.Playing;

        public void Dispose()
        {
            timestamps.UnbindAll();
            throttle.UnbindAll();
            pause.UnbindAll();
            playing.UnbindAll();
            AudioManager.PauseDevicePolling = false;
            BassAmplitudeProcessor.ThrottleUpdates = false;
            InputManager.UseTimestampedInput = FrameStabilityContainer.UseTimestampedInput = false;
        }
    }
}
