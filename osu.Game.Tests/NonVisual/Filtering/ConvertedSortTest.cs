// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Carousel;
using osu.Game.Rulesets;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.Tests.NonVisual.Filtering
{
    [TestFixture]
    public class ConvertedSortTest
    {
        [TestCase(50)]
        [TestCase(50000)]
        public async Task SortedAndGrouped(int count)
        {
            var original = new RulesetInfo { ShortName = "osu", OnlineID = 0 };
            var mode = new RulesetInfo { ShortName = "touhosu", OnlineID = 20 };
            var ratings = new Dictionary<Guid, double>();
            var criteria = new FilterCriteria { Ruleset = mode, ConvertedRatings = ratings, Sort = SortMode.Difficulty, Group = GroupMode.Difficulty };
            var items = new List<CarouselItem>();
            var metadata = new BeatmapMetadata { Artist = "A", Title = "B" };
            for (int i = 0; i < count / 5; i++)
            {
                var set = new BeatmapSetInfo { ID = Guid.NewGuid() };
                for (int j = 0; j < 5; j++)
                {
                    var map = new BeatmapInfo { ID = Guid.NewGuid(), BeatmapSet = set, Ruleset = original, Metadata = metadata, StarRating = j, Length = i + j };
                    set.Beatmaps.Add(map);
                    if (j > 0)
                        ratings.Add(map.ID, 12 - j);

                    items.Add(new CarouselItem(map));
                }
            }

            var sort = new BeatmapCarouselFilterSorting(() => criteria);
            var timer = Stopwatch.StartNew();
            var sorted = await sort.Run(items, CancellationToken.None);
            TestContext.Out.WriteLine($"{count} difficulty sort {timer.ElapsedMilliseconds} ms");
            Assert.That(sorted.Select(i => criteria.Rating((BeatmapInfo)i.Model)).SequenceEqual(sorted.Select(i => criteria.Rating((BeatmapInfo)i.Model)).Order()), Is.True);
            var groups = new BeatmapCarouselFilterGrouping
            {
                GetCriteria = () => criteria,
                GetCollections = () => new(),
                GetFavouriteBeatmapSets = () => new(),
                GetLocalUserTopRanks = _ => throw new InvalidOperationException()
            };
            timer.Restart();
            await groups.Run(sorted, CancellationToken.None);
            TestContext.Out.WriteLine($"{count} difficulty group {timer.ElapsedMilliseconds} ms");
            Assert.That(groups.GroupItems.Count, Is.EqualTo(5));
            criteria.Group = GroupMode.None;
            criteria.Sort = SortMode.Length;
            timer.Restart();
            sorted = await sort.Run(items, CancellationToken.None);
            TestContext.Out.WriteLine($"{count} length sort {timer.ElapsedMilliseconds} ms");
            Assert.That(sorted.Count, Is.EqualTo(count));
        }
    }
}
