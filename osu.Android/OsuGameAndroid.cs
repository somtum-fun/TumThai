// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using Android.App;
using Android.Content.PM;
using Microsoft.Maui.Devices;
using osu.Android.Performance;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Development;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Platform;
using osu.Game;
using osu.Game.Configuration;
using osu.Game.Online;
using osu.Game.Performance;
using osu.Game.Screens;
using osu.Game.Screens.Play;
using osu.Game.Updater;
using osu.Game.Utils;
using osuTK;

namespace osu.Android
{
    public partial class OsuGameAndroid : OsuGame
    {
        [Cached]
        private readonly OsuGameActivity gameActivity;

        [Cached(typeof(IHighPerformanceSessionManager))]
        private readonly AndroidHighPerformanceSessionManager highPerformanceSessionManager = new AndroidHighPerformanceSessionManager();

        private readonly PackageInfo packageInfo;

        private Bindable<DisplayRefreshRateMode>? displayRefreshRate;
        private Bindable<bool>? androidLowLatencyAudio;

        public override Vector2 ScalingContainerTargetDrawSize => new Vector2(1024, 1024 * DrawHeight / DrawWidth);

        public OsuGameAndroid(OsuGameActivity activity)
            : base(null)
        {
            gameActivity = activity;
            TumThaiClient.Machine = new TumThaiAndroidMachine();
            TumThaiClient.GestureServices = TumThaiAndroidGestures.Enabled;
            packageInfo = Application.Context.ApplicationContext!.PackageManager!.GetPackageInfo(Application.Context.ApplicationContext.PackageName!, 0).AsNonNull();
        }

        public override string Version
        {
            get
            {
                if (!IsDeployedBuild)
                    return @"local " + (DebugUtils.IsDebugBuild ? @"debug" : @"release");

                return packageInfo.VersionName.AsNonNull();
            }
        }

        public override Version AssemblyVersion => new Version(packageInfo.VersionName.AsNonNull().Split('-').First());

        protected override void LoadComplete()
        {
            base.LoadComplete();

            UserPlayingState.BindValueChanged(state =>
            {
                updateOrientation();
                gameActivity.SetGameplayTouchProtection(state.NewValue == LocalUserPlayingState.Playing);
            }, true);

            displayRefreshRate = LocalConfig.GetBindable<DisplayRefreshRateMode>(OsuSetting.DisplayRefreshRate);
            displayRefreshRate.BindValueChanged(v =>
            {
                float resolvedHz = gameActivity.ApplyDisplayRefreshRate((int)v.NewValue);
                highPerformanceSessionManager.UpdateDisplayRefreshRate(resolvedHz);
            }, true);

            androidLowLatencyAudio = LocalConfig.GetBindable<bool>(OsuSetting.AndroidLowLatencyAudio);
            androidLowLatencyAudio.BindValueChanged(v =>
            {
                applyAndroidAudioMode(v.NewValue);
            }, true);

            Audio.OnNewDevice += onAudioDeviceChanged;
            Scheduler.AddDelayed(() => onAudioDeviceChanged(string.Empty), 750);

            AndroidAudioOptimizer.RegisterRouteMonitor(gameActivity, Host?.AudioThread, () =>
            {
                bool wantLowLatency = androidLowLatencyAudio?.Value ?? true;
                bool bt = AndroidAudioOptimizer.IsBluetoothOutputActive(gameActivity);
                Audio.SetAndroidLowLatencyAudio(wantLowLatency && !bt, AndroidAudioOptimizer.GetHardwareSampleRate(gameActivity));
                return wantLowLatency;
            });
        }

        private void onAudioDeviceChanged(string _)
        {
            applyAndroidAudioMode(androidLowLatencyAudio?.Value ?? true);
        }

        private void applyAndroidAudioMode(bool wantLowLatency)
        {
            bool bt = AndroidAudioOptimizer.IsBluetoothOutputActive(gameActivity);
            bool useOboe = wantLowLatency && !bt;
            Audio.SetAndroidLowLatencyAudio(useOboe, AndroidAudioOptimizer.GetHardwareSampleRate(gameActivity));

            // Keep BASS configured for fallback / Bluetooth mode (skip BASS reinit when Oboe is active).
            if (!useOboe)
                AndroidAudioOptimizer.ScheduleApplyOnAudioThread(gameActivity, Host?.AudioThread, false);
        }

        protected override void Update()
        {
            base.Update();
            highPerformanceSessionManager.ReportFrameIfNeeded();
        }

        protected override void ScreenChanged(IOsuScreen? current, IOsuScreen? newScreen)
        {
            base.ScreenChanged(current, newScreen);

            if (newScreen != null)
                updateOrientation();
        }

        private void updateOrientation()
        {
            if (ScreenStack.CurrentScreen is not IOsuScreen currentScreen)
                return;

            var orientation = MobileUtils.GetOrientation(this, currentScreen, gameActivity.IsTablet);

            switch (orientation)
            {
                case MobileUtils.Orientation.Locked:
                    gameActivity.RequestedOrientation = ScreenOrientation.Locked;
                    break;

                case MobileUtils.Orientation.Portrait:
                    gameActivity.RequestedOrientation = ScreenOrientation.Portrait;
                    break;

                case MobileUtils.Orientation.Default:
                    gameActivity.RequestedOrientation = gameActivity.DefaultOrientation;
                    break;
            }
        }

        public override void SetHost(GameHost host)
        {
            base.SetHost(host);
            host.Window.CursorState |= CursorState.Hidden;
            highPerformanceSessionManager.AttachHost(host);
        }

        internal void OnActivityPaused() => highPerformanceSessionManager.OnActivityPaused();

        internal void OnActivityResumed() => highPerformanceSessionManager.OnActivityResumed();

        // TumThai: Android's host can't exit (GameHost.CanExit is false), so Exit() at the end of the goodbye did nothing and
        // left a black screen; Exit and the "restart now" of settings (theme, server, renderer) close the app here instead.
        public override bool RestartAppWhenExited()
        {
            RestartOnExitAction = () => { };
            return true;
        }

        protected override void OnLastScreenExited()
        {
            // Nothing is disposed on the way out, so what would be saved then is saved now (realm writes are already on disk).
            LocalConfig.Save();
            frameworkConfig?.Save();
            gameActivity.CloseApp(RestartOnExitAction != null);
        }

        [Resolved]
        private FrameworkConfigManager? frameworkConfig { get; set; }

        protected override UpdateManager CreateUpdateManager() => new MobileUpdateNotifier();

        protected override BatteryInfo CreateBatteryInfo() => new AndroidBatteryInfo();

        protected override void Dispose(bool isDisposing)
        {
            if (IsLoaded)
                Audio.OnNewDevice -= onAudioDeviceChanged;

            base.Dispose(isDisposing);
            highPerformanceSessionManager.Dispose();
        }

        private class AndroidBatteryInfo : BatteryInfo
        {
            public override double? ChargeLevel => Battery.ChargeLevel;

            public override bool OnBattery => Battery.PowerSource == BatteryPowerSource.Battery;
        }
    }
}
