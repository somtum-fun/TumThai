// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using osu.Framework.Testing;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Tests.Resources;
using SixLabors.ImageSharp;

namespace osu.Game.Tests.Visual.Ranking
{
    /// <summary>
    /// TumThai: screenshots of the V2 results screen right after a play (intro, grade, results). Run in the visual test
    /// browser with HARNESS_V2_OUT (where the PNGs go); exits when done with HARNESS_EXIT=1. Does nothing without it.
    /// </summary>
    [Explicit("Screenshot harness: needs a window and HARNESS_V2_OUT.")]
    public partial class TestSceneV2ResultsShots : OsuTestScene
    {
        [Resolved]
        private osu.Framework.Audio.AudioManager audio { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        private System.Threading.Tasks.Task<Image<SixLabors.ImageSharp.PixelFormats.Rgba32>>? pending;
        private double shownAt;

        public TestSceneV2ResultsShots()
        {
            string? outDir = Environment.GetEnvironmentVariable("HARNESS_V2_OUT");
            if (string.IsNullOrEmpty(outDir))
                return;

            Directory.CreateDirectory(outDir);

            // HARNESS_V2_STYLE: the layout (default V2).
            AddStep("use V2 results", () => config.SetValue(OsuSetting.ResultsScreenStyle,
                Enum.TryParse(Environment.GetEnvironmentVariable("HARNESS_V2_STYLE"), out ResultsScreenStyle style) ? style : ResultsScreenStyle.V2));
            // HARNESS_V2_WARMUP=1: show the results once first and clear them, so the shown run doesn't hitch on the
            // first-time loading (fonts, textures, shaders) and its sounds line up with the picture in a recording.
            if (Environment.GetEnvironmentVariable("HARNESS_V2_WARMUP") == "1")
            {
                AddStep("warm up", showResults);
                AddWaitStep("warm", 1);
                AddUntilStep("warmed", () => Time.Current - shownAt >= 3500);
                AddStep("clear", () => Child = new Container());
                AddUntilStep("pause", () => Time.Current - shownAt >= 6000);
            }

            // HARNESS_V2_MARKER=1: a white flash and a click together right before the shown run, so a recording's audio
            // offset (recorder and the game's own output) can be measured from it and undone.
            if (Environment.GetEnvironmentVariable("HARNESS_V2_MARKER") == "1")
            {
                AddStep("marker", () =>
                {
                    Child = new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.Both, Colour = osuTK.Graphics.Color4.White };
                    audio.Samples.Get(@"Gameplay/normal-hitnormal")?.Play();
                });
                AddWaitStep("marker shown", 3);
                AddStep("marker off", () => Child = new Container());
                AddWaitStep("after marker", 5);
            }

            // HARNESS_V2_CLASSIC=1: the score display setting on Classic.
            if (Environment.GetEnvironmentVariable("HARNESS_V2_CLASSIC") == "1")
                AddStep("classic scoring", () => config.SetValue(OsuSetting.ScoreDisplayMode, osu.Game.Rulesets.Scoring.ScoringMode.Classic));

            AddStep("show results", showResults);

            void showResults()
            {
                var score = TestResources.CreateTestScoreInfo();
                // HARNESS_V2_RANK: the grade to show (default SS).
                score.Rank = Enum.TryParse(Environment.GetEnvironmentVariable("HARNESS_V2_RANK"), out ScoreRank rank) ? rank : ScoreRank.X;
                score.Accuracy = score.Rank >= ScoreRank.X ? 1 : 0.95;
                score.MaxCombo = score.GetMaximumAchievableCombo();
                score.Statistics[HitResult.Miss] = 0;
                // HARNESS_V2_STARS / HARNESS_V2_DIFFICULTY / HARNESS_V2_MAPPER: the map's star rating, difficulty and mapper name.
                score.BeatmapInfo!.StarRating = double.TryParse(Environment.GetEnvironmentVariable("HARNESS_V2_STARS"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double stars) ? stars : 6.93;
                if (Environment.GetEnvironmentVariable("HARNESS_V2_DIFFICULTY") is { Length: > 0 } difficulty)
                    score.BeatmapInfo.DifficultyName = difficulty;
                if (Environment.GetEnvironmentVariable("HARNESS_V2_MAPPER") is { Length: > 0 } mapper)
                    score.BeatmapInfo.Metadata.Author.Username = mapper;
                // HARNESS_V2_DT=1: the play had DoubleTime. HARNESS_V2_NO_MAX=1: no maximum statistics (as an online score).
                if (Environment.GetEnvironmentVariable("HARNESS_V2_DT") == "1")
                    score.Mods = score.Mods.Append(new osu.Game.Rulesets.Osu.Mods.OsuModDoubleTime()).ToArray();
                if (Environment.GetEnvironmentVariable("HARNESS_V2_NO_MAX") == "1")
                    score.MaximumStatistics = new System.Collections.Generic.Dictionary<HitResult, int>();
                // hit events for the graphs (as after a play)
                score.HitEvents = TestSceneHitEventTimingDistributionGraph.CreateDistributedHitEvents(0, 35).ToList();
                Child = new ResultsHost(new ShotResultsScreen(score));
                shownAt = Time.Current;
            }

            // HARNESS_V2_TIMES: when to shoot, in ms after the results show (default 900,1900,4500).
            string times = Environment.GetEnvironmentVariable("HARNESS_V2_TIMES") ?? "900,1900,4500";
            int n = 0;
            foreach (string t in times.Split(','))
                shot(outDir, $"{++n}-at-{t.Trim()}ms", double.Parse(t.Trim(), System.Globalization.CultureInfo.InvariantCulture));

            // HARNESS_V2_RANKING=1: then open the ranking table (the footer's Ranking button) and shoot it.
            if (Environment.GetEnvironmentVariable("HARNESS_V2_RANKING") == "1")
            {
                AddStep("open ranking", () =>
                {
                    try { this.ChildrenOfType<V2ResultsFooter>().First().RankingButton.TriggerClick(); }
                    catch (Exception e) { Console.WriteLine("HARNESS ranking failed: " + e); throw; }
                });
                AddWaitStep("settle", 10);
                shot(outDir, "ranking", 0);
            }

            // HARNESS_V2_DETAILS=1: then open More Info and shoot it.
            if (Environment.GetEnvironmentVariable("HARNESS_V2_DETAILS") == "1")
            {
                AddStep("open more info", () => this.ChildrenOfType<V2ResultsFooter>().First().DetailsButton.TriggerClick());
                AddWaitStep("settle", 15);
                shot(outDir, "details", 0);
            }

            if (Environment.GetEnvironmentVariable("HARNESS_EXIT") == "1")
                AddStep("exit", () => host.Exit());
        }

        private void shot(string outDir, string name, double at)
        {
            AddUntilStep($"wait for {name}", () => Time.Current - shownAt >= at);
            AddStep($"shot {name}", () => pending = host.TakeScreenshotAsync());
            AddUntilStep("saved", () =>
            {
                if (pending?.IsCompleted != true)
                    return false;

                pending.GetResultSafely().SaveAsPng(Path.Combine(outDir, $"{name}.png"));
                pending = null;
                return true;
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // The test browser stops after the first step unless "Run all steps" is ticked: run them all here.
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HARNESS_V2_OUT")))
                Scheduler.AddDelayed(() => RunAllSteps(), 2000);
        }

        private partial class ResultsHost : Container
        {
            // A player having been there is what makes the results flair (and the V2 intro) play.
            [Cached(typeof(Player))]
            public readonly Player Player = new TestPlayer();

            public ResultsHost(ResultsScreen screen)
            {
                RelativeSizeAxes = Axes.Both;
                OsuScreenStack stack;
                InternalChild = stack = new OsuScreenStack { RelativeSizeAxes = Axes.Both };
                stack.Push(screen);
            }
        }

        private partial class ShotResultsScreen : SoloResultsScreen
        {
            public ShotResultsScreen(ScoreInfo score)
                : base(score)
            {
                AllowRetry = true;
                IsLocalPlay = true;
            }

            // a leaderboard to show: 20 others around this play
            protected override System.Threading.Tasks.Task<ScoreInfo[]> FetchScores()
            {
                var scores = new ScoreInfo[20];
                string[] names = { "ilise", "helise", "felice", "elise", "denise", "clorrise", "beatrice", "alice", "flyte", "peppy" };

                for (int i = 0; i < scores.Length; i++)
                {
                    var s = TestResources.CreateTestScoreInfo();
                    s.User = new osu.Game.Online.API.Requests.Responses.APIUser { Id = 100 + i, Username = names[i % names.Length], CountryCode = osu.Game.Users.CountryCode.TH };
                    s.TotalScore = Score!.TotalScore + (10 - i) * 1000;
                    s.Position = 568 + i;
                    scores[i] = s;
                }

                return System.Threading.Tasks.Task.FromResult(scores);
            }
        }
    }
}
