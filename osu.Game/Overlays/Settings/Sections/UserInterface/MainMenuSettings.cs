// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using osu.Game.Screens.Menu;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;

namespace osu.Game.Overlays.Settings.Sections.UserInterface
{
    public partial class MainMenuSettings : SettingsSubsection
    {
        protected override LocalisableString Header => UserInterfaceStrings.MainMenuHeader;

        private IBindable<APIUser> user = null!;

        private readonly Bindable<SettingsNote.Data?> backgroundSourceNote = new Bindable<SettingsNote.Data?>();

        private partial class LazerFileSelector : FormFileSelector, IFormControl
        {
            public LazerFileSelector()
            {
                Current.BindValueChanged(_ => ValueChanged?.Invoke());
            }

            public event System.Action? ValueChanged;
            public bool IsDefault => Current.Value == null;
            public void SetDefault() => Current.Value = null;
            public bool IsDisabled => Current.Disabled;
            public float MainDrawHeight => DrawHeight;
            public IEnumerable<LocalisableString> FilterTerms => new[] { Caption, HintText };
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, IAPIProvider api)
        {
            user = api.LocalUser.GetBoundCopy();

            var intro = config.GetBindable<bool>(OsuSetting.LocalLazerIntro);
            var introNote = new Bindable<SettingsNote.Data?>();
            var picker = new LazerFileSelector
            {
                Caption = System.OperatingSystem.IsLinux() ? "osu!lazer AppImage or osu.Game.Resources.dll" : "osu!lazer osu.Game.Resources.dll",
                PlaceholderText = "Find automatically",
                HintText = "Select a file from your installed copy of osu!lazer. Clear to search automatically. Restart to apply.",
                AllowClear = true
            };
            var selected = config.Get<string>(OsuSetting.LocalLazerPath);
            if (Path.IsPathFullyQualified(selected) && File.Exists(selected))
                picker.Current.Value = new FileInfo(selected);
            else if (!string.IsNullOrEmpty(selected))
                config.SetValue(OsuSetting.LocalLazerPath, string.Empty);

            int revision = 0;
            picker.Current.BindValueChanged(file =>
            {
                int request = ++revision;
                string path = file.NewValue?.FullName ?? string.Empty;
                config.SetValue(OsuSetting.LocalLazerPath, path);
                config.LocalLazerIntroStatus = path.Length == 0 ? null : "Checking your local osu!lazer installation…";
                intro.TriggerChange();
                if (path.Length == 0)
                    return;

                Task.Run(() =>
                {
                    using var source = LocalLazerMusic.Find(path, out string status);
                    string message = source == null ? status : status + " Restart TumThai!Next to apply.";
                    Schedule(() =>
                    {
                        if (revision != request || config.Get<string>(OsuSetting.LocalLazerPath) != path)
                            return;

                        config.LocalLazerIntroStatus = message;
                        intro.TriggerChange();
                    });
                });
            });
            intro.BindValueChanged(enabled =>
            {
                introNote.Value = enabled.NewValue
                    ? new SettingsNote.Data(config.LocalLazerIntroStatus ?? "Restart TumThai!Next to check for your local osu!lazer installation.", SettingsNote.Type.Informational)
                    : null;
            }, true);

            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = UserInterfaceStrings.ShowMenuTips,
                    Current = config.GetBindable<bool>(OsuSetting.MenuTips)
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = UserInterfaceStrings.ShowStartupWarning,
                    Current = config.GetBindable<bool>(OsuSetting.ShowStartupWarning)
                })
                {
                    Keywords = [@"attention", @"caution", @"headphones", @"hit hard", @"intro"],
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Use the modern osu!lazer intro",
                    HintText = "Use local osu!lazer audio on startup and exit. Restart to apply.",
                    Current = intro
                })
                {
                    Note = { BindTarget = introNote },
                    Keywords = ["welcome", "triangles", "intro", "exit voice"],
                    Alpha = System.OperatingSystem.IsAndroid() || System.OperatingSystem.IsIOS() ? 0 : 1
                },
                new SettingsItemV2(picker)
                {
                    Keywords = ["welcome", "lazer", "intro", "location", "AppImage"],
                    Alpha = System.OperatingSystem.IsAndroid() || System.OperatingSystem.IsIOS() ? 0 : 1
                },
                new SettingsItemV2(new FormEnumDropdown<BackgroundSource>
                {
                    Caption = UserInterfaceStrings.BackgroundSource,
                    Current = config.GetBindable<BackgroundSource>(OsuSetting.MenuBackgroundSource),
                })
                {
                    Note = { BindTarget = backgroundSourceNote },
                },
                new SettingsItemV2(new FormEnumDropdown<SeasonalBackgroundMode>
                {
                    Caption = UserInterfaceStrings.SeasonalBackgrounds,
                    HintText = UserInterfaceStrings.SeasonalBackgroundsDescription,
                    Current = config.GetBindable<SeasonalBackgroundMode>(OsuSetting.SeasonalBackgroundMode),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = UserInterfaceStrings.FestiveTheming,
                    HintText = UserInterfaceStrings.FestiveThemingDescription,
                    Current = config.GetBindable<bool>(OsuSetting.FestiveTheming)
                })
                {
                    Keywords = new[] { "christmas", "xmas" },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            user.BindValueChanged(u =>
            {
                if (u.NewValue?.IsSupporter != true)
                    backgroundSourceNote.Value = new SettingsNote.Data(UserInterfaceStrings.NotSupporterNote, SettingsNote.Type.Informational);
                else
                    backgroundSourceNote.Value = null;
            }, true);
        }
    }
}
