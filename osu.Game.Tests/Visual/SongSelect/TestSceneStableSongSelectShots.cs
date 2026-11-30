// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.Select.Filter;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Tests.Visual.SongSelect
{
    /// <summary>
    /// TumThai!Next: screenshots song select's rows (no grouping: the standalone difficulty rows) with the osu!stable theme
    /// and a skin. Run in the visual test browser with HARNESS_SKIN (an .osk) and HARNESS_OUT; HARNESS_UISCALE as the
    /// phone's UI scale; exits when done with HARNESS_EXIT=1. Does nothing without HARNESS_SKIN.
    /// </summary>
    [Explicit("Screenshot harness: needs a window and HARNESS_SKIN.")]
    public partial class TestSceneStableSongSelectShots : SongSelectTestScene
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        private System.Threading.Tasks.Task<Live<SkinInfo>?>? importing;
        private System.Threading.Tasks.Task<Image<SixLabors.ImageSharp.PixelFormats.Rgba32>>? pending;

        [Test]
        public void TestShots()
        {
            string? osk = Environment.GetEnvironmentVariable("HARNESS_SKIN");
            string outDir = Environment.GetEnvironmentVariable("HARNESS_OUT") ?? Path.GetTempPath();

            if (string.IsNullOrEmpty(osk) || !File.Exists(osk))
                return;

            AddStep("stable theme", () => Config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable));

            if (float.TryParse(Environment.GetEnvironmentVariable("HARNESS_UISCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                    out float uiScale))
                AddStep($"ui scale {uiScale}", () => Config.SetValue(OsuSetting.UIScale, uiScale));

            AddStep("import skin", () => importing = skins.Import(new ImportTask(osk)));
            AddUntilStep("skin", () =>
            {
                if (importing?.IsCompleted != true)
                    return false;

                var imported = importing.GetResultSafely();
                if (imported != null)
                    skins.CurrentSkinInfo.Value = imported;
                return true;
            });

            AddStep("import maps", () =>
            {
                for (int i = 0; i < 6; i++)
                    Beatmaps.Import(TestResources.CreateTestBeatmapSetInfo(2, new[] { new OsuRuleset().RulesetInfo }));
            });

            SortAndGroupBy(SortMode.Title, GroupMode.None);
            LoadSongSelect();

            // an S on two of the rows, as on the phone
            AddStep("import ranks", () =>
            {
                foreach (var beatmapInfo in Beatmaps.GetAllUsableBeatmapSets().SelectMany(s => s.Beatmaps).Take(3).Where((_, i) => i != 1))
                {
                    ScoreManager.Import(new ScoreInfo
                    {
                        Hash = Guid.NewGuid().ToString(),
                        BeatmapHash = beatmapInfo.Hash,
                        BeatmapInfo = beatmapInfo,
                        Ruleset = new OsuRuleset().RulesetInfo,
                        User = API.LocalUser.Value,
                        Rank = ScoreRank.S,
                        TotalScore = 900000,
                        Accuracy = 0.97,
                    });
                }
            });
            AddWaitStep("settle", 40);
            shot(Path.Combine(outDir, "songselect.png"));

            if (Environment.GetEnvironmentVariable("HARNESS_EXIT") == "1")
                AddStep("exit", () => host.Exit());
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // The test browser stops after the first step unless "Run all steps" is ticked: run them all here.
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HARNESS_SKIN")))
                Scheduler.AddDelayed(() => RunAllSteps(), 2000);
        }

        private void shot(string path)
        {
            AddStep($"shot {Path.GetFileName(path)}", () => pending = host.TakeScreenshotAsync());
            AddUntilStep("saved", () =>
            {
                if (pending?.IsCompleted != true)
                    return false;

                var image = pending.GetResultSafely();
                var quad = Stack.ScreenSpaceDrawQuad.AABBFloat;
                var crop = new Rectangle((int)quad.X, (int)quad.Y, (int)quad.Width, (int)quad.Height);
                crop.Intersect(new Rectangle(0, 0, image.Width, image.Height));
                image.Mutate(i => i.Crop(crop));
                image.SaveAsPng(path);
                image.Dispose();
                pending = null;
                return true;
            });
        }
    }
}
