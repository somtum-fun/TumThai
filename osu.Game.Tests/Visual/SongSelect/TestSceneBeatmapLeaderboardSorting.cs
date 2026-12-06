// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Cursor;
using osu.Game.Online;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;
using osu.Game.Users;

namespace osu.Game.Tests.Visual.SongSelect
{
    public partial class TestSceneBeatmapLeaderboardSorting : SongSelectComponentsTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);

        private BeatmapDetailsArea beatmapDetailsArea = null!;
        private ScoreManager scoreManager = null!;
        private RulesetStore rulesetStore = null!;
        private BeatmapManager beatmapManager = null!;
        private OsuContextMenuContainer contentContainer = null!;
        private DialogOverlay dialogOverlay = null!;

        private LeaderboardManager leaderboardManager = null!;
        private SomtumCustomRulesets customRulesets = null!;

        private readonly IBindable<Screens.Select.SongSelect.BeatmapSetLookupResult?> onlineLookupResult = new Bindable<Screens.Select.SongSelect.BeatmapSetLookupResult?>();

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

            dependencies.Cache(rulesetStore = new RealmRulesetStore(Realm));
            dependencies.Cache(beatmapManager = new BeatmapManager(LocalStorage, Realm, null, dependencies.Get<AudioManager>(), Resources, dependencies.Get<GameHost>(), Beatmap.Default));
            dependencies.Cache(scoreManager = new ScoreManager(rulesetStore, () => beatmapManager, LocalStorage, Realm, API));
            dependencies.Cache(leaderboardManager = new LeaderboardManager());
            dependencies.Cache(customRulesets = new SomtumCustomRulesets());
            dependencies.CacheAs(onlineLookupResult);

            Dependencies.Cache(Realm);

            return dependencies;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            LoadComponent(dialogOverlay = new DialogOverlay
            {
                Depth = -1
            });

            LoadComponent(leaderboardManager);

            Child = contentContainer = new OsuContextMenuContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 500,
                Shear = OsuGame.SHEAR,
                Children = new Drawable[]
                {
                    dialogOverlay,
                }
            };
        }

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            if (beatmapDetailsArea.IsNotNull())
                contentContainer.Remove(beatmapDetailsArea, false);

            contentContainer.Add(beatmapDetailsArea = new BeatmapDetailsArea
            {
                Origin = Anchor.Centre,
                Anchor = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Left = 50 },
                State = { Value = Visibility.Visible },
            });
        });

        [SetUpSteps]
        public override void SetUpSteps()
        {
            base.SetUpSteps();
        }

        [Test]
        public void TestLocalScoresSorting()
        {
            BeatmapInfo beatmapInfo = null!;

            AddStep(@"Set beatmap", () =>
            {
                beatmapManager.Import(TestResources.GetQuickTestBeatmapForImport()).WaitSafely();
                beatmapInfo = beatmapManager.GetAllUsableBeatmapSets().First().Beatmaps.First();

                Beatmap.Value = beatmapManager.GetWorkingBeatmap(beatmapInfo);
            });

            AddStep(@"Import random scores", () =>
            {
                for (int i = 0; i < 10; ++i)
                    importRandomScore(beatmapInfo);
            });

            AddStep("Clear all scores", () => scoreManager.Delete());
        }

        [Test]
        public void TestCustomRulesetPpSortOptionsAndStableDropdownSync()
        {
            var customRulesetInfo = new TestCustomSortRuleset().RulesetInfo;
            customRulesetInfo.Available = true;

            AddStep("select global scope", () =>
            {
                var scope = beatmapDetailsArea.ChildrenOfType<ShearedDropdown<BeatmapLeaderboardScope>>().Single();
                scope.Current.Value = BeatmapLeaderboardScope.Global;
            });

            AddStep("populate pp-ranked custom ruleset", () => customRulesets.LoadRulesetsForTest(new[]
            {
                new APISomtumCustomRuleset
                {
                    ID = 15,
                    Slug = @"testcustom",
                    Assembly = typeof(TestCustomSortRuleset).Assembly.GetName().Name!,
                    Ranking = @"pp",
                },
            }));

            AddStep("select custom ruleset", () => Ruleset.Value = customRulesetInfo);

            AddAssert("both dropdowns expose PP and Score", () =>
            {
                var sheared = beatmapDetailsArea.ChildrenOfType<ShearedDropdown<LeaderboardSortMode>>().Single();
                var stable = beatmapDetailsArea.ChildrenOfType<OsuDropdown<LeaderboardSortMode>>().Single();
                return Ruleset.Value.ShortName == customRulesetInfo.ShortName
                       && sheared.Items.SequenceEqual(new[] { LeaderboardSortMode.PerformancePoints, LeaderboardSortMode.Score })
                       && stable.Items.SequenceEqual(new[] { LeaderboardSortMode.PerformancePoints, LeaderboardSortMode.Score });
            });

            AddStep("switch custom ruleset metadata to score-ranked", () => customRulesets.LoadRulesetsForTest(new[]
            {
                new APISomtumCustomRuleset
                {
                    ID = 15,
                    Slug = @"testcustom",
                    Assembly = typeof(TestCustomSortRuleset).Assembly.GetName().Name!,
                    Ranking = @"score",
                },
            }));

            AddUntilStep("both dropdowns expose Score only", () =>
            {
                var sheared = beatmapDetailsArea.ChildrenOfType<ShearedDropdown<LeaderboardSortMode>>().Single();
                var stable = beatmapDetailsArea.ChildrenOfType<OsuDropdown<LeaderboardSortMode>>().Single();
                return sheared.Items.SequenceEqual(new[] { LeaderboardSortMode.Score })
                       && stable.Items.SequenceEqual(new[] { LeaderboardSortMode.Score });
            });

            AddStep("restore osu! ruleset", () => Ruleset.Value = new OsuRuleset().RulesetInfo);
        }

        private class TestCustomSortRuleset : Ruleset
        {
            public override string ShortName => @"testcustomsort";
            public override string Description => @"testcustomsort";

            public override IEnumerable<Mod> GetModsFor(ModType type) => Array.Empty<Mod>();
            public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null) => null!;
            public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) => null!;
            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => null!;
        }

        private void importRandomScore(BeatmapInfo beatmapInfo)
        {
            scoreManager.Import(new ScoreInfo
            {
                Rank = ScoreRank.XH,
                Accuracy = RNG.NextDouble(0, 1),
                MaxCombo = RNG.Next(0, 1500),
                TotalScore = RNG.Next(500000, 1200000),
                Date = DateTime.Now.AddMinutes(RNG.Next(0, 1000) * -1),
                Statistics = new Dictionary<HitResult, int>
                {
                    { HitResult.Miss, RNG.Next(0, 25) },
                },
                Ruleset = new OsuRuleset().RulesetInfo,
                BeatmapInfo = beatmapInfo,
                BeatmapHash = beatmapInfo.Hash,
                User = new APIUser
                {
                    Id = 2,
                    Username = @"peppy",
                    CountryCode = CountryCode.JP,
                },
            });
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (rulesetStore.IsNotNull())
                rulesetStore.Dispose();
        }
    }
}
