// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Online;

namespace osu.Game.Audio
{
    public partial class PreviewTrackManager : Component
    {
        private readonly IAdjustableAudioComponent mainTrackAdjustments;

        private readonly BindableDouble muteBindable = new BindableDouble();

        private ITrackStore trackStore = null!;

        /// <summary>
        /// Base URL (scheme included, no trailing slash) of the configured custom server, or empty for the default server.
        /// </summary>
        private string serverUrl = string.Empty;

        protected TrackManagerPreviewTrack? CurrentTrack;

        public readonly BindableBool IsPlayingPreview = new BindableBool();

        public PreviewTrackManager(IAdjustableAudioComponent mainTrackAdjustments)
        {
            this.mainTrackAdjustments = mainTrackAdjustments;
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audioManager, OsuConfigManager config)
        {
            string customApiServer = config.Get<string>(OsuSetting.CustomApiUrl);
            string avatarHost = SomtumEndpointConfiguration.ResolveAvatarHost(customApiServer, config.Get<string>(OsuSetting.CustomAvatarUrl));

            // Resolve the server once here (the manager loads fully before any track is created), then hand
            // the URL to each track. Resolving it inside the track's GetTrack() is unsafe because that runs
            // during base-class dependency activation, before the track's own dependencies are injected.
            //
            // This resolves to the built-in server when nothing custom is configured, which is what keeps
            // previews working for the server's own beatmap sets.
            serverUrl = new SomtumEndpointConfiguration(customApiServer).APIUrl;

            // Trust the server's domain so preview audio served from it isn't blocked by
            // TrustedDomainOnlineStore (mirrors OsuGameBase.CreateOnlineStore()).
            trackStore = audioManager.GetTrackStore(new TrustedDomainOnlineStore(serverUrl, avatarHost));
        }

        /// <summary>
        /// Retrieves a <see cref="PreviewTrack"/> for a <see cref="IBeatmapSetInfo"/>.
        /// </summary>
        /// <param name="beatmapSetInfo">The <see cref="IBeatmapSetInfo"/> to retrieve the preview track for.</param>
        /// <returns>The playable <see cref="PreviewTrack"/>.</returns>
        public PreviewTrack Get(IBeatmapSetInfo beatmapSetInfo)
        {
            var track = CreatePreviewTrack(beatmapSetInfo, trackStore, serverUrl);

            track.Started += () => Schedule(() =>
            {
                CurrentTrack?.Stop();
                CurrentTrack = track;
                mainTrackAdjustments.AddAdjustment(AdjustableProperty.Volume, muteBindable);
                IsPlayingPreview.Value = true;
            });

            track.Stopped += () => Schedule(() =>
            {
                if (CurrentTrack != track)
                    return;

                CurrentTrack = null;
                mainTrackAdjustments.RemoveAdjustment(AdjustableProperty.Volume, muteBindable);
                IsPlayingPreview.Value = false;
            });

            return track;
        }

        /// <summary>
        /// Stops any currently playing <see cref="PreviewTrack"/>.
        /// </summary>
        /// <remarks>
        /// Only the immediate owner (an object that implements <see cref="IPreviewTrackOwner"/>) of the playing <see cref="PreviewTrack"/>
        /// can globally stop the currently playing <see cref="PreviewTrack"/>. The object holding a reference to the <see cref="PreviewTrack"/>
        /// can always stop the <see cref="PreviewTrack"/> themselves through <see cref="PreviewTrack.Stop()"/>.
        /// </remarks>
        /// <param name="source">The <see cref="IPreviewTrackOwner"/> which may be the owner of the <see cref="PreviewTrack"/>.</param>
        public void StopAnyPlaying(IPreviewTrackOwner source)
        {
            if (CurrentTrack == null || (CurrentTrack.Owner != null && CurrentTrack.Owner != source))
                return;

            CurrentTrack.Stop();
            // CurrentTrack should not be set to null here as it will result in incorrect handling in the track.Stopped callback above.
        }

        /// <summary>
        /// Stops any currently playing <see cref="PreviewTrack"/> regardless of owner.
        /// </summary>
        public void StopAnyPlaying() => CurrentTrack?.Stop();

        /// <summary>
        /// Creates the <see cref="TrackManagerPreviewTrack"/>.
        /// </summary>
        protected virtual TrackManagerPreviewTrack CreatePreviewTrack(IBeatmapSetInfo beatmapSetInfo, ITrackStore trackStore, string serverUrl) =>
            new TrackManagerPreviewTrack(beatmapSetInfo, trackStore, serverUrl);

        public partial class TrackManagerPreviewTrack : PreviewTrack
        {
            [Resolved]
            public IPreviewTrackOwner? Owner { get; private set; }

            private readonly IBeatmapSetInfo beatmapSetInfo;
            private readonly ITrackStore trackManager;
            private readonly string serverUrl;

            public TrackManagerPreviewTrack(IBeatmapSetInfo beatmapSetInfo, ITrackStore trackManager, string serverUrl)
            {
                this.beatmapSetInfo = beatmapSetInfo;
                this.trackManager = trackManager;
                this.serverUrl = serverUrl;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (Owner == null)
                    Logger.Log($"A {nameof(PreviewTrack)} was created without a containing {nameof(IPreviewTrackOwner)}. An owner should be added for correct behaviour.");
            }

            protected override Track GetTrack()
            {
                // Somtum custom sets (id >= 1e8) don't exist on b.ppy.sh, so their audio comes from the server.
                const long somtum_set_floor = 100_000_000;

                string url = beatmapSetInfo.OnlineID >= somtum_set_floor && !string.IsNullOrEmpty(serverUrl)
                    ? $@"{serverUrl}/api/private/audio/beatmapset/{beatmapSetInfo.OnlineID}"
                    : $@"https://b.ppy.sh/preview/{beatmapSetInfo.OnlineID}.mp3";

                return trackManager.Get(url);
            }
        }
    }
}
