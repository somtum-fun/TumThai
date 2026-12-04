// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    /// TumThai: Settings → Maintenance → osu!lazer &amp; forks: share beatmaps, skins and collections from osu!lazer or any lazer-based client.
    /// </summary>
    public partial class LazerShareSettings : SettingsSubsection
    {
        protected override LocalisableString Header => @"osu!lazer & forks";

        [Resolved]
        private LazerShareRunner? runner { get; set; }

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        private readonly Bindable<string> folder = new Bindable<string>();
        private readonly Bindable<string> selectedClient = new Bindable<string>();
        private readonly Dictionary<string, LazerInstall> availableInstalls = new Dictionary<string, LazerInstall>();

        private OsuTextFlowContainer status = null!;
        private SettingsItemV2 clientDropdownItem = null!;
        private ClientInstallDropdown clientDropdown = null!;
        private SettingsButtonV2 syncButton = null!;
        private bool updatingSelection;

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
                clientDropdownItem = new SettingsItemV2(clientDropdown = new ClientInstallDropdown(availableInstalls)
                {
                    Caption = @"Client to share from",
                    HintText = @"Switch between detected osu!lazer and fork installations on this computer.",
                    Current = selectedClient,
                })
                {
                    Keywords = new[] { @"lazer", @"fork", @"torii", @"g0v0", @"tachyon", @"client" },
                },
                syncButton = new SettingsButtonV2
                {
                    Text = @"Sync with osu!lazer or fork now",
                    Keywords = new[] { @"lazer", @"fork", @"torii", @"g0v0", @"tachyon", @"share", @"sync", @"import", @"beatmaps", @"skins" },
                    Action = syncNow,
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Keep in sync",
                    HintText = @"Bring over what's new from the shared lazer client every time TumThai starts.",
                    Current = config.GetBindable<bool>(OsuSetting.LazerShareKeepInSync),
                })
                {
                    Keywords = new[] { @"lazer", @"fork", @"share", @"sync" },
                },
                new SettingsButtonV2
                {
                    Text = @"Choose client folder...",
                    Keywords = new[] { @"lazer", @"fork", @"torii", @"g0v0", @"tachyon", @"folder" },
                    Action = () => performer?.PerformFromScreen(menu => menu.Push(new LazerDirectorySelectScreen(folder))),
                },
            });

            selectedClient.BindValueChanged(e =>
            {
                if (updatingSelection || string.IsNullOrEmpty(e.NewValue))
                    return;

                folder.Value = e.NewValue;
            });

            folder.BindValueChanged(_ => updateStatus(), true);
        }

        private void updateStatus()
        {
            availableInstalls.Clear();

            if (runner != null)
            {
                foreach (var detected in runner.DetectInstalls())
                    availableInstalls[detected.Root] = detected;
            }

            if (!string.IsNullOrEmpty(folder.Value))
            {
                var custom = LazerInstall.FromFolder(folder.Value);

                if (custom != null && !availableInstalls.Values.Any(existing => LazerInstall.IsSameFolder(existing.DataPath, custom.DataPath)))
                    availableInstalls[custom.Root] = custom;
            }

            var install = runner?.FindInstall();

            updatingSelection = true;
            try
            {
                clientDropdown.Items = availableInstalls.Keys.ToList();
                clientDropdownItem.Alpha = availableInstalls.Count > 1 ? 1 : 0;

                if (install != null)
                {
                    string? matchingKey = availableInstalls.FirstOrDefault(kvp =>
                        LazerInstall.IsSameFolder(kvp.Value.DataPath, install.DataPath) || LazerInstall.IsSameFolder(kvp.Value.Root, install.Root)).Key;

                    if (matchingKey != null)
                        selectedClient.Value = matchingKey;
                }
            }
            finally
            {
                updatingSelection = false;
            }

            syncButton.Text = install != null
                ? $"Sync with {install.DisplayName} now"
                : @"Sync with osu!lazer or fork now";

            status.Text = install != null
                ? $"Shares {install.DisplayName}'s beatmaps, skins and collections from {install.DataPath}, read-only and without using extra disk space. Supports osu!lazer and lazer-based clients (Torii, g0v0, Tachyon, etc.): nothing is written to its folder, and its scores and settings aren't taken."
                : "No osu!lazer or lazer-based client (Torii, g0v0, Tachyon, etc.) was found on this computer. If one is installed somewhere else, choose its folder below.";
        }

        private void syncNow()
        {
            var install = runner?.FindInstall();

            if (runner == null || install == null)
            {
                notifications?.Post(new SimpleErrorNotification { Text = "No osu!lazer or fork client was found. Choose its folder first." });
                return;
            }

            runner.Start(install);
        }

        private partial class ClientInstallDropdown : FormDropdown<string>
        {
            private readonly IReadOnlyDictionary<string, LazerInstall> installs;

            public ClientInstallDropdown(IReadOnlyDictionary<string, LazerInstall> installs)
            {
                this.installs = installs;
            }

            protected override LocalisableString GenerateItemText(string item) =>
                installs.TryGetValue(item, out var install)
                    ? $"{install.DisplayName} ({install.DataPath})"
                    : base.GenerateItemText(item);
        }

        private partial class LazerDirectorySelectScreen : DirectorySelectScreen
        {
            private readonly Bindable<string> folder;

            public override LocalisableString HeaderText => @"Choose osu!lazer or fork folder";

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
