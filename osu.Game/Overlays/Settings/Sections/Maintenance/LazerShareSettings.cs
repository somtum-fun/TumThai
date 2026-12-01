// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Game.Configuration;
using osu.Game.Database.LazerShare;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// TumThai: Settings → Maintenance → osu!lazer: share osu!lazer's beatmaps and skins.
    /// </summary>
    public partial class LazerShareSettings : SettingsSubsection
    {
        protected override LocalisableString Header => @"osu!lazer";

        [Resolved]
        private LazerShareRunner? runner { get; set; }

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        private readonly Bindable<string> folder = new Bindable<string>();

        private OsuTextFlowContainer status = null!;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, IPerformFromScreenRunner? performer)
        {
            config.BindWith(OsuSetting.LazerShareFolder, folder);

            AddRange(new Drawable[]
            {
                status = new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: 14))
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Padding = SettingsPanel.CONTENT_PADDING,
                },
                new SettingsButtonV2
                {
                    Text = @"Sync with osu!lazer now",
                    Keywords = new[] { @"lazer", @"share", @"sync", @"import", @"beatmaps", @"skins" },
                    Action = syncNow,
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Keep in sync",
                    HintText = @"Bring over what's new in osu!lazer every time TumThai starts.",
                    Current = config.GetBindable<bool>(OsuSetting.LazerShareKeepInSync),
                })
                {
                    Keywords = new[] { @"lazer", @"share", @"sync" },
                },
                new SettingsButtonV2
                {
                    Text = @"Choose osu!lazer's folder...",
                    Action = () => performer?.PerformFromScreen(menu => menu.Push(new LazerDirectorySelectScreen(folder))),
                },
            });

            folder.BindValueChanged(_ => updateStatus(), true);
        }

        private void updateStatus()
        {
            var install = runner?.FindInstall();

            status.Text = install != null
                ? $"Shares osu!lazer's beatmaps, skins and collections from {install.DataPath}, without using extra disk space. Your osu!lazer stays as it is: nothing is written to its folder, and its scores and settings aren't taken."
                : "osu!lazer wasn't found on this computer. If it's installed somewhere else, choose its folder.";
        }

        private void syncNow()
        {
            var install = runner?.FindInstall();

            if (runner == null || install == null)
            {
                notifications?.Post(new SimpleErrorNotification { Text = "osu!lazer wasn't found. Choose its folder first." });
                return;
            }

            runner.Start(install);
        }

        private partial class LazerDirectorySelectScreen : DirectorySelectScreen
        {
            private readonly Bindable<string> folder;

            public override LocalisableString HeaderText => @"Choose osu!lazer's folder";

            public LazerDirectorySelectScreen(Bindable<string> folder)
            {
                this.folder = folder;
            }

            protected override bool IsValidDirectory(DirectoryInfo? info) => info != null && LazerInstall.FromFolder(info.FullName) != null;

            protected override void OnSelection(DirectoryInfo directory)
            {
                folder.Value = directory.FullName;
                this.Exit();
            }
        }
    }
}
