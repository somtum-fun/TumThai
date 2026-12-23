// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.ComponentModel;
using System.IO;
using osu.Framework;

namespace osu.Game.Configuration
{
    public enum PerformancePreset
    {
        [Description("High")]
        High = 0,

        [Description("Balanced")]
        Balanced = 1,

        [Description("Battery")]
        Battery = 2,

        [Description("Potato")]
        Potato = 3,

        [Description("Extreme Potato")]
        ExtremePotato = 4,

        [Description("Custom")]
        Custom = 5,
    }

    public readonly record struct PerformancePresetProfile(
        MenuFrameRateMode MenuFrameRate,
        bool IdleFrameRateDrop,
        float MenuRenderScale,
        float GameplayRenderScale,
        bool PotatoMode,
        bool UltraPotatoMode);

    public static class PerformancePresetHelper
    {
        private static readonly string[] software_gpu_markers =
        {
            "llvmpipe",
            "softpipe",
            "lavapipe",
            "swiftshader",
            "microsoft basic render",
        };

        private static readonly string[] extreme_potato_gpu_markers =
        {
            "hd graphics 2000",
            "hd graphics 3000",
            "snb gt",
            "ironlake",
            "gma ",
        };

        private static readonly string[] potato_gpu_markers =
        {
            "hd graphics 2500",
            "hd graphics 4000",
            "hd graphics 4200",
            "hd graphics 4400",
            "hd graphics 4600",
            "ivb gt",
            "mali-t",
            "mali-g5",
            "adreno (tm) 5",
            "adreno (tm) 61",
            "powervr",
        };

        public static PerformancePresetProfile GetProfile(PerformancePreset preset) => preset switch
        {
            PerformancePreset.High => new PerformancePresetProfile(MenuFrameRateMode.SameAsGameplay, false, 1.0f, 1.0f, false, false),
            PerformancePreset.Balanced => new PerformancePresetProfile(MenuFrameRateMode.Hz60, true, 1.0f, 1.0f, false, false),
            PerformancePreset.Battery => new PerformancePresetProfile(MenuFrameRateMode.Hz60, true, 0.85f, 0.90f, false, false),
            PerformancePreset.Potato => new PerformancePresetProfile(MenuFrameRateMode.Hz60, true, 0.80f, 0.85f, true, false),
            PerformancePreset.ExtremePotato => new PerformancePresetProfile(MenuFrameRateMode.Hz30, true, 0.70f, 0.75f, true, true),
            _ => new PerformancePresetProfile(MenuFrameRateMode.SameAsGameplay, true, 1.0f, 1.0f, false, false),
        };

        public static (PerformancePreset Preset, string Reason) RecommendForCurrentDevice(string? gpuAdapter = null)
        {
            if (!string.IsNullOrWhiteSpace(gpuAdapter))
            {
                string trimmedGpu = gpuAdapter.Trim();

                foreach (string marker in software_gpu_markers)
                {
                    if (trimmedGpu.Contains(marker, StringComparison.OrdinalIgnoreCase))
                        return (PerformancePreset.ExtremePotato, $"software renderer: {trimmedGpu}");
                }

                foreach (string marker in extreme_potato_gpu_markers)
                {
                    if (trimmedGpu.Contains(marker, StringComparison.OrdinalIgnoreCase))
                        return (PerformancePreset.ExtremePotato, $"legacy iGPU: {trimmedGpu}");
                }

                foreach (string marker in potato_gpu_markers)
                {
                    if (trimmedGpu.Contains(marker, StringComparison.OrdinalIgnoreCase))
                        return (PerformancePreset.Potato, $"older iGPU: {trimmedGpu}");
                }
            }

            long totalRamBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            double ramGb = totalRamBytes > 0 ? totalRamBytes / (1024.0 * 1024 * 1024) : 8.0;
            int cores = Environment.ProcessorCount;

            if (ramGb < 3.5 || cores <= 2)
                return (PerformancePreset.ExtremePotato, $"low memory/CPU: {ramGb:0.#} GB RAM, {cores} cores");

            if (ramGb < 5.5 || cores <= 4)
                return (PerformancePreset.Potato, $"modest hardware: {ramGb:0.#} GB RAM, {cores} cores");

            if (RuntimeInfo.OS == RuntimeInfo.Platform.Android || RuntimeInfo.OS == RuntimeInfo.Platform.iOS)
                return (PerformancePreset.Balanced, "mobile device: 60 Hz menus, full-rate gameplay");

            return (PerformancePreset.High, $"desktop, {ramGb:0.#} GB RAM, {cores} cores");
        }

        /// <summary>
        /// Detects whether the game is running under XFCE's <c>xfwm4</c> X11 compositor with compositing enabled.
        /// Unlike KWin/Mutter/picom, <c>xfwm4</c> ignores <c>_NET_WM_BYPASS_COMPOSITOR</c>, adding an extra full-screen blit per frame.
        /// </summary>
        public static string? DetectLinuxX11XfceCompositorWarning()
        {
            if (RuntimeInfo.OS != RuntimeInfo.Platform.Linux)
                return null;

            string? wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
            string? x11 = Environment.GetEnvironmentVariable("DISPLAY");
            if (!string.IsNullOrEmpty(wayland) || string.IsNullOrEmpty(x11))
                return null;

            string desktop = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? string.Empty)
                             + ":"
                             + (Environment.GetEnvironmentVariable("DESKTOP_SESSION") ?? string.Empty);

            if (!desktop.Contains("xfce", StringComparison.OrdinalIgnoreCase))
                return null;

            try
            {
                string configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
                                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
                string xfwmXmlPath = Path.Combine(configHome, "xfce4", "xfconf", "xfce-perchannel-xml", "xfwm4.xml");

                if (File.Exists(xfwmXmlPath))
                {
                    string xml = File.ReadAllText(xfwmXmlPath);
                    int idx = xml.IndexOf("name=\"use_compositing\"", StringComparison.Ordinal);
                    if (idx >= 0)
                    {
                        int lineEnd = xml.IndexOf('>', idx);
                        if (lineEnd > idx)
                        {
                            ReadOnlySpan<char> tag = xml.AsSpan(idx, lineEnd - idx);
                            if (tag.Contains("value=\"false\"", StringComparison.OrdinalIgnoreCase))
                                return null;
                        }
                    }
                }
            }
            catch
            {
            }

            return "XFCE's xfwm4 X11 compositor is active and ignores compositor bypass, which can lower FPS by 20-45%. "
                   + "Disable it in Window Manager Tweaks -> Compositor (or run: xfconf-query -c xfwm4 -p /general/use_compositing -s false).";
        }
    }
}
