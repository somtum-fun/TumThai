// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.IO;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Configuration;
using osu.Game.IO;
using osu.Game.Localisation;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    public partial class MigrationSelectScreen : DirectorySelectScreen
    {
        [Resolved]
        private Storage storage { get; set; }

        [Resolved]
        private OsuGameBase game { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay dialogOverlay { get; set; }

        [Resolved(canBeNull: true)]
        private Database.LazerShare.LazerShareRunner lazerShare { get; set; }

        [Resolved(canBeNull: true)]
        private OsuConfigManager config { get; set; }

        protected override DirectoryInfo InitialPath => new DirectoryInfo(storage.GetFullPath(string.Empty)).Parent;

        public override bool AllowExternalScreenChange => false;

        public override bool DisallowExternalBeatmapRulesetChanges => true;

        public override bool HideOverlaysOnEnter => true;

        public override LocalisableString HeaderText => MaintenanceSettingsStrings.SelectNewLocation;

        protected override void OnSelection(DirectoryInfo directory)
        {
        // TumThai: never osu!lazer's or another lazer fork's own folder (both games would write to one database). Offer sharing instead.
        var foreignInstall = Database.LazerShare.LazerInstall.FromFolder(directory.FullName);
        string ownPath = storage.GetFullPath(string.Empty);
        bool isExistingTumThaiFolder = foreignInstall != null
                                       && (File.Exists(Path.Combine(foreignInstall.DataPath, @"tumthai-install-id"))
                                           || foreignInstall.DisplayName.StartsWith(@"TumThai", StringComparison.OrdinalIgnoreCase));
        bool isForeignLazerFolder = lazerShare?.IsLazerFolder(directory.FullName) == true
                                    || (foreignInstall != null
                                        && !isExistingTumThaiFolder
                                        && !Database.LazerShare.LazerInstall.IsSameFolder(foreignInstall.DataPath, ownPath)
                                        && !Database.LazerShare.LazerInstall.IsSameFolder(foreignInstall.Root, ownPath));

        if (isForeignLazerFolder)
        {
            dialogOverlay?.Push(new LazerFolderDialog(foreignInstall?.DisplayName ?? @"osu!lazer", () =>
            {
                if (foreignInstall != null && lazerShare != null)
                {
                    config?.SetValue(OsuSetting.LazerShareFolder, foreignInstall.Root);
                    lazerShare.Start(foreignInstall);
                }

                this.Exit();
            }));

            return;
        }

            var target = directory;

            try
            {
                var directoryInfos = target.GetDirectories();
                var fileInfos = target.GetFiles();

                if (directoryInfos.Length > 0 || fileInfos.Length > 0 || target.Parent == null)
                {
                    // Quick test for whether there's already an osu! install at the target path.
                    if (fileInfos.Any(f => f.Name == OsuGameBase.CLIENT_DATABASE_FILENAME))
                    {
                        dialogOverlay.Push(new ConfirmDialog(MaintenanceSettingsStrings.TargetDirectoryAlreadyInstalledOsu, () =>
                            {
                                (storage as OsuStorage)?.ChangeDataPath(target.FullName);
                                game.RestartAppWhenExited();
                                game.Exit();
                            },
                            () => { }));

                        return;
                    }

                    // Not using CreateSubDirectory as it throws unexpectedly when attempting to create a directory when already at the root of a disk.
                    // See https://cs.github.com/dotnet/runtime/blob/f1bdd5a6182f43f3928b389b03f7bc26f826c8bc/src/libraries/System.Private.CoreLib/src/System/IO/DirectoryInfo.cs#L88-L94
                    target = Directory.CreateDirectory(Path.Combine(target.FullName, @"TumThai"));
                }
            }
            catch (Exception e)
            {
                Logger.Log($"Error during migration: {e.Message}", level: LogLevel.Error);
                return;
            }

            ValidForResume = false;
            BeginMigration(target);
        }

        protected virtual void BeginMigration(DirectoryInfo target) => this.Push(new MigrationRunScreen(target));

        private partial class LazerFolderDialog : PopupDialog
        {
            public LazerFolderDialog(string clientName, Action setUpSharing)
            {
                HeaderText = $"That's {clientName}'s folder";
                BodyText = $"TumThai keeps its own folder, but can share {clientName}'s beatmaps and skins without using extra space.";
                Icon = osu.Framework.Graphics.Sprites.FontAwesome.Solid.ExclamationTriangle;
                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogOkButton
                    {
                        Text = @"Set up sharing",
                        Action = setUpSharing,
                    },
                    new PopupDialogCancelButton
                    {
                        Text = @"Pick another folder",
                    },
                };
            }
        }
    }
}
