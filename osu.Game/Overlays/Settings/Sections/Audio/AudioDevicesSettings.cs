// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;

namespace osu.Game.Overlays.Settings.Sections.Audio
{
    public partial class AudioDevicesSettings : SettingsSubsection
    {
        protected override LocalisableString Header => AudioSettingsStrings.AudioDevicesHeader;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        private AudioDeviceDropdown dropdown = null!;

        private FormCheckBox? legacyAudio;

        private readonly Bindable<SettingsNote.Data?> androidLowLatencyNote = new Bindable<SettingsNote.Data?>();

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager osuConfig)
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(dropdown = new AudioDeviceDropdown
                {
                    Caption = AudioSettingsStrings.OutputDevice,
                })
                {
                    Keywords = new[] { "speaker", "headphone", "output" }
                },
            };

            if (RuntimeInfo.OS == RuntimeInfo.Platform.Windows)
            {
                Add(new SettingsItemV2(legacyAudio = new LegacyAudioCheckbox())
                {
                    Keywords = new[] { "wasapi", "latency", "exclusive", "legacy", "experimental" },
                });

                legacyAudio.Current.ValueChanged += _ => onDeviceChanged(string.Empty);
            }
            else if (RuntimeInfo.OS == RuntimeInfo.Platform.Android)
            {
                var androidLowLatency = osuConfig.GetBindable<bool>(OsuSetting.AndroidLowLatencyAudio);

                Add(new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Low-latency audio (Oboe / AAudio)",
                    HintText = "Uses native Google Oboe (AAudio MMAP Exclusive) for ~4 ms audio latency on speakers and wired/USB-C audio, automatically relaxing for Bluetooth.",
                    Current = androidLowLatency,
                })
                {
                    Keywords = new[] { "aaudio", "oboe", "mmap", "latency", "android", "low-latency", "bluetooth", "bass" },
                    Note = { BindTarget = androidLowLatencyNote },
                });

                androidLowLatency.BindValueChanged(v =>
                {
                    androidLowLatencyNote.Value = v.NewValue
                        ? new SettingsNote.Data(
                            "Active on speakers and wired/USB-C audio (AAudio MMAP Exclusive); automatically relaxes when Bluetooth headphones connect.",
                            SettingsNote.Type.Informational)
                        : new SettingsNote.Data(
                            "Uses standard 40 ms BASS audio buffers.",
                            SettingsNote.Type.Informational);
                }, true);
            }
            else if (RuntimeInfo.OS == RuntimeInfo.Platform.Linux)
            {
                var linuxLowLatency = osuConfig.GetBindable<bool>(OsuSetting.LinuxLowLatencyAudio);

                Add(new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Low-latency audio (PipeWire / ALSA)",
                    HintText = "Reduces BASS's audio buffer to ~5 ms (128-sample period) instead of 15 ms. Best paired with low PipeWire quantum (e.g. 64/48000); turn off if you hear crackles.",
                    Current = linuxLowLatency,
                })
                {
                    Keywords = new[] { "pipewire", "alsa", "pulse", "latency", "linux", "low-latency", "buffer", "bass" },
                });
            }

            audio.OnNewDevice += onDeviceChanged;
            audio.OnLostDevice += onDeviceChanged;
            dropdown.Current = audio.AudioDevice;

            onDeviceChanged(string.Empty);
        }

        private void onDeviceChanged(string _) => Scheduler.AddOnce(updateItems);

        private void updateItems()
        {
            var deviceItems = new List<string> { string.Empty };
            deviceItems.AddRange(audio.AudioDeviceNames);

            string preferredDeviceName = audio.AudioDevice.Value;
            if (deviceItems.All(kv => kv != preferredDeviceName))
                deviceItems.Add(preferredDeviceName);

            // The option dropdown for audio device selection lists all audio
            // device names. Dropdowns, however, may not have multiple identical
            // keys. Thus, we remove duplicate audio device names from
            // the dropdown. BASS does not give us a simple mechanism to select
            // specific audio devices in such a case anyways. Such
            // functionality would require involved OS-specific code.
            dropdown.Items = deviceItems
                             // Dropdown doesn't like null items. Somehow we are seeing some arrive here (see https://github.com/ppy/osu/issues/21271)
                             .Where(i => i.IsNotNull())
                             .Distinct()
                             .ToList();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (audio.IsNotNull())
            {
                audio.OnNewDevice -= onDeviceChanged;
                audio.OnLostDevice -= onDeviceChanged;
            }
        }

        private partial class AudioDeviceDropdown : FormDropdown<string>
        {
            protected override LocalisableString GenerateItemText(string item)
                => string.IsNullOrEmpty(item) ? CommonStrings.Default : base.GenerateItemText(item);
        }
    }

    public partial class LegacyAudioCheckbox : FormCheckBox
    {
        private Bindable<bool> configExperimentalAudio = null!;

        public LegacyAudioCheckbox()
        {
            Caption = AudioSettingsStrings.LegacyAudioLabel;
            HintText = AudioSettingsStrings.LegacyAudioTooltip;
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            configExperimentalAudio = audio.UseExperimentalWasapi.GetBoundCopy();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Manual two-way binding because we're inverting what the framework exposes.
            Current.ValueChanged += legacy =>
            {
                configExperimentalAudio.Value = !legacy.NewValue;
            };

            configExperimentalAudio.BindValueChanged(experimental =>
            {
                Current.Value = !experimental.NewValue;
            }, true);
        }
    }
}
