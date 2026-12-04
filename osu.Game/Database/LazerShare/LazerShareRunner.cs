// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Database.LazerShare
{
    /// <summary>
    /// TumThai: runs <see cref="LazerShareManager"/> in the background with a notification, and quietly at start when "keep in sync" is on.
    /// </summary>
    public partial class LazerShareRunner : Component
    {
        public readonly LazerShareManager Manager;

        private readonly GameHost host;
        private readonly Storage storage;
        private readonly OsuConfigManager config;
        private readonly INotificationOverlay? notifications;

        private int running;

        /// <summary>
        /// Sharing works on computers only (phones keep each app's files apart).
        /// </summary>
        public static bool Supported => RuntimeInfo.IsDesktop;

        public LazerShareRunner(RealmAccess realm, GameHost host, Storage storage, OsuConfigManager config, IAPIProvider api, INotificationOverlay? notifications)
        {
            this.host = host;
            this.storage = storage;
            this.config = config;
            this.notifications = notifications;

            Manager = new LazerShareManager(realm, storage, config, api);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (Supported && config.Get<bool>(OsuSetting.LazerShareKeepInSync) && !config.Get<bool>(OsuSetting.ShowFirstRunSetup))
            {
                // Let the game finish starting first.
                Scheduler.AddDelayed(() =>
                {
                    var install = FindInstall();

                    if (install != null)
                        Start(install, quiet: true);
                }, 10000);
            }
        }

        /// <summary>
        /// All osu!lazer and lazer-fork installations auto-detected on this computer.
        /// </summary>
        public IReadOnlyList<LazerInstall> DetectInstalls()
        {
            if (!Supported)
                return Array.Empty<LazerInstall>();

            return LazerInstall.DetectAll(LazerInstall.DefaultFolders(host.UserStoragePaths), storage.GetFullPath(string.Empty));
        }

        /// <summary>
        /// The osu!lazer or fork to share with: the folder picked in settings, or the first one found in default folders.
        /// </summary>
        public LazerInstall? FindInstall()
        {
            if (!Supported)
                return null;

            string picked = config.Get<string>(OsuSetting.LazerShareFolder);

            if (!string.IsNullOrEmpty(picked))
                return LazerInstall.FromFolder(picked);

            return LazerInstall.Detect(LazerInstall.DefaultFolders(host.UserStoragePaths), storage.GetFullPath(string.Empty));
        }

        /// <summary>
        /// Whether <paramref name="folder"/> belongs to another lazer/fork client (TumThai never uses it as its own folder).
        /// </summary>
        public bool IsLazerFolder(string folder)
        {
            string picked = config.Get<string>(OsuSetting.LazerShareFolder);
            var known = LazerInstall.DefaultFolders(host.UserStoragePaths);

            return LazerInstall.IsLazerFolder(folder, string.IsNullOrEmpty(picked) ? known : System.Linq.Enumerable.Append(known, picked));
        }

        /// <summary>
        /// What sharing would bring over (reads a copy of the source database; can take a few seconds on a big library).
        /// </summary>
        public Task<LazerSharePlan> Inspect(LazerInstall install, CancellationToken cancellationToken = default) =>
            Task.Factory.StartNew(() => Manager.Inspect(install, cancellationToken), cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        /// <summary>
        /// Brings over what's new in the source client, in the background. <paramref name="quiet"/>: no progress, and a notification only if something came over.
        /// Does nothing if a sync is already running.
        /// </summary>
        public void Start(LazerInstall install, bool quiet = false)
        {
            if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
                return;

            ProgressNotification? notification = null;

            if (!quiet)
            {
                notification = new ProgressNotification
                {
                    Text = $"Sharing beatmaps and skins from {install.DisplayName}...",
                    CompletionText = $"Shared with {install.DisplayName}.",
                    State = ProgressNotificationState.Active,
                };

                notifications?.Post(notification);
            }

            Task.Factory.StartNew(() =>
            {
                try
                {
                    var result = Manager.Sync(install, (text, progress) =>
                    {
                        if (notification == null) return;

                        notification.Text = text;
                        notification.Progress = progress;
                    }, notification?.CancellationToken ?? CancellationToken.None);

                    string summary = describe(install, result);

                    if (notification != null)
                    {
                        notification.CompletionText = summary;
                        notification.State = ProgressNotificationState.Completed;
                    }
                    else if (result.BeatmapSets + result.Skins > 0)
                        notifications?.Post(new SimpleNotification { Text = summary, Icon = FontAwesome.Solid.Sync });

                    // Ranked status from somtum.fun (not ppy's), 50 maps per request.
                    if (result.AddedSetIds.Count > 0)
                        Manager.RefreshOnlineStatus(result.AddedSetIds);
                }
                catch (OperationCanceledException)
                {
                    if (notification != null)
                        notification.State = ProgressNotificationState.Cancelled;
                }
                catch (Exception e)
                {
                    Logger.Error(e, $"osu!lazer sharing ({install.DisplayName}) failed: {e.Message}", LoggingTarget.Database);

                    string message = e is LazerShareException ? e.Message : $"Sharing with {install.DisplayName} failed: {e.Message}";

                    if (notification != null)
                    {
                        notification.Text = message;
                        notification.State = ProgressNotificationState.Cancelled;
                    }
                    else
                        notifications?.Post(new SimpleErrorNotification { Text = message });
                }
                finally
                {
                    Interlocked.Exchange(ref running, 0);
                }
            }, TaskCreationOptions.LongRunning);
        }

        private static string describe(LazerInstall install, LazerShareResult result)
        {
            if (result.BeatmapSets + result.Skins + result.Collections == 0)
                return $"Already up to date with {install.DisplayName}.";

            string space = result.CopiedBytes > 0 ? $" ({FormatBytes(result.CopiedBytes)} copied)" : " (no extra disk space)";
            return $"Shared {result.BeatmapSets:N0} beatmap sets, {result.Skins:N0} skins and {result.Collections:N0} collections from {install.DisplayName}{space}.";
        }

        public static string FormatBytes(long bytes) =>
            bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):N1} GB" : $"{Math.Max(1, bytes / (double)(1L << 20)):N0} MB";
    }
}
