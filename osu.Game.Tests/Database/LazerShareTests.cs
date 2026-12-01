// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Database.LazerShare;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Models;
using osu.Game.Rulesets;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using Realms;

namespace osu.Game.Tests.Database
{
    /// <summary>
    /// TumThai: sharing osu!lazer's beatmaps, skins and collections (<see cref="LazerShareManager"/>), against a real lazer-style
    /// folder (its own database and file store) made in the test.
    /// </summary>
    [TestFixture]
    public class LazerShareTests : RealmTest
    {
        [Test]
        public void TestCopiesBeatmapsSkinsAndCollections()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var install = createLazer(storage, withSkinAndCollection: true);
                    var manager = new LazerShareManager(realm, storage, new OsuConfigManager(storage), null);

                    var plan = manager.Inspect(install);
                    Assert.That(plan.BeatmapSets, Is.EqualTo(1));
                    Assert.That(plan.Skins, Is.EqualTo(1));
                    Assert.That(plan.Collections, Is.EqualTo(1));

                    var result = manager.Sync(install);

                    Assert.That(result.BeatmapSets, Is.EqualTo(1));
                    Assert.That(result.Skins, Is.EqualTo(1));
                    Assert.That(result.Collections, Is.EqualTo(1));
                    Assert.That(result.MissingFiles, Is.Zero);

                    realm.Run(r =>
                    {
                        var set = r.All<BeatmapSetInfo>().Single(s => !s.Protected);

                        Assert.That(set.Beatmaps, Has.Count.GreaterThan(0));
                        Assert.That(set.Files, Has.Count.GreaterThan(0));
                        Assert.That(set.Status, Is.EqualTo(BeatmapOnlineStatus.None), "ranked status comes from somtum.fun, not lazer");
                        Assert.That(set.Beatmaps.All(b => b.Status == BeatmapOnlineStatus.None && b.LastOnlineUpdate == null));
                        Assert.That(set.Beatmaps.All(b => b.Ruleset.IsManaged && b.Metadata.Title.Length > 0));

                        var fileStore = storage.GetStorageForDirectory(@"files");
                        Assert.That(set.Files.All(f => fileStore.Exists(f.File.GetStoragePath())), "every file is in TumThai's own store");

                        var skin = r.All<SkinInfo>().Single(s => s.Name == "Lazer skin");
                        Assert.That(skin.Files.All(f => fileStore.Exists(f.File.GetStoragePath())));

                        Assert.That(r.All<BeatmapCollection>().Single().Name, Is.EqualTo("Lazer favourites"));
                    });
                }
            });
        }

        [Test]
        public void TestFilesAreHardLinkedWhenPossible()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var install = createLazer(storage);
                    var manager = new LazerShareManager(realm, storage, new OsuConfigManager(storage), null);

                    var plan = manager.Inspect(install);
                    var result = manager.Sync(install);

                    if (!plan.HardLinksAvailable)
                        Assert.Ignore("this file system can't hard-link");

                    Assert.That(plan.SpaceNeeded, Is.Zero, "hard links take no extra space");
                    Assert.That(result.LinkedFiles, Is.GreaterThan(0));
                    Assert.That(result.CopiedFiles, Is.Zero);

                    realm.Run(r =>
                    {
                        var fileStore = storage.GetStorageForDirectory(@"files");
                        var file = r.All<BeatmapSetInfo>().Single(s => !s.Protected).Files.First().File;
                        Assert.That(HardLinkHelper.GetFileLinkCount(fileStore.GetFullPath(file.GetStoragePath())), Is.EqualTo(2));
                    });
                }
            });
        }

        [Test]
        public void TestCopyFallbackReportsSpace()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var install = createLazer(storage);
                    var manager = new LazerShareManager(realm, storage, new OsuConfigManager(storage), null) { AllowHardLinks = false };

                    var plan = manager.Inspect(install);
                    Assert.That(plan.HardLinksAvailable, Is.False);
                    Assert.That(plan.SpaceNeeded, Is.GreaterThan(0), "the player is told the space a copy takes");

                    var result = manager.Sync(install);
                    Assert.That(result.LinkedFiles, Is.Zero);
                    Assert.That(result.CopiedFiles, Is.GreaterThan(0));
                    Assert.That(result.CopiedBytes, Is.EqualTo(plan.SpaceNeeded));
                }
            });
        }

        [Test]
        public void TestLazerFolderIsUntouched()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var install = createLazer(storage, withSkinAndCollection: true);
                    var before = hashFolder(install.DataPath);

                    var manager = new LazerShareManager(realm, storage, new OsuConfigManager(storage), null);
                    manager.Inspect(install);
                    manager.Sync(install);
                    manager.Sync(install);

                    Assert.That(hashFolder(install.DataPath), Is.EquivalentTo(before), "no file in osu!lazer's folder was added, changed or removed");
                }
            });
        }

        [Test]
        public void TestSecondSyncAddsOnlyNew()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var install = createLazer(storage);
                    var config = new OsuConfigManager(storage);
                    var manager = new LazerShareManager(realm, storage, config, null);

                    Assert.That(manager.Sync(install).BeatmapSets, Is.EqualTo(1));
                    Assert.That(manager.Sync(install).BeatmapSets, Is.Zero, "nothing new");

                    importIntoLazer(storage, new ImportTask(TestResources.OpenResource("Archives/japanese-filename.osz"), "japanese-filename.osz")).WaitSafely();

                    var second = manager.Sync(install);
                    Assert.That(second.BeatmapSets, Is.EqualTo(1), "only the new set");
                    Assert.That(realm.Run(r => r.All<BeatmapSetInfo>().Count(s => !s.Protected)), Is.EqualTo(2));
                }
            });
        }

        [Test]
        public void TestDeletedInTumThaiStaysDeleted()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var install = createLazer(storage, withSkinAndCollection: true);
                    var manager = new LazerShareManager(realm, storage, new OsuConfigManager(storage), null);
                    manager.Sync(install);

                    realm.Write(r =>
                    {
                        r.RemoveRange(r.All<BeatmapSetInfo>().Where(s => !s.Protected));
                        r.RemoveRange(r.All<SkinInfo>().Where(s => s.Name == "Lazer skin"));
                    });

                    var again = manager.Sync(install);
                    Assert.That(again.BeatmapSets, Is.Zero);
                    Assert.That(again.Skins, Is.Zero);
                }
            });
        }

        [Test]
        public void TestNewerLazerIsRefused()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var install = createLazer(storage);

                    // osu!lazer updated past this TumThai: its database is a schema version ahead.
                    using (Realm.GetInstance(new RealmConfiguration(install.DatabasePath) { SchemaVersion = RealmAccess.SchemaVersion + 1 }))
                    {
                    }

                    var manager = new LazerShareManager(realm, storage, new OsuConfigManager(storage), null);
                    var e = Assert.Throws<LazerShareException>(() => manager.Sync(install));
                    Assert.That(e!.Failure, Is.EqualTo(LazerShareFailure.LazerNewer));
                    Assert.That(e.Message, Does.Contain("Update TumThai"));
                    Assert.That(realm.Run(r => r.All<BeatmapSetInfo>().Count(s => !s.Protected)), Is.Zero);
                }
            });
        }

        [Test]
        public void TestDetectsCustomDataFolder()
        {
            string root = Path.Combine(Path.GetTempPath(), $"tumthai-lazer-detect-{Guid.NewGuid()}");
            string moved = Path.Combine(root, "moved");

            try
            {
                Directory.CreateDirectory(Path.Combine(root, "osu"));
                Directory.CreateDirectory(Path.Combine(moved, "files"));
                File.WriteAllText(Path.Combine(moved, LazerInstall.DATABASE_FILENAME), string.Empty);
                File.WriteAllText(Path.Combine(root, "osu", "storage.ini"), $"FullPath = {moved}\n");

                var install = LazerInstall.Detect(LazerInstall.DefaultFolders(new[] { root }), ownDataPath: null);

                Assert.That(install, Is.Not.Null);
                Assert.That(install!.DataPath, Is.EqualTo(moved));
                Assert.That(LazerInstall.IsLazerFolder(moved, LazerInstall.DefaultFolders(new[] { root })), "TumThai won't move its data there");
                Assert.That(LazerInstall.Detect(LazerInstall.DefaultFolders(new[] { root }), ownDataPath: moved), Is.Null, "TumThai's own folder isn't a lazer to share");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        /// <summary>
        /// Timing on a big library: LAZER_SHARE_BENCH_SETS sets (default 3000), 4 difficulties and 12 real files each.
        /// </summary>
        [Test]
        [NUnit.Framework.Explicit("benchmark")]
        public void TestBenchmarkLargeLibrary()
        {
            int count = int.TryParse(Environment.GetEnvironmentVariable("LAZER_SHARE_BENCH_SETS"), out int n) ? n : 3000;

            RunTestWithRealm((realm, storage) =>
            {
                using (new RealmRulesetStore(realm, storage))
                {
                    var build = System.Diagnostics.Stopwatch.StartNew();
                    Task.Run(() => createLargeLazer(storage, count)).WaitSafely();
                    var install = LazerInstall.FromFolder(storage.GetFullPath(lazer_folder))!;
                    TestContext.Progress.WriteLine($"[bench] built a lazer library of {count:N0} sets in {build.Elapsed.TotalSeconds:N1} s");

                    var manager = new LazerShareManager(realm, storage, new OsuConfigManager(storage), null);

                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var plan = manager.Inspect(install);
                    TestContext.Progress.WriteLine($"[bench] inspect: {timer.Elapsed.TotalSeconds:N1} s ({plan.BeatmapSets:N0} sets, links {plan.HardLinksAvailable})");

                    var first = manager.Sync(install);
                    TestContext.Progress.WriteLine($"[bench] first sync: {first}");

                    var second = manager.Sync(install);
                    TestContext.Progress.WriteLine($"[bench] second sync (nothing new): {second}");

                    Assert.That(first.BeatmapSets, Is.EqualTo(count));
                    Assert.That(second.BeatmapSets, Is.Zero);
                }
            });
        }

        private static void createLargeLazer(Storage storage, int count)
        {
            var lazerStorage = storage.GetStorageForDirectory(lazer_folder);
            var files = lazerStorage.GetStorageForDirectory("files");
            var random = new Random(1);

            using (var lazerRealm = new RealmAccess(lazerStorage, OsuGameBase.CLIENT_DATABASE_FILENAME))
            using (new RealmRulesetStore(lazerRealm, lazerStorage))
            {
                for (int start = 0; start < count; start += 500)
                {
                    int first = start;

                    lazerRealm.Write(r =>
                    {
                        var ruleset = r.Find<RulesetInfo>("osu")!;

                        for (int i = first; i < Math.Min(count, first + 500); i++)
                        {
                            var set = CreateBeatmapSet(ruleset);
                            set.OnlineID = 1_000_000 + i;
                            set.Hash = Guid.NewGuid().ToString("N");
                            set.DateAdded = DateTimeOffset.Now;

                            foreach (var usage in set.Files)
                            {
                                byte[] content = new byte[256];
                                random.NextBytes(content);

                                using (var stream = files.CreateFileSafely(usage.File.GetStoragePath()))
                                    stream.Write(content);
                            }

                            r.Add(set);
                        }
                    });
                }
            }
        }

        private const string lazer_folder = @"lazer-fixture";

        /// <summary>
        /// An osu!lazer data folder (database + file store) inside the test's storage, so hard links can work.
        /// </summary>
        private static LazerInstall createLazer(Storage storage, bool withSkinAndCollection = false)
        {
            importIntoLazer(storage, new ImportTask(TestResources.GetTestBeatmapForImport()), withSkinAndCollection).WaitSafely();
            return LazerInstall.FromFolder(storage.GetFullPath(lazer_folder))!;
        }

        // On a worker thread: osu!lazer's own database and importer, away from the test game's update thread.
        private static Task importIntoLazer(Storage storage, ImportTask beatmap, bool withSkinAndCollection = false) =>
            Task.Run(() => importIntoLazerOnWorker(storage, beatmap, withSkinAndCollection));

        private static async Task importIntoLazerOnWorker(Storage storage, ImportTask beatmap, bool withSkinAndCollection)
        {
            var lazerStorage = storage.GetStorageForDirectory(lazer_folder);

            using (var lazerRealm = new RealmAccess(lazerStorage, OsuGameBase.CLIENT_DATABASE_FILENAME))
            using (new RealmRulesetStore(lazerRealm, lazerStorage))
            {
                var imported = await new BeatmapImporter(lazerStorage, lazerRealm).Import(beatmap);
                Assert.That(imported, Is.Not.Null);

                if (!withSkinAndCollection)
                    return;

                string md5 = imported!.PerformRead(s => s.Beatmaps.First().MD5Hash);
                var files = new RealmFileStore(lazerRealm, lazerStorage);

                lazerRealm.Write(r =>
                {
                    var ini = files.Add(new MemoryStream(Encoding.UTF8.GetBytes("[General]\nName: Lazer skin\n")), r);
                    var skin = new SkinInfo
                    {
                        Name = "Lazer skin",
                        Creator = "test",
                        InstantiationInfo = typeof(LegacySkin).GetInvariantInstantiationInfo(),
                    };
                    skin.Files.Add(new RealmNamedFileUsage(ini, "skin.ini"));
                    r.Add(skin);

                    r.Add(new BeatmapCollection("Lazer favourites", new List<string> { md5 }));
                });
            }
        }

        // Every regular file. Realm's named pipes (client.realm.note, .management/) are left out: opening one blocks.
        private static Dictionary<string, string> hashFolder(string folder) =>
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                     .Where(f => !f.EndsWith(".note", StringComparison.Ordinal) && !f.Contains(".management", StringComparison.Ordinal))
                     .ToDictionary(f => Path.GetRelativePath(folder, f), f =>
                     {
                         using (var stream = File.OpenRead(f))
                             return Convert.ToHexString(SHA256.HashData(stream));
                     });
    }
}
