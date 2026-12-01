// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Models;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Rulesets;
using osu.Game.Skinning;
using Realms;

namespace osu.Game.Database.LazerShare
{
    /// <summary>
    /// TumThai: shares osu!lazer's beatmaps, skins and collections with TumThai, one way (lazer → TumThai).
    /// </summary>
    /// <remarks>
    /// Nothing is ever written into osu!lazer's folder. Its database is copied into TumThai's folder and the copy is read;
    /// files are hard-linked from lazer's file store into TumThai's (same content hash, no extra space), or copied where links
    /// can't be made. Entries are copied straight from lazer's database (nothing is re-parsed). Scores, settings and logins are
    /// never taken. Ranked status is looked up again on somtum.fun.
    /// </remarks>
    public class LazerShareManager
    {
        private const string work_folder = @"lazer-share";
        private const int sets_per_transaction = 100;
        private const int ids_per_lookup = 50;

        private readonly RealmAccess realmAccess;
        private readonly Storage storage;
        private readonly OsuConfigManager config;
        private readonly IAPIProvider? api;

        private readonly Storage fileStore;

        /// <summary>
        /// For tests: <c>false</c> forces the copy fallback (as on another drive or a FAT/exFAT one).
        /// </summary>
        internal bool AllowHardLinks { get; set; } = true;

        public LazerShareManager(RealmAccess realmAccess, Storage storage, OsuConfigManager config, IAPIProvider? api)
        {
            this.realmAccess = realmAccess;
            this.storage = storage;
            this.config = config;
            this.api = api;

            fileStore = storage.GetStorageForDirectory(@"files");
        }

        /// <summary>
        /// What a sync would bring over, without changing anything (TumThai's folder gets a copy of lazer's database, nothing else).
        /// </summary>
        public LazerSharePlan Inspect(LazerInstall install, CancellationToken cancellationToken = default)
        {
            using (var lazer = openCopy(install))
            {
                var plan = new LazerSharePlan(install);

                realmAccess.Run(r =>
                {
                    var known = new KnownContent(r, config);

                    foreach (var set in setsToCopy(lazer, known))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        plan.BeatmapSets++;
                        plan.Beatmaps += set.Beatmaps.Count;
                        plan.MissingBytes += missingBytes(install, set.Files);
                    }

                    foreach (var skin in skinsToCopy(lazer, known))
                    {
                        plan.Skins++;
                        plan.MissingBytes += missingBytes(install, skin.Files);
                    }

                    plan.Collections = lazer.All<BeatmapCollection>().Count();
                });

                plan.HardLinksAvailable = canHardLink(install);
                return plan;
            }
        }

        /// <summary>
        /// Brings over what's new in osu!lazer since the last sync. Runs on the calling thread (use a background one).
        /// </summary>
        public LazerShareResult Sync(LazerInstall install, Action<string, float>? progress = null, CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();
            var result = new LazerShareResult();

            progress?.Invoke("Reading osu!lazer's database...", 0);

            using (var lazer = openCopy(install))
            {
                bool hardLinks = canHardLink(install);

                List<Guid> setIds = null!;
                List<Guid> skinIds = null!;
                DateTimeOffset newestSet = DateTimeOffset.MinValue;

                realmAccess.Run(r =>
                {
                    var known = new KnownContent(r, config);
                    setIds = setsToCopy(lazer, known).Select(s => s.ID).ToList();
                    skinIds = skinsToCopy(lazer, known).Select(s => s.ID).ToList();
                });

                // Everything lazer has (not only what's copied) moves the marker, so sets deleted in TumThai stay deleted.
                foreach (var set in lazer.All<BeatmapSetInfo>().Where(s => !s.DeletePending && !s.Protected))
                {
                    if (set.DateAdded > newestSet)
                        newestSet = set.DateAdded;
                }

                int total = setIds.Count + skinIds.Count;
                int done = 0;

                foreach (var batch in setIds.Chunk(sets_per_transaction))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var sets = batch.Select(id => lazer.Find<BeatmapSetInfo>(id)).OfType<BeatmapSetInfo>().Select(detachWithFiles).ToList();

                    foreach (var set in sets)
                        bringFiles(install, set.Files, hardLinks, result);

                    realmAccess.Write(r =>
                    {
                        var files = new Dictionary<string, RealmFile>();

                        foreach (var set in sets)
                        {
                            if (addBeatmapSet(r, set, files))
                            {
                                result.BeatmapSets++;
                                result.Beatmaps += set.Beatmaps.Count;
                                result.AddedSetIds.Add(set.ID);
                            }
                            else
                                result.SkippedSets++;
                        }
                    });

                    done += batch.Length;
                    progress?.Invoke($"Sharing beatmaps ({done:N0} of {total:N0})", (float)done / Math.Max(1, total));
                }

                foreach (var batch in skinIds.Chunk(sets_per_transaction))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var skins = batch.Select(id => lazer.Find<SkinInfo>(id)).OfType<SkinInfo>().Select(detachWithFiles).ToList();

                    foreach (var skin in skins)
                        bringFiles(install, skin.Files, hardLinks, result);

                    realmAccess.Write(r =>
                    {
                        var files = new Dictionary<string, RealmFile>();

                        foreach (var skin in skins)
                        {
                            if (r.Find<SkinInfo>(skin.ID) != null)
                                continue;

                            remapFiles(r, skin.Files, files);
                            r.Add(skin);
                            result.Skins++;
                        }
                    });

                    done += batch.Length;
                    progress?.Invoke($"Sharing skins ({done:N0} of {total:N0})", (float)done / Math.Max(1, total));
                }

                result.Collections = mergeCollections(lazer);

                if (newestSet > DateTimeOffset.MinValue)
                    config.SetValue(OsuSetting.LazerShareMarker, newestSet.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));

                var seenSkins = KnownContent.SeenSkins(config);
                seenSkins.UnionWith(lazer.All<SkinInfo>().Where(s => !s.Protected).AsEnumerable().Select(s => s.ID.ToString()));
                config.SetValue(OsuSetting.LazerShareSkinsSeen, string.Join(',', seenSkins));
                config.Save();
            }

            cleanUpWorkFolder();

            result.Elapsed = stopwatch.Elapsed;
            Logger.Log($"osu!lazer sharing: {result}", LoggingTarget.Database);
            return result;
        }

        /// <summary>
        /// Looks the shared beatmaps up on somtum.fun (50 per request), so their ranked status is the server's, not ppy's.
        /// Maps that can't be looked up now keep their status unknown until the next lookup.
        /// </summary>
        public int RefreshOnlineStatus(IReadOnlyCollection<Guid> setIds, CancellationToken cancellationToken = default)
        {
            if (api == null || api.State.Value != APIState.Online || setIds.Count == 0)
                return 0;

            var onlineIds = new List<int>();

            realmAccess.Run(r =>
            {
                foreach (var id in setIds)
                {
                    var set = r.Find<BeatmapSetInfo>(id);

                    if (set != null)
                        onlineIds.AddRange(set.Beatmaps.Where(b => b.OnlineID > 0).Select(b => b.OnlineID));
                }
            });

            var found = new Dictionary<int, OnlineBeatmapMetadata>();

            foreach (var chunk in onlineIds.Distinct().Chunk(ids_per_lookup))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var request = new GetBeatmapsRequest(chunk);

                try
                {
                    api.Perform(request);
                }
                catch (Exception e)
                {
                    Logger.Log($"osu!lazer sharing: online lookup failed ({e.Message})", LoggingTarget.Database);
                    continue;
                }

                foreach (var b in request.Response?.Beatmaps ?? Enumerable.Empty<Online.API.Requests.Responses.APIBeatmap>())
                {
                    found[b.OnlineID] = new OnlineBeatmapMetadata
                    {
                        BeatmapID = b.OnlineID,
                        BeatmapSetID = b.OnlineBeatmapSetID,
                        AuthorID = b.AuthorID,
                        BeatmapStatus = b.Status,
                        BeatmapSetStatus = b.BeatmapSet?.Status,
                        DateRanked = b.BeatmapSet?.Ranked,
                        DateSubmitted = b.BeatmapSet?.Submitted,
                        MD5Hash = b.MD5Hash,
                        LastUpdated = b.LastUpdated,
                    };
                }
            }

            int updated = 0;

            using (var lookup = new BeatmapUpdaterMetadataLookup(new PrefetchedMetadataSource(found), new PrefetchedMetadataSource(new Dictionary<int, OnlineBeatmapMetadata>())))
            {
                foreach (var batch in setIds.Chunk(sets_per_transaction))
                {
                    realmAccess.Write(r =>
                    {
                        foreach (var id in batch)
                        {
                            var set = r.Find<BeatmapSetInfo>(id);

                            if (set == null || set.Beatmaps.All(b => !found.ContainsKey(b.OnlineID)))
                                continue;

                            lookup.Update(set, preferOnlineFetch: true);
                            updated++;
                        }
                    });
                }
            }

            return updated;
        }

        #region Reading osu!lazer

        private Realm openCopy(LazerInstall install)
        {
            cleanUpWorkFolder();

            string copyName = Path.Combine(work_folder, LazerInstall.DATABASE_FILENAME);

            // Read with sharing on: osu!lazer may be open. Its file is never opened for writing.
            using (var source = new FileStream(install.DatabasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var destination = storage.CreateFileSafely(copyName))
                source.CopyTo(destination);

            try
            {
                return realmAccess.OpenOtherFile(copyName, readOnly: true);
            }
            catch (Exception e) when (e.Message.StartsWith(@"Provided schema version", StringComparison.Ordinal))
            {
                throw new LazerShareException(LazerShareFailure.LazerNewer, e);
            }
            catch
            {
                // An older osu!lazer: migrate the copy (never lazer's own file) to TumThai's schema.
                try
                {
                    return realmAccess.OpenOtherFile(copyName, readOnly: false);
                }
                catch (Exception e) when (e.Message.StartsWith(@"Provided schema version", StringComparison.Ordinal))
                {
                    throw new LazerShareException(LazerShareFailure.LazerNewer, e);
                }
                catch (Exception e)
                {
                    throw new LazerShareException(LazerShareFailure.Unreadable, e);
                }
            }
        }

        /// <summary>
        /// An unmanaged copy with its file list (osu!'s <c>Detach()</c> leaves a beatmap set's files out).
        /// </summary>
        private static T detachWithFiles<T>(T model) where T : RealmObject, IHasRealmFiles
        {
            var detached = model.Detach();

            detached.Files.Clear();

            foreach (var usage in model.Files)
                detached.Files.Add(new RealmNamedFileUsage(new RealmFile { Hash = usage.File.Hash }, usage.Filename));

            return detached;
        }

        private static IEnumerable<BeatmapSetInfo> setsToCopy(Realm lazer, KnownContent known)
        {
            var sets = lazer.All<BeatmapSetInfo>().Where(s => !s.DeletePending && !s.Protected);

            if (known.Marker != null)
                sets = sets.Where(s => s.DateAdded > known.Marker.Value);

            foreach (var set in sets)
            {
                if (known.SetIds.Contains(set.ID) || (!string.IsNullOrEmpty(set.Hash) && known.SetHashes.Contains(set.Hash)) || (set.OnlineID > 0 && known.SetOnlineIds.Contains(set.OnlineID)))
                    continue;

                yield return set;
            }
        }

        private static IEnumerable<SkinInfo> skinsToCopy(Realm lazer, KnownContent known)
        {
            foreach (var skin in lazer.All<SkinInfo>().Where(s => !s.DeletePending && !s.Protected))
            {
                if (known.SkinIds.Contains(skin.ID) || known.SeenSkinIds.Contains(skin.ID.ToString()) || (!string.IsNullOrEmpty(skin.Hash) && known.SkinHashes.Contains(skin.Hash)))
                    continue;

                yield return skin;
            }
        }

        #endregion

        #region Files

        private long missingBytes(LazerInstall install, IEnumerable<RealmNamedFileUsage> files)
        {
            long bytes = 0;

            foreach (var usage in files)
            {
                string path = usage.File.GetStoragePath();

                if (fileStore.Exists(path))
                    continue;

                try
                {
                    bytes += new System.IO.FileInfo(Path.Combine(install.FilesPath, path)).Length;
                }
                catch
                {
                }
            }

            return bytes;
        }

        /// <summary>
        /// Whether files can be hard-linked from lazer's store into TumThai's: tried on one of lazer's own files, linked into
        /// TumThai's folder and removed again. Nothing is written into lazer's folder.
        /// </summary>
        private bool canHardLink(LazerInstall install)
        {
            if (!AllowHardLinks)
                return false;

            try
            {
                string? sample = Directory.EnumerateFiles(install.FilesPath, @"*", SearchOption.AllDirectories).FirstOrDefault();

                if (sample == null)
                    return false;

                string test = storage.GetFullPath(Path.Combine(work_folder, @"_hard_link_test"), true);
                File.Delete(test);

                bool linked = HardLinkHelper.TryCreateHardLink(test, sample);
                File.Delete(test);
                return linked;
            }
            catch
            {
                return false;
            }
        }

        private void bringFiles(LazerInstall install, IEnumerable<RealmNamedFileUsage> files, bool hardLinks, LazerShareResult result)
        {
            foreach (var usage in files)
            {
                string path = usage.File.GetStoragePath();

                if (fileStore.Exists(path))
                    continue;

                string source = Path.Combine(install.FilesPath, path);

                if (!File.Exists(source))
                {
                    result.MissingFiles++;
                    continue;
                }

                string destination = fileStore.GetFullPath(path, true);

                if (hardLinks && HardLinkHelper.TryCreateHardLink(destination, source))
                {
                    result.LinkedFiles++;
                    continue;
                }

                File.Copy(source, destination);
                result.CopiedFiles++;
                result.CopiedBytes += new System.IO.FileInfo(destination).Length;
            }
        }

        private static void remapFiles(Realm r, IList<RealmNamedFileUsage> usages, Dictionary<string, RealmFile> files)
        {
            foreach (var usage in usages)
            {
                string hash = usage.File.Hash;

                if (!files.TryGetValue(hash, out var file))
                    files[hash] = file = r.Find<RealmFile>(hash) ?? r.Add(new RealmFile { Hash = hash });

                usage.File = file;
            }
        }

        #endregion

        #region Adding to TumThai

        private static bool addBeatmapSet(Realm r, BeatmapSetInfo set, Dictionary<string, RealmFile> files)
        {
            if (r.Find<BeatmapSetInfo>(set.ID) != null)
                return false;

            foreach (var beatmap in set.Beatmaps)
            {
                // A ruleset TumThai doesn't have (a custom one not installed here): leave the whole set for later.
                var ruleset = r.Find<RulesetInfo>(beatmap.Ruleset.ShortName);

                if (ruleset == null || r.Find<BeatmapInfo>(beatmap.ID) != null)
                    return false;
            }

            foreach (var beatmap in set.Beatmaps)
            {
                beatmap.Ruleset = r.Find<RulesetInfo>(beatmap.Ruleset.ShortName)!;
                beatmap.BeatmapSet = set;

                // Ranked status is somtum.fun's, looked up afterwards; lazer's is ppy's.
                beatmap.Status = BeatmapOnlineStatus.None;
                beatmap.LastOnlineUpdate = null;
            }

            set.Status = BeatmapOnlineStatus.None;
            set.DateRanked = null;

            remapFiles(r, set.Files, files);
            r.Add(set);
            return true;
        }

        private int mergeCollections(Realm lazer)
        {
            var lazerCollections = lazer.All<BeatmapCollection>().AsEnumerable().Select(c => (c.Name, Hashes: c.BeatmapMD5Hashes.ToList())).ToList();
            int changed = 0;

            realmAccess.Write(r =>
            {
                foreach (var (name, hashes) in lazerCollections)
                {
                    var existing = r.All<BeatmapCollection>().FirstOrDefault(c => c.Name == name);

                    if (existing == null)
                    {
                        r.Add(new BeatmapCollection(name, hashes));
                        changed++;
                        continue;
                    }

                    var missing = hashes.Where(h => !existing.BeatmapMD5Hashes.Contains(h)).ToList();

                    if (missing.Count == 0)
                        continue;

                    foreach (string hash in missing)
                        existing.BeatmapMD5Hashes.Add(hash);

                    existing.LastModified = DateTimeOffset.Now;
                    changed++;
                }
            });

            return changed;
        }

        #endregion

        private void cleanUpWorkFolder()
        {
            try
            {
                if (storage.ExistsDirectory(work_folder))
                    storage.DeleteDirectory(work_folder);
            }
            catch (Exception e)
            {
                Logger.Log($"osu!lazer sharing: couldn't clear {work_folder} ({e.Message})", LoggingTarget.Database);
            }
        }

        /// <summary>
        /// What TumThai already has, and what earlier syncs already brought (so it isn't brought again after being deleted).
        /// </summary>
        private class KnownContent
        {
            public readonly HashSet<Guid> SetIds = new HashSet<Guid>();
            public readonly HashSet<string> SetHashes = new HashSet<string>();
            public readonly HashSet<int> SetOnlineIds = new HashSet<int>();
            public readonly HashSet<Guid> SkinIds = new HashSet<Guid>();
            public readonly HashSet<string> SkinHashes = new HashSet<string>();
            public readonly HashSet<string> SeenSkinIds;
            public readonly DateTimeOffset? Marker;

            public KnownContent(Realm r, OsuConfigManager config)
            {
                foreach (var set in r.All<BeatmapSetInfo>())
                {
                    SetIds.Add(set.ID);
                    if (!string.IsNullOrEmpty(set.Hash)) SetHashes.Add(set.Hash);
                    if (set.OnlineID > 0) SetOnlineIds.Add(set.OnlineID);
                }

                foreach (var skin in r.All<SkinInfo>())
                {
                    SkinIds.Add(skin.ID);
                    if (!string.IsNullOrEmpty(skin.Hash)) SkinHashes.Add(skin.Hash);
                }

                SeenSkinIds = SeenSkins(config);

                if (long.TryParse(config.Get<string>(OsuSetting.LazerShareMarker), NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms))
                    Marker = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            }

            public static HashSet<string> SeenSkins(OsuConfigManager config) =>
                config.Get<string>(OsuSetting.LazerShareSkinsSeen).Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        }

        private class PrefetchedMetadataSource : IOnlineBeatmapMetadataSource
        {
            private readonly IReadOnlyDictionary<int, OnlineBeatmapMetadata> byOnlineId;

            public PrefetchedMetadataSource(IReadOnlyDictionary<int, OnlineBeatmapMetadata> byOnlineId)
            {
                this.byOnlineId = byOnlineId;
            }

            public bool Available => byOnlineId.Count > 0;

            public bool TryLookup(BeatmapInfo beatmapInfo, out OnlineBeatmapMetadata? onlineMetadata) =>
                byOnlineId.TryGetValue(beatmapInfo.OnlineID, out onlineMetadata);

            public void Dispose()
            {
            }
        }
    }

    public class LazerSharePlan
    {
        public readonly LazerInstall Install;
        public int BeatmapSets;
        public int Beatmaps;
        public int Skins;
        public int Collections;
        public long MissingBytes;
        public bool HardLinksAvailable;

        /// <summary>
        /// The disk space a sync takes: none with hard links, the files' size without.
        /// </summary>
        public long SpaceNeeded => HardLinksAvailable ? 0 : MissingBytes;

        public LazerSharePlan(LazerInstall install)
        {
            Install = install;
        }
    }

    public class LazerShareResult
    {
        public int BeatmapSets;
        public int Beatmaps;
        public int SkippedSets;
        public int Skins;
        public int Collections;
        public int LinkedFiles;
        public int CopiedFiles;
        public long CopiedBytes;
        public int MissingFiles;
        public TimeSpan Elapsed;
        public readonly List<Guid> AddedSetIds = new List<Guid>();

        public override string ToString() =>
            $"{BeatmapSets} sets ({Beatmaps} difficulties, {SkippedSets} skipped), {Skins} skins, {Collections} collections; "
            + $"{LinkedFiles} files linked, {CopiedFiles} copied ({CopiedBytes / 1048576.0:N1} MB), {MissingFiles} missing; {Elapsed.TotalSeconds:N1} s";
    }

    public enum LazerShareFailure
    {
        /// <summary>osu!lazer's database is newer than this TumThai's: update TumThai.</summary>
        LazerNewer,

        /// <summary>osu!lazer's database couldn't be read (often: osu!lazer was writing to it; close it and try again).</summary>
        Unreadable,
    }

    public class LazerShareException : Exception
    {
        public readonly LazerShareFailure Failure;

        public LazerShareException(LazerShareFailure failure, Exception inner)
            : base(failure == LazerShareFailure.LazerNewer
                ? "This osu!lazer is newer than TumThai. Update TumThai to share with it."
                : "osu!lazer's database couldn't be read. Close osu!lazer and try again.", inner)
        {
            Failure = failure;
        }
    }
}
