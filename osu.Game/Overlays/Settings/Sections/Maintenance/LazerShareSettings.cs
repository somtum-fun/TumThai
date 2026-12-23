// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
using osu.Game.Overlays.Dialog;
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

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        private CancellationTokenSource? duplicateScanCancellation;
        private SettingsButtonV2 reclaimButton = null!;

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
                    Keywords = new[] { @"lazer", @"fork", @"torii", @"g0v0", @"tachyon", @"morasooma", @"mosu", @"nekosu", @"client" },
                },
                syncButton = new SettingsButtonV2
                {
                    Text = @"Sync with osu!lazer or fork now",
                    Keywords = new[] { @"lazer", @"fork", @"torii", @"g0v0", @"tachyon", @"morasooma", @"mosu", @"nekosu", @"share", @"sync", @"import", @"beatmaps", @"skins" },
                    Action = syncNow,
                },
                reclaimButton = new SettingsButtonV2
                {
                    Text = @"Free duplicated files in TumThai",
                    Keywords = new[] { @"lazer", @"fork", @"space", @"duplicate", @"disk", @"clean" },
                    Alpha = 0,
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
                    Keywords = new[] { @"lazer", @"fork", @"torii", @"g0v0", @"tachyon", @"morasooma", @"mosu", @"folder" },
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

            if (install != null)
            {
                bool sameDriveHardLinks = runner?.Manager.CanHardLink(install) != false;
                string modeNote = sameDriveHardLinks
                    ? $"Shares {install.DisplayName}'s beatmaps, skins and collections from {install.DataPath}, read-only and without using extra disk space (hard-linked)."
                    : $"{install.DisplayName} is on another drive ({install.DataPath}), so TumThai reads its beatmap and skin files directly in place without copying them or using extra disk space (you can also move TumThai's folder to the same drive above to use hard links).";

                status.Text = $"{modeNote} Supports osu!lazer and lazer-based clients (Torii, g0v0, Tachyon, Morasooma, etc.): nothing is written to its folder, and its scores and settings aren't taken.";
            }
            else
            {
                status.Text = "No osu!lazer or lazer-based client (Torii, g0v0, Tachyon, Morasooma, etc.) was found on this computer. If one is installed somewhere else, choose its folder below.";
            }

            refreshDuplicateSpaceButton(install);
        }

        private void refreshDuplicateSpaceButton(LazerInstall? install)
        {
            duplicateScanCancellation?.Cancel();
            reclaimButton.Enabled.Value = true;
            reclaimButton.Text = @"Free duplicated files in TumThai";

            if (runner == null || install == null)
            {
                reclaimButton.Alpha = 0;
                reclaimButton.Action = null;
                return;
            }

            var targetInstall = install;
            reclaimButton.Alpha = 1;
            reclaimButton.Action = () => scanAndConfirmReclaim(targetInstall);
        }

        private void scanAndConfirmReclaim(LazerInstall targetInstall)
        {
            if (runner == null)
                return;

            duplicateScanCancellation?.Cancel();
            var cts = duplicateScanCancellation = new CancellationTokenSource();
            var token = cts.Token;

            reclaimButton.Enabled.Value = false;
            reclaimButton.Text = @"Scanning duplicated files...";

            Task.Run(() =>
            {
                var (dupFiles, dupBytes) = runner.Manager.CountDuplicatedLocalFiles(targetInstall, token);
                if (token.IsCancellationRequested)
                    return;

                Schedule(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    reclaimButton.Enabled.Value = true;

                    if (dupFiles <= 0 || dupBytes <= 0)
                    {
                        reclaimButton.Text = @"Free duplicated files in TumThai";
                        notifications?.Post(new SimpleNotification { Text = @"No duplicated local files were found in TumThai's folder." });
                        return;
                    }

                    string sizeText = LazerShareRunner.FormatBytes(dupBytes);
                    reclaimButton.Text = $"Free duplicated files in TumThai ({sizeText})";

                    void runReclaim() => runner.ReclaimDuplicates(targetInstall, updateStatus);

                    if (dialogOverlay != null)
                    {
                        dialogOverlay.Push(new ConfirmDialog(
                            $"Free {sizeText} ({dupFiles:N0} duplicated files) from TumThai's folder? TumThai will verify each file in {targetInstall.DisplayName} ({targetInstall.DataPath}) and read it directly from there.",
                            runReclaim));
                    }
                    else
                    {
                        runReclaim();
                    }
                });
            }, token);
        }

        protected override void Dispose(bool isDisposing)
        {
            duplicateScanCancellation?.Cancel();
            base.Dispose(isDisposing);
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
