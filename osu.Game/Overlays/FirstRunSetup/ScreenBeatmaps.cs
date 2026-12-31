// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Database;
using osu.Game.Database.LazerShare;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Online.API;

namespace osu.Game.Overlays.FirstRunSetup
{
    [LocalisableDescription(typeof(FirstRunSetupBeatmapScreenStrings), nameof(FirstRunSetupBeatmapScreenStrings.Header))]
    public partial class ScreenBeatmaps : SetupPage
    {
        protected override int Page => 2;

        internal SetupRow ExploreRulesets { get; private set; } = null!;

        private SetupRow tutorial = null!;
        private SetupRow starterMaps = null!;
        private OsuSpriteText libraryCount = null!;

        [Resolved]
        private RealmAccess realmAccess { get; set; } = null!;

        private readonly List<IDisposable> subscriptions = new List<IDisposable>();

        [BackgroundDependencyLoader(permitNulls: true)]
        private void load(LazerShareRunner? lazerShare, LegacyImportManager? legacyImport)
        {
            Content.Add(tutorial = new SetupRow(FontAwesome.Solid.GraduationCap, SetupLibraryStrings.Tutorial, SetupLibraryStrings.TutorialDetail,
                () => download(tutorial, onlyTutorial: true), SetupPalette.Peach));
            Content.Add(starterMaps = new SetupRow(FontAwesome.Solid.Music, SetupLibraryStrings.StarterMaps, SetupLibraryStrings.StarterDetail,
                () => download(starterMaps, onlyTutorial: false), SetupPalette.Peach));

            Content.Add(ExploreRulesets = new SetupRow(FontAwesome.Solid.Gamepad, SetupStrings.ExploreRulesets, SetupStrings.ExploreRulesetsHint,
                OpenDetail<ScreenCustomRulesets>, SetupPalette.Peach));

            if (lazerShare?.FindInstall() is LazerInstall install)
            {
                Content.Add(new SetupRow(FontAwesome.Solid.Link, SetupLibraryStrings.Share(install.DisplayName), SetupLibraryStrings.ShareDetail,
                    OpenDetail<ScreenLazerShare>, SetupPalette.Peach));
            }

            if (legacyImport?.SupportsImportFromStable == true)
            {
                bool found = legacyImport.GetCurrentStableStorage() != null;
                Content.Add(new SetupRow(FontAwesome.Solid.FolderOpen,
                    found ? SetupLibraryStrings.Import : SetupLibraryStrings.FindStable,
                    found ? SetupLibraryStrings.ImportDetail : SetupLibraryStrings.FindStableDetail,
                    OpenDetail<ScreenImportFromStable>, SetupPalette.Peach));
            }

            Content.Add(libraryCount = new OsuSpriteText
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                Colour = SetupPalette.Mist,
                Alpha = 0,
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            subscriptions.Add(realmAccess.RegisterForNotifications(
                r => r.All<BeatmapSetInfo>().Where(s => !s.DeletePending && !s.Protected),
                (sets, _) =>
                {
                    int count = sets.Count;
                    Schedule(() =>
                    {
                        libraryCount.Text = SetupLibraryStrings.LibraryCount(count);
                        libraryCount.Alpha = count > 0 ? 1 : 0;
                    });
                }));
        }

        private void download(SetupRow row, bool onlyTutorial)
        {
            var downloader = new BundledBeatmapDownloader(onlyTutorial);
            AddInternal(downloader);

            var source = downloader.Dependencies.Get<BeatmapModelDownloader>();
            var trackers = downloader.DownloadTrackers.ToArray();
            var failed = new HashSet<int>();

            // A failed import can leave its tracker in Importing. The source reports both transfer and import failures.
            source.DownloadFailed += downloadFailed;
            subscriptions.Add(new InvokeOnDisposal(() => source.DownloadFailed -= downloadFailed));

            foreach (var tracker in trackers)
                tracker.State.BindValueChanged(_ => Scheduler.AddOnce(updateProgress));

            if (onlyTutorial)
                trackers.Single().Progress.BindValueChanged(_ => Scheduler.AddOnce(updateProgress));

            // Retry only missing songs through the same bundled download source.
            row.Action = () =>
            {
                row.Enabled.Value = false;
                row.Detail = CommonStrings.Downloading;

                foreach (var tracker in trackers.Where(canRetry))
                {
                    failed.Remove(tracker.TrackedItem.OnlineID);
                    source.Download(tracker.TrackedItem, isAutomaticDownload: true);
                }
            };

            updateProgress();

            void downloadFailed(ArchiveDownloadRequest<IBeatmapSetInfo> request) => Schedule(() =>
            {
                failed.Add(request.Model.OnlineID);
                updateProgress();
            });

            bool canRetry(BeatmapDownloadTracker tracker) =>
                tracker.State.Value == DownloadState.NotDownloaded
                || (tracker.State.Value == DownloadState.Importing && failed.Contains(tracker.TrackedItem.OnlineID));

            void updateProgress()
            {
                int ready = trackers.Count(t => t.State.Value == DownloadState.LocallyAvailable);
                bool complete = ready == trackers.Length;

                if (row.Selected != complete)
                    row.Selected = complete;

                row.Enabled.Value = !complete && trackers.All(t => t.State.Value == DownloadState.LocallyAvailable || canRetry(t));

                if (complete)
                    row.Detail = SetupLibraryStrings.Ready;
                else if (row.Enabled.Value)
                    row.Detail = SetupLibraryStrings.Retry;
                else if (!onlyTutorial)
                    row.Detail = SetupLibraryStrings.StarterProgress(ready, trackers.Length);
                else if (trackers[0].State.Value == DownloadState.Importing)
                    row.Detail = CommonStrings.Importing;
                else
                    row.Detail = SetupLibraryStrings.TutorialProgress(trackers[0].Progress.Value);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            foreach (var subscription in subscriptions)
                subscription.Dispose();

            subscriptions.Clear();
            base.Dispose(isDisposing);
        }
    }
}
