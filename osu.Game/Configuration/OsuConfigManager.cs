// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Configuration.Tracking;
using osu.Framework.Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Beatmaps.Drawables.Cards;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.Dashboard.Friends;
using osu.Game.Overlays.Mods.Input;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Screens.OnlinePlay.Lounge.Components;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;
using osu.Game.Skinning;
using osu.Game.Users;

namespace osu.Game.Configuration
{
    public class OsuConfigManager : IniConfigManager<OsuSetting>, IGameplaySettings
    {
        // Session-only feedback. Only save an explicitly chosen file.
        internal string? LocalLazerIntroStatus { get; set; }

        public OsuConfigManager(Storage storage)
            : base(storage)
        {
        }

        /// <summary>
        /// Server hosts that were previously shipped as defaults. Installs that still hold one of these
        /// as an explicit value are moved back onto the current defaults, rather than being stranded on a
        /// server this client no longer targets. These are historical values: they must keep naming the old
        /// hosts, so do not update them when the current server changes.
        /// </summary>
        private static readonly (OsuSetting setting, string legacyValue)[] legacy_server_defaults =
        {
            (OsuSetting.CustomApiUrl, @"lazer.freedomdive.dev"),
            (OsuSetting.CustomAvatarUrl, @"a.freedomdive.dev"),
        };

        protected override void PerformLoad()
        {
            base.PerformLoad();

            foreach ((OsuSetting setting, string legacyValue) in legacy_server_defaults)
            {
                var bindable = GetBindable<string>(setting);

                if (string.Equals(bindable.Value?.Trim(), legacyValue, StringComparison.OrdinalIgnoreCase))
                    bindable.SetDefault();
            }
        }

        protected override void InitialiseDefaults()
        {
            SetDefault(OsuSetting.PerformanceExperimentTimestampedInput, false);
            SetDefault(OsuSetting.ThrottleAudioAnalysis, true);
            SetDefault(OsuSetting.PauseAudioDevicePolling, false);

            // UI/selection defaults
            SetDefault(OsuSetting.Ruleset, string.Empty);
            SetDefault(OsuSetting.Skin, SkinInfo.ARGON_SKIN.ToString());

            SetDefault(OsuSetting.BeatmapDetailTab, BeatmapDetailTab.Local);
            SetDefault(OsuSetting.BeatmapLeaderboardSortMode, LeaderboardSortMode.Score);
            SetDefault(OsuSetting.BeatmapDetailModsFilter, false);

            SetDefault(OsuSetting.ShowConvertedBeatmaps, true);
            SetDefault(OsuSetting.DisplayStarsMinimum, 0.0, 0, 10, 0.1);
            SetDefault(OsuSetting.DisplayStarsMaximum, 10.1, 0, 10.1, 0.1);

            SetDefault(OsuSetting.SongSelectGroupMode, GroupMode.None);
            SetDefault(OsuSetting.SongSelectSortingMode, SortMode.Title);
            SetDefault(OsuSetting.SongSelectCollectionFilter, string.Empty);

            SetDefault(OsuSetting.RandomSelectAlgorithm, RandomSelectAlgorithm.RandomPermutation);
            SetDefault(OsuSetting.ModSelectHotkeyStyle, ModSelectHotkeyStyle.Sequential);
            SetDefault(OsuSetting.ModSelectTextSearchStartsActive, true);

            SetDefault(OsuSetting.ChatDisplayHeight, ChatOverlay.DEFAULT_HEIGHT, 0.2f, 1f, 0.01f);

            SetDefault(OsuSetting.BeatmapListingCardSize, BeatmapCardSize.Normal);
            SetDefault(OsuSetting.BeatmapListingFeaturedArtistFilter, true);

            SetDefault(OsuSetting.ProfileCoverExpanded, true);

            SetDefault(OsuSetting.ToolbarClockDisplayMode, ToolbarClockDisplayMode.Full);

            SetDefault(OsuSetting.SongSelectBackgroundBlur, false);

            // Online settings
            SetDefault(OsuSetting.Username, string.Empty);
            SetDefault(OsuSetting.Token, string.Empty);

            SetDefault(OsuSetting.AutomaticallyDownloadMissingBeatmaps, true);

            SetDefault(OsuSetting.SavePassword, true).ValueChanged += enabled =>
            {
                if (enabled.NewValue)
                    SetValue(OsuSetting.SaveUsername, true);
                else
                    GetBindable<string>(OsuSetting.Token).SetDefault();
            };

            SetDefault(OsuSetting.SaveUsername, true).ValueChanged += enabled =>
            {
                if (!enabled.NewValue)
                {
                    GetBindable<string>(OsuSetting.Username).SetDefault();
                    SetValue(OsuSetting.SavePassword, false);
                }
            };

            SetDefault(OsuSetting.ExternalLinkWarning, true);
            SetDefault(OsuSetting.PreferNoVideo, false);

            SetDefault(OsuSetting.ShowOnlineExplicitContent, false);
            SetDefault(OsuSetting.ShowOnlineAiGeneratedContent, false);

            // both empty means "follow the built-in server"; SomtumEndpointConfiguration resolves them,
            // so no hostname is repeated here and the avatar host tracks whichever server is configured.
            SetDefault(OsuSetting.CustomApiUrl, string.Empty);
            SetDefault(OsuSetting.CustomAvatarUrl, string.Empty);
            SetDefault(OsuSetting.CustomWebsiteUrl, string.Empty);
            SetDefault(OsuSetting.CustomClientId, string.Empty);
            SetDefault(OsuSetting.CustomClientSecret, string.Empty);
            SetDefault(OsuSetting.ExternalServerEnabled, false);
            // TumThai: whether the active private server is a TomYum one (copied from its profile, like the URLs above).
            SetDefault(OsuSetting.ExternalServerIsTomYum, true);
            SetDefault(OsuSetting.ExternalServerProfilesJson, string.Empty);
            SetDefault(OsuSetting.ActiveExternalServerProfileId, string.Empty);
            SetDefault(OsuSetting.DefaultServerUsername, string.Empty);
            SetDefault(OsuSetting.DefaultServerToken, string.Empty);

            SetDefault(OsuSetting.NotifyOnUsernameMentioned, true);
            SetDefault(OsuSetting.NotifyOnPrivateMessage, true);
            SetDefault(OsuSetting.NotifyOnFriendPresenceChange, true);
            // TumThai: osu!(stable) players in the online list and friends, and spectating them (experimental).
            SetDefault(OsuSetting.ShowStablePlayers, false);

            // Audio
            SetDefault(OsuSetting.VolumeInactive, 0.25, 0, 1, 0.01);
            // TumThai: whether the volume goes down to VolumeInactive at all while the window isn't focused.
            SetDefault(OsuSetting.VolumeInactiveEnabled, true);

            SetDefault(OsuSetting.HitsoundVolume, 0.6, 0, 1, 0.01);

            SetDefault(OsuSetting.MenuVoice, true);
            SetDefault(OsuSetting.MenuMusic, true);
            SetDefault(OsuSetting.MenuTips, true);
            SetDefault(OsuSetting.ShowStartupWarning, true);
            SetDefault(OsuSetting.LocalLazerIntro, false);
            SetDefault(OsuSetting.LocalLazerPath, string.Empty);

            SetDefault(OsuSetting.AudioOffset, 0, -500.0, 500.0, 1);

            SetDefault(OsuSetting.AutomaticallyAdjustBeatmapOffset, false);

            // Input
            SetDefault(OsuSetting.MenuCursorSize, 1.0f, 0.5f, 2f, 0.01f);
            SetDefault(OsuSetting.GameplayCursorSize, 1.0f, 0.1f, 2f, 0.01f);
            SetDefault(OsuSetting.GameplayCursorDuringTouch, false);
            SetDefault(OsuSetting.AutoCursorSize, false);

            SetDefault(OsuSetting.MouseDisableButtons, false);
            SetDefault(OsuSetting.MouseDisableWheel, false);
            SetDefault(OsuSetting.ConfineMouseMode, OsuConfineMouseMode.DuringGameplay);

            SetDefault(OsuSetting.TouchDisableGameplayTaps, false);

            // Graphics
            SetDefault(OsuSetting.ShowFpsDisplay, false);
            SetDefault(OsuSetting.PotatoMode, false);
            SetDefault(OsuSetting.UltraUltimatePotatoMode, false);
            SetDefault(OsuSetting.UltraPotatoLivePerformance, false);

            SetDefault(OsuSetting.ShowStoryboard, true);
            SetDefault(OsuSetting.BeatmapSkins, true);
            SetDefault(OsuSetting.BeatmapColours, true);
            SetDefault(OsuSetting.BeatmapHitsounds, true);

            SetDefault(OsuSetting.CursorRotation, true);

#pragma warning disable CS0612 // Type or member is obsolete (setting default value to avoid risk of any future crashes)
            SetDefault(OsuSetting.MenuParallax, true);
#pragma warning restore CS0612 // Type or member is obsolete
            SetDefault(OsuSetting.MenuParallaxScale, 1.0f, 0.0f, 2.0f, 0.1f);

            // See https://stackoverflow.com/a/63307411 for default sourcing.
            SetDefault(OsuSetting.Prefer24HourTime, !CultureInfoHelper.SystemCulture.DateTimeFormat.ShortTimePattern.Contains(@"tt"));

            // Gameplay
            SetDefault(OsuSetting.PositionalHitsoundsLevel, 0.2f, 0, 1, 0.01f);
            SetDefault(OsuSetting.DimLevel, 0.7, 0, 1, 0.01);
            SetDefault(OsuSetting.BlurLevel, 0, 0, 1, 0.01);
            SetDefault(OsuSetting.LightenDuringBreaks, true);

            SetDefault(OsuSetting.HitLighting, true);
            SetDefault(OsuSetting.StarFountains, true);

            SetDefault(OsuSetting.HUDVisibilityMode, HUDVisibilityMode.Always);
            SetDefault(OsuSetting.ShowHealthDisplayWhenCantFail, true);
            SetDefault(OsuSetting.FadePlayfieldWhenHealthLow, true);
            SetDefault(OsuSetting.KeyOverlay, false);
            SetDefault(OsuSetting.ReplaySettingsOverlay, true);
            SetDefault(OsuSetting.ReplayPlaybackControlsExpanded, true);
            SetDefault(OsuSetting.GameplayLeaderboard, true);
            SetDefault(OsuSetting.AlwaysPlayFirstComboBreak, true);

            SetDefault(OsuSetting.FloatingComments, false);

            SetDefault(OsuSetting.ScoreDisplayMode, ScoringMode.Standardised);

            SetDefault(OsuSetting.IncreaseFirstObjectVisibility, true);
            SetDefault(OsuSetting.GameplayDisableWinKey, true);

            // Update
            SetDefault(OsuSetting.ReleaseStream, ReleaseStream.Lazer);

            SetDefault(OsuSetting.Version, string.Empty);

            SetDefault(OsuSetting.ShowFirstRunSetup, true);
            SetDefault(OsuSetting.ShowMobileDisclaimer, RuntimeInfo.IsMobile);

            SetDefault(OsuSetting.ScreenshotFormat, ScreenshotFormat.Jpg);
            SetDefault(OsuSetting.ScreenshotCaptureMenuCursor, false);

            SetDefault(OsuSetting.Scaling, ScalingMode.Off);
            SetDefault(OsuSetting.SafeAreaConsiderations, true);
            SetDefault(OsuSetting.ScalingBackgroundDim, 0.9f, 0.5f, 1f, 0.01f);

            SetDefault(OsuSetting.ScalingSizeX, 0.8f, 0.2f, 1f, 0.01f);
            SetDefault(OsuSetting.ScalingSizeY, 0.8f, 0.2f, 1f, 0.01f);

            SetDefault(OsuSetting.ScalingPositionX, 0.5f, 0f, 1f, 0.01f);
            SetDefault(OsuSetting.ScalingPositionY, 0.5f, 0f, 1f, 0.01f);

            if (RuntimeInfo.IsMobile)
                SetDefault(OsuSetting.UIScale, 1f, 0.8f, 1.1f, 0.01f);
            else
                SetDefault(OsuSetting.UIScale, 1f, 0.8f, 1.6f, 0.01f);

            SetDefault(OsuSetting.UIHoldActivationDelay, 200.0, 0.0, 500.0, 50.0);

            SetDefault(OsuSetting.IntroSequence, IntroSequence.Triangles);

            SetDefault(OsuSetting.MenuBackgroundSource, BackgroundSource.Skin);
            SetDefault(OsuSetting.SeasonalBackgroundMode, SeasonalBackgroundMode.Sometimes);

            SetDefault(OsuSetting.FestiveTheming, true);

            SetDefault(OsuSetting.DiscordRichPresence, DiscordRichPresenceMode.Full);

            SetDefault(OsuSetting.EditorDim, 0.25f, 0f, 1f, 0.25f);
            SetDefault(OsuSetting.EditorWaveformOpacity, 0.25f, 0f, 1f, 0.25f);
            SetDefault(OsuSetting.EditorShowHitMarkers, true);
            SetDefault(OsuSetting.EditorAutoSeekOnPlacement, true);
            SetDefault(OsuSetting.EditorLimitedDistanceSnap, false);
            SetDefault(OsuSetting.EditorShowSpeedChanges, false);
            SetDefault(OsuSetting.EditorScaleOrigin, EditorOrigin.GridCentre);
            SetDefault(OsuSetting.EditorRotationOrigin, EditorOrigin.GridCentre);
            SetDefault(OsuSetting.EditorAdjustExistingObjectsOnTimingChanges, true);

            SetDefault(OsuSetting.HideCountryFlags, false);

            SetDefault(OsuSetting.MultiplayerRoomFilter, RoomPermissionsFilter.All);
            SetDefault(OsuSetting.MultiplayerShowInProgressFilter, true);
            SetDefault(OsuSetting.MultiplayerShowFullFilter, false);

            SetDefault(OsuSetting.LastProcessedMetadataId, -1);

            SetDefault(OsuSetting.ComboColourNormalisationAmount, 0.2f, 0f, 1f, 0.01f);
            SetDefault(OsuSetting.UserOnlineStatus, UserStatus.Online);

            SetDefault(OsuSetting.EditorTimelineShowTimingChanges, true);
            SetDefault(OsuSetting.EditorTimelineShowBreaks, true);
            SetDefault(OsuSetting.EditorTimelineShowTicks, true);

            SetDefault(OsuSetting.EditorContractSidebars, false);

            SetDefault(OsuSetting.AlwaysShowHoldForMenuButton, false);
            SetDefault(OsuSetting.AlwaysRequireHoldingForPause, false);
            SetDefault(OsuSetting.EditorShowStoryboard, true);

            SetDefault(OsuSetting.EditorSubmissionNotifyOnDiscussionReplies, true);
            SetDefault(OsuSetting.EditorSubmissionLoadInBrowserAfterSubmission, true);

            SetDefault(OsuSetting.WasSupporter, false);

            // intentionally uses `DateTime?` and not `DateTimeOffset?` because the latter fails due to `DateTimeOffset` not implementing `IConvertible`
            SetDefault(OsuSetting.LastOnlineTagsPopulation, (DateTime?)null);

            SetDefault(OsuSetting.DashboardSortMode, UserSortCriteria.LastVisit);
            SetDefault(OsuSetting.DashboardDisplayStyle, OverlayPanelDisplayStyle.Card);

            SetDefault(OsuSetting.PMFriendsOnly, false);

            SetDefault(OsuSetting.UseResultsV2, false);

            SetDefault(OsuSetting.InputAudioHz, InputAudioHzMode.Hz1000);
            SetDefault(OsuSetting.InputAudioHzAutoTuned, false);
            // TumThai!Next: the rate used when InputAudioHz is Custom, within what the framework accepts.
            SetDefault(OsuSetting.InputAudioHzCustom, 1000, 250, 16000);
            SetDefault(OsuSetting.DisplayRefreshRate, DisplayRefreshRateMode.Automatic);
            SetDefault(OsuSetting.PerformancePreset, PerformancePreset.Custom);
            SetDefault(OsuSetting.MenuFrameRate, MenuFrameRateMode.SameAsGameplay);
            SetDefault(OsuSetting.IdleFrameRateDrop, true);
            SetDefault(OsuSetting.MenuRenderScale, 1.0f, 0.5f, 1.0f, 0.05f);
            SetDefault(OsuSetting.GameplayRenderScale, 1.0f, 0.5f, 1.0f, 0.05f);
            SetDefault(OsuSetting.ThermalProtection, RuntimeInfo.OS == RuntimeInfo.Platform.Android);
            SetDefault(OsuSetting.ShowLatencyCounter, false);
            SetDefault(OsuSetting.AndroidLowLatencyAudio, true);
            SetDefault(OsuSetting.LinuxLowLatencyAudio, false);
            SetDefault(OsuSetting.AndroidSustainedPerformance, false);
            SetDefault(OsuSetting.AndroidSustainedPerformanceMigrated, false);
            // TumThai: the default look; the osu!droid theme is Android-only.
            SetDefault(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai);
            SetDefault(OsuSetting.ResultsScreenStyle, ResultsScreenStyle.Auto); // TumThai
            SetDefault(OsuSetting.DroidByDefault, false); // TumThai: touch devices, asked in first-run setup
            SetDefault(OsuSetting.SetupVersionSeen, 0); // TumThai: which first-run setup steps this player has been offered
            // TumThai: sharing osu!lazer's beatmaps and skins (LazerShareManager).
            SetDefault(OsuSetting.LazerShareFolder, string.Empty);
            SetDefault(OsuSetting.LazerShareKeepInSync, false);
            SetDefault(OsuSetting.LazerShareMarker, string.Empty);
            SetDefault(OsuSetting.LazerShareSkinsSeen, string.Empty);
        }

        protected override bool CheckLookupContainsPrivateInformation(OsuSetting lookup)
        {
            switch (lookup)
            {
                case OsuSetting.Token:
                // TumThai: each server's saved sign-in (and private server OAuth secrets) live in these.
                case OsuSetting.DefaultServerToken:
                case OsuSetting.ExternalServerProfilesJson:
                case OsuSetting.CustomClientSecret:
                    return true;
            }

            return false;
        }

        public override TrackedSettings CreateTrackedSettings()
        {
            return new TrackedSettings
            {
                new TrackedSetting<bool>(OsuSetting.ShowFpsDisplay, state => new SettingDescription(
                    rawValue: state,
                    name: GlobalActionKeyBindingStrings.ToggleFPSCounter,
                    value: state ? CommonStrings.Enabled.ToLower() : CommonStrings.Disabled.ToLower(),
                    shortcut: LookupKeyBindings(GlobalAction.ToggleFPSDisplay))
                ),
                new TrackedSetting<bool>(OsuSetting.MouseDisableButtons, disabledState => new SettingDescription(
                    rawValue: !disabledState,
                    name: GlobalActionKeyBindingStrings.ToggleGameplayMouseButtons,
                    value: disabledState ? CommonStrings.Disabled.ToLower() : CommonStrings.Enabled.ToLower(),
                    shortcut: LookupKeyBindings(GlobalAction.ToggleGameplayMouseButtons))
                ),
                new TrackedSetting<bool>(OsuSetting.GameplayLeaderboard, state => new SettingDescription(
                    rawValue: state,
                    name: GlobalActionKeyBindingStrings.ToggleInGameLeaderboard,
                    value: state ? CommonStrings.Enabled.ToLower() : CommonStrings.Disabled.ToLower(),
                    shortcut: LookupKeyBindings(GlobalAction.ToggleInGameLeaderboard))
                ),
                new TrackedSetting<HUDVisibilityMode>(OsuSetting.HUDVisibilityMode, visibilityMode => new SettingDescription(
                    rawValue: visibilityMode,
                    name: GameplaySettingsStrings.HUDVisibilityMode,
                    value: visibilityMode.GetLocalisableDescription(),
                    shortcut: new TranslatableString(@"_", @"{0}: {1} {2}: {3}",
                        GlobalActionKeyBindingStrings.ToggleInGameInterface,
                        LookupKeyBindings(GlobalAction.ToggleInGameInterface),
                        GlobalActionKeyBindingStrings.HoldForHUD,
                        LookupKeyBindings(GlobalAction.HoldForHUD)))
                ),
                new TrackedSetting<ScalingMode>(OsuSetting.Scaling, scalingMode => new SettingDescription(
                        rawValue: scalingMode,
                        name: GraphicsSettingsStrings.ScreenScaling,
                        value: scalingMode.GetLocalisableDescription()
                    )
                ),
                new TrackedSetting<string>(OsuSetting.Skin, skin =>
                {
                    string skinName = string.Empty;

                    if (Guid.TryParse(skin, out var id))
                        skinName = LookupSkinName(id);

                    return new SettingDescription(
                        rawValue: skinName,
                        name: SkinSettingsStrings.SkinSectionHeader,
                        value: skinName,
                        shortcut: new TranslatableString(@"_", @"{0}: {1}",
                            GlobalActionKeyBindingStrings.RandomSkin,
                            LookupKeyBindings(GlobalAction.RandomSkin))
                    );
                }),
                new TrackedSetting<float>(OsuSetting.UIScale, scale => new SettingDescription(
                        rawValue: scale,
                        name: GraphicsSettingsStrings.UIScaling,
                        value: $"{scale:N2}x"
                        // TODO: implement lookup for framework platform key bindings
                    )
                ),
            };
        }

        public Func<Guid, string> LookupSkinName { private get; set; } = _ => @"unknown";
        public Func<GlobalAction, LocalisableString> LookupKeyBindings { private get; set; } = _ => @"unknown";

        IBindable<float> IGameplaySettings.ComboColourNormalisationAmount => GetOriginalBindable<float>(OsuSetting.ComboColourNormalisationAmount);
        IBindable<float> IGameplaySettings.PositionalHitsoundsLevel => GetOriginalBindable<float>(OsuSetting.PositionalHitsoundsLevel);
    }

    // IMPORTANT: These are used in user configuration files.
    // The naming of these keys should not be changed once they are deployed in a release, unless migration logic is also added.
    public enum OsuSetting
    {
        Ruleset,
        Token,
        MenuCursorSize,
        GameplayCursorSize,
        AutoCursorSize,
        GameplayCursorDuringTouch,
        DimLevel,
        BlurLevel,
        EditorDim,
        LightenDuringBreaks,
        ShowStoryboard,
        KeyOverlay,
        GameplayLeaderboard,
        PositionalHitsoundsLevel,
        AlwaysPlayFirstComboBreak,
        FloatingComments,
        HUDVisibilityMode,

        ShowHealthDisplayWhenCantFail,
        FadePlayfieldWhenHealthLow,

        /// <summary>
        /// Disables mouse buttons clicks during gameplay.
        /// </summary>
        MouseDisableButtons,
        MouseDisableWheel,
        ConfineMouseMode,

        /// <summary>
        /// Globally applied audio offset.
        /// This is added to the audio track's current time. Higher values will cause gameplay to occur earlier, relative to the audio track.
        /// </summary>
        AudioOffset,

        VolumeInactive,

        /// <summary>
        /// TumThai: whether <see cref="VolumeInactive"/> applies (lower the volume while the window is inactive).
        /// </summary>
        VolumeInactiveEnabled,
        MenuMusic,
        MenuVoice,
        MenuTips,
        CursorRotation,

        [Obsolete]
        MenuParallax, // todo: can be removed 20270101

        MenuParallaxScale,
        Prefer24HourTime,
        BeatmapDetailTab,
        BeatmapLeaderboardSortMode,
        BeatmapDetailModsFilter,
        Username,
        ReleaseStream,
        SavePassword,
        SaveUsername,
        DisplayStarsMinimum,
        DisplayStarsMaximum,
        SongSelectGroupMode,
        SongSelectSortingMode,
        SongSelectCollectionFilter,
        RandomSelectAlgorithm,
        ModSelectHotkeyStyle,
        ShowFpsDisplay,
        ChatDisplayHeight,
        BeatmapListingCardSize,
        ToolbarClockDisplayMode,
        SongSelectBackgroundBlur,
        Version,
        ShowFirstRunSetup,
        ShowConvertedBeatmaps,
        Skin,
        ScreenshotFormat,
        ScreenshotCaptureMenuCursor,
        BeatmapSkins,
        BeatmapColours,
        BeatmapHitsounds,
        IncreaseFirstObjectVisibility,
        ScoreDisplayMode,
        ExternalLinkWarning,
        PreferNoVideo,
        Scaling,
        ScalingPositionX,
        ScalingPositionY,
        ScalingSizeX,
        ScalingSizeY,
        ScalingBackgroundDim,
        UIScale,
        IntroSequence,
        NotifyOnUsernameMentioned,
        NotifyOnPrivateMessage,
        NotifyOnFriendPresenceChange,
        UIHoldActivationDelay,
        HitLighting,
        StarFountains,
        MenuBackgroundSource,
        GameplayDisableWinKey,
        SeasonalBackgroundMode,
        EditorWaveformOpacity,
        EditorShowHitMarkers,
        EditorAutoSeekOnPlacement,
        DiscordRichPresence,

        ShowOnlineExplicitContent,
        LastProcessedMetadataId,
        SafeAreaConsiderations,
        ComboColourNormalisationAmount,
        ProfileCoverExpanded,
        EditorLimitedDistanceSnap,
        ReplaySettingsOverlay,
        ReplayPlaybackControlsExpanded,
        AutomaticallyDownloadMissingBeatmaps,
        EditorShowSpeedChanges,
        TouchDisableGameplayTaps,
        ModSelectTextSearchStartsActive,

        /// <summary>
        /// The status for the current user to broadcast to other players.
        /// </summary>
        UserOnlineStatus,

        MultiplayerRoomFilter,
        HideCountryFlags,
        EditorTimelineShowTimingChanges,
        EditorTimelineShowTicks,
        AlwaysShowHoldForMenuButton,
        EditorContractSidebars,
        EditorScaleOrigin,
        EditorRotationOrigin,
        EditorTimelineShowBreaks,
        EditorAdjustExistingObjectsOnTimingChanges,
        AlwaysRequireHoldingForPause,
        MultiplayerShowInProgressFilter,
        MultiplayerShowFullFilter,
        BeatmapListingFeaturedArtistFilter,
        ShowMobileDisclaimer,
        EditorShowStoryboard,
        EditorSubmissionNotifyOnDiscussionReplies,
        EditorSubmissionLoadInBrowserAfterSubmission,

        /// <summary>
        /// Cached state of whether local user is a supporter.
        /// Used to allow early checks (ie for startup samples) to be in the correct state, even if the API authentication process has not completed.
        /// </summary>
        WasSupporter,

        LastOnlineTagsPopulation,

        AutomaticallyAdjustBeatmapOffset,

        DashboardSortMode,
        DashboardDisplayStyle,

        /// <summary>
        /// Blocks private messages, multiplayer room invites, and duel requests from people not on the user's friends list.
        /// </summary>
        PMFriendsOnly,

        /// <summary>
        /// Host (optionally with port) of a custom API server to connect to instead of the official one.
        /// When empty, the default endpoints are used. A restart is required for changes to take effect.
        /// </summary>
        CustomApiUrl,

        /// <summary>
        /// Host serving user avatars (used as the fallback when the API doesn't provide an avatar URL).
        /// Avatars are looked up as <c>https://{host}/{userId}</c>. When empty, the host follows the
        /// configured server; see <see cref="Online.SomtumEndpointConfiguration.ResolveAvatarHost"/>.
        /// </summary>
        CustomAvatarUrl,

        HitsoundVolume,

        /// <summary>
        /// Extreme-performance preset for weak machines. Read once at startup (restart-gated).
        /// </summary>
        PotatoMode,

        /// <summary>
        /// Ultra-aggressive low-RAM and low-CPU gameplay preset for ultra-weak devices (e.g. 2 GB RAM / old mobile SoCs). Read once at startup (restart-gated).
        /// </summary>
        UltraUltimatePotatoMode,

        /// <summary>
        /// Whether the live pp (pp counters in skins, the gameplay leaderboard) is still worked out while Ultra Ultimate Potato Mode is on.
        /// </summary>
        UltraPotatoLivePerformance,

        /// <summary>
        /// Target rate (in Hz) for the input, audio, and multi-threaded update threads.
        /// </summary>
        InputAudioHz,

        /// <summary>
        /// Whether the first-launch hardware auto-tuner has already chosen a default for <see cref="InputAudioHz"/>.
        /// </summary>
        InputAudioHzAutoTuned,

        /// <summary>
        /// The input/audio rate in Hz when <see cref="InputAudioHz"/> is <see cref="InputAudioHzMode.Custom"/>.
        /// </summary>
        InputAudioHzCustom,

        /// <summary>
        /// Displays the real-time Audio / Input / Draw latency counter in the bottom-right corner.
        /// </summary>
        ShowLatencyCounter,

        /// <summary>
        /// Enables native Oboe / AAudio MMAP Exclusive low-latency output on Android.
        /// </summary>
        AndroidLowLatencyAudio,

        /// <summary>
        /// Enables low-latency BASS audio buffering (~5 ms, 128-sample period) on Linux (PipeWire / ALSA).
        /// </summary>
        LinuxLowLatencyAudio,

        /// <summary>
        /// Requests Android's Sustained Performance Mode on supported devices to reduce thermal throttling during long sessions.
        /// </summary>
        AndroidSustainedPerformance,

        /// <summary>
        /// Whether existing installs have been migrated once off the old default-enabled <see cref="AndroidSustainedPerformance"/> cap.
        /// </summary>
        AndroidSustainedPerformanceMigrated,

        /// <summary>
        /// Preferred display refresh rate (in Hz) for Android display mode selection and frame-sync multiplier calculations.
        /// </summary>
        DisplayRefreshRate,

        /// <summary>
        /// Selected performance preset (High / Balanced / Battery / Potato / Extreme Potato / Custom).
        /// </summary>
        PerformancePreset,

        /// <summary>
        /// Optional draw frame rate cap (in Hz) applied on non-gameplay screens (main menu, song select, results, settings).
        /// </summary>
        MenuFrameRate,

        /// <summary>
        /// Drops menu draw frame rate to 30 Hz after 30 seconds without input (never active during gameplay).
        /// </summary>
        IdleFrameRateDrop,

        /// <summary>
        /// Resolution scale factor (0.5 - 1.0) for non-gameplay screens.
        /// </summary>
        MenuRenderScale,

        /// <summary>
        /// Resolution scale factor (0.5 - 1.0) for gameplay screens.
        /// </summary>
        GameplayRenderScale,

        /// <summary>
        /// Automatically steps down menu frame rate and (under severe heat) gameplay render scale when the OS reports thermal throttling.
        /// Never caps gameplay frame rate.
        /// </summary>
        ThermalProtection,

        /// <summary>
        /// TumThai: the look of the interface (HUD, song select listing and results screen).
        /// </summary>
        InterfaceTheme,
        ResultsScreenStyle,

        /// <summary>
        /// TumThai: osu!droid mode is picked in song select by default (touch devices only).
        /// </summary>
        DroidByDefault,

        /// <summary>
        /// TumThai: the newest <see cref="osu.Game.Overlays.FirstRunSetupOverlay.SETUP_VERSION"/> this player has seen (by finishing
        /// setup, or being told once about steps an update added).
        /// </summary>
        SetupVersionSeen,

        /// <summary>
        /// TumThai: the osu!lazer folder whose beatmaps and skins are shared (empty: the one found by itself).
        /// </summary>
        LazerShareFolder,

        /// <summary>
        /// TumThai: bring over what's new in osu!lazer at every start.
        /// </summary>
        LazerShareKeepInSync,

        /// <summary>
        /// TumThai: the newest osu!lazer beatmap set already seen (Unix ms), so only newer ones are brought over.
        /// </summary>
        LazerShareMarker,

        /// <summary>
        /// TumThai: osu!lazer skins already brought over (ids), so one deleted in TumThai isn't brought back.
        /// </summary>
        LazerShareSkinsSeen,

        CustomWebsiteUrl,
        CustomClientId,
        CustomClientSecret,
        ExternalServerEnabled,
        ExternalServerProfilesJson,
        ActiveExternalServerProfileId,

        /// <summary>
        /// TumThai: the built-in server's sign-in, kept while a private server profile is active.
        /// </summary>
        DefaultServerUsername,

        /// <summary>
        /// TumThai: the built-in server's saved token, kept while a private server profile is active.
        /// </summary>
        DefaultServerToken,

        /// <summary>
        /// TumThai (experimental): osu!(stable) players in the online list and friends, and spectating them, on a
        /// server that has them (TomYum's spectator server).
        /// </summary>
        ShowStablePlayers,

        /// <summary>
        /// TumThai: whether the active private server is a TomYum server. Off, TumThai is a plain lazer client there:
        /// no machine hashes, custom rulesets, osu!(stable) players or "Uploaded here" filter.
        /// </summary>
        ExternalServerIsTomYum,

        ShowOnlineAiGeneratedContent,
        ShowStartupWarning,
        LocalLazerIntro,
        LocalLazerPath,

        /// <summary>
        /// Whether to use the new results screen game-wide.
        /// </summary>
        UseResultsV2,

        /// <summary>
        /// Whether festivities such as christmas are applied to the game.
        /// </summary>
        FestiveTheming,
        ThrottleAudioAnalysis,
        PauseAudioDevicePolling,
        PerformanceExperimentTimestampedInput,
    }
}
