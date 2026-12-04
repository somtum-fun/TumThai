// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.ComponentModel;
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
        public static PerformancePresetProfile GetProfile(PerformancePreset preset) => preset switch
        {
            PerformancePreset.High => new PerformancePresetProfile(MenuFrameRateMode.SameAsGameplay, false, 1.0f, 1.0f, false, false),
            PerformancePreset.Balanced => new PerformancePresetProfile(MenuFrameRateMode.Hz60, true, 1.0f, 1.0f, false, false),
            PerformancePreset.Battery => new PerformancePresetProfile(MenuFrameRateMode.Hz60, true, 0.85f, 0.90f, false, false),
            PerformancePreset.Potato => new PerformancePresetProfile(MenuFrameRateMode.Hz60, true, 0.80f, 0.85f, true, false),
            PerformancePreset.ExtremePotato => new PerformancePresetProfile(MenuFrameRateMode.Hz30, true, 0.70f, 0.75f, true, true),
            _ => new PerformancePresetProfile(MenuFrameRateMode.SameAsGameplay, true, 1.0f, 1.0f, false, false),
        };

        public static (PerformancePreset Preset, string Reason) RecommendForCurrentDevice()
        {
            long totalRamBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            double ramGb = totalRamBytes > 0 ? totalRamBytes / (1024.0 * 1024 * 1024) : 8.0;
            int cores = Environment.ProcessorCount;

            if (ramGb < 3.5 || cores <= 2)
                return (PerformancePreset.ExtremePotato, $"low memory/CPU ({ramGb:0.#} GB RAM, {cores} cores)");

            if (ramGb < 5.5 || cores <= 4)
                return (PerformancePreset.Potato, $"modest hardware ({ramGb:0.#} GB RAM, {cores} cores)");

            if (RuntimeInfo.OS == RuntimeInfo.Platform.Android || RuntimeInfo.OS == RuntimeInfo.Platform.iOS)
                return (PerformancePreset.Balanced, "mobile device (60 Hz menus, full-rate gameplay)");

            return (PerformancePreset.High, $"desktop ({ramGb:0.#} GB RAM, {cores} cores)");
        }
    }
}
