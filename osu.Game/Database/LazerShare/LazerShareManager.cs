// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using osu.Framework.Extensions;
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
using Realms.Schema;

namespace osu.Game.Database.LazerShare
{
    /// <summary>
    /// TumThai: shares beatmaps, skins and collections from osu!lazer or any lazer-based fork with TumThai, one way (source → TumThai).
    /// </summary>
    /// <remarks>
    /// Nothing is ever written into the source client's folder. Its database is copied into TumThai's folder and the copy is read
    /// (falling back to Realm's dynamic read-only API when a fork uses a newer or custom schema); files are hard-linked from the
    /// source file store into TumThai's (same content hash, no extra space), or copied where links can't be made. Entries are copied
    /// straight from the database (nothing is re-parsed). Scores, settings and logins are never taken. Ranked status is looked up
    /// again on somtum.fun.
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
        /// For tests: <c>false</c> forces the cross-drive fallback (as on another drive or a FAT/exFAT one).
        /// </summary>
        internal bool AllowHardLinks { get; set; } = true;

        /// <summary>
        /// When <c>false</c> (the default) and hard links cannot cross drives, TumThai registers <see cref="LazerInstall.FilesPath"/>
        /// in <see cref="SharedFileStorage"/> and reads shared files directly in place (0 bytes copied). Set <c>true</c> only in tests
        /// that explicitly exercise the legacy physical file-copy fallback.
        /// </summary>
        internal bool CopyWhenHardLinksUnavailable { get; set; }

        public LazerShareManager(RealmAccess realmAccess, Storage storage, OsuConfigManager config, IAPIProvider? api)
        {
            this.realmAccess = realmAccess;
            this.storage = storage;
            this.config = config;
            this.api = api;

            fileStore = storage.GetStorageForDirectory(@"files");
        }

        /// <summary>
        /// What a sync would bring over, without changing anything (TumThai's folder gets a copy of the source database, nothing else).
        /// </summary>
        public LazerSharePlan Inspect(LazerInstall install, CancellationToken cancellationToken = default)
        {
            using (var lazer = openCopy(install))
            {
                var plan = new LazerSharePlan(install);

                realmAccess.Run(r =>
                {
                    var known = new KnownContent(r, config);

                    foreach (var set in lazer.EnumerateCandidateSets(known))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        int supportedDiffs = set.BeatmapRulesets.Count(shortName => known.RulesetShortNames.Contains(shortName));
                        if (supportedDiffs == 0)
                            continue;

                        plan.BeatmapSets++;
                        plan.Beatmaps += supportedDiffs;
                        plan.MissingBytes += missingHashesBytes(install, set.FileHashes);
                    }

                    foreach (var skin in lazer.EnumerateCandidateSkins(known))
                    {
                        plan.Skins++;
                        plan.MissingBytes += missingHashesBytes(install, skin.FileHashes);
                    }

                    plan.Collections = lazer.GetCollectionCount();
                });

                plan.HardLinksAvailable = CanHardLink(install);
                plan.DirectReferenceAvailable = !CopyWhenHardLinksUnavailable;
                return plan;
            }
        }

        /// <summary>
        /// Brings over what's new in the source client since the last sync. Runs on the calling thread (use a background one).
        /// </summary>
        public LazerShareResult Sync(LazerInstall install, Action<string, float>? progress = null, CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();
            var result = new LazerShareResult();

            progress?.Invoke($"Reading {install.DisplayName}'s database...", 0);

            using (var lazer = openCopy(install))
            {
                bool hardLinks = CanHardLink(install);

                if (!hardLinks && !CopyWhenHardLinksUnavailable)
                    SharedFileStorage.RegisterSource(storage, install.FilesPath);

                List<Guid> setIds = null!;
                List<Guid> skinIds = null!;
                HashSet<string> knownRulesets = null!;

                realmAccess.Run(r =>
                {
                    var known = new KnownContent(r, config);
                    knownRulesets = known.RulesetShortNames;
                    setIds = lazer.EnumerateCandidateSets(known).Select(s => s.ID).ToList();
                    skinIds = lazer.EnumerateCandidateSkins(known).Select(s => s.ID).ToList();
                });

                // Everything the source client has (not only what's copied) moves the marker, so sets deleted in TumThai stay deleted.
                DateTimeOffset newestSet = lazer.GetNewestSetDateAdded();

                int total = setIds.Count + skinIds.Count;
                int done = 0;

                foreach (var batch in setIds.Chunk(sets_per_transaction))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var sets = new List<BeatmapSetInfo>(batch.Length);

                    foreach (var id in batch)
                    {
                        var set = lazer.ReadDetachedBeatmapSet(id);
                        if (set == null)
                            continue;

                        if (!set.Beatmaps.Any(b => knownRulesets.Contains(b.Ruleset.ShortName)))
                        {
                            result.SkippedSets++;
                            continue;
                        }

                        sets.Add(set);
                    }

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

                    var skins = batch.Select(lazer.ReadDetachedSkin).OfType<SkinInfo>().ToList();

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
                seenSkins.UnionWith(lazer.GetAllUserSkinIds());
                config.SetValue(OsuSetting.LazerShareSkinsSeen, string.Join(',', seenSkins));
                config.Save();
            }

            cleanUpWorkFolder();

            result.Elapsed = stopwatch.Elapsed;
            Logger.Log($"osu!lazer sharing ({install.DisplayName}): {result}", LoggingTarget.Database);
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

        #region Reading osu!lazer & forks

        private ILazerDatabaseReader openCopy(LazerInstall install)
        {
            cleanUpWorkFolder();

            // Use a fresh filename per copy so a still-open Realm native handle from an earlier sync or
            // failed migration attempt on Windows cannot collide with SafeWriteStream's delete/replace.
            string copyDatabaseFile()
            {
                string target = Path.Combine(work_folder, $"client-{Guid.NewGuid():N}.realm");

                // Read with sharing on: the other client may be open. Its file is never opened for writing.
                using (var source = new FileStream(install.DatabasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var destination = storage.CreateFileSafely(target))
                    source.CopyTo(destination);

                return target;
            }

            string copyName;

            try
            {
                copyName = copyDatabaseFile();
            }
            catch (Exception e)
            {
                throw new LazerShareException(LazerShareFailure.Unreadable, e);
            }

            try
            {
                return new TypedLazerReader(realmAccess.OpenOtherFile(copyName, readOnly: true));
            }
            catch (Exception firstException)
            {
                // An older stock osu!lazer (schema < TumThai's without custom fork columns): migrate the copy to TumThai's schema.
                if (!firstException.Message.StartsWith(@"Provided schema version", StringComparison.Ordinal))
                {
                    try
                    {
                        return new TypedLazerReader(realmAccess.OpenOtherFile(copyName, readOnly: false));
                    }
                    catch
                    {
                        // Restore a clean untouched copy before trying dynamic read-only opening.
                        try
                        {
                            cleanUpWorkFolder();
                            copyName = copyDatabaseFile();
                        }
                        catch (Exception copyEx)
                        {
                            throw new LazerShareException(LazerShareFailure.Unreadable, copyEx);
                        }
                    }
                }

                // A newer osu!lazer or a lazer fork (Torii, g0v0, Tachyon, etc.) with a higher schema version or extra fork tables/properties:
                // open the copy read-only via Realm's schema-independent dynamic API.
                try
                {
                    string tempPipeDir = Path.Combine(Path.GetTempPath(), @"lazer");
                    Directory.CreateDirectory(tempPipeDir);

                    var dynamicRealm = Realm.GetInstance(new RealmConfiguration(storage.GetFullPath(copyName))
                    {
                        IsDynamic = true,
                        IsReadOnly = true,
                        FallbackPipePath = tempPipeDir,
                    });

                    if (!dynamicRealm.Schema.TryFindObjectSchema(@"BeatmapSet", out _))
                    {
                        dynamicRealm.Dispose();
                        throw new InvalidOperationException(@"Database does not contain a BeatmapSet table.");
                    }

                    return new DynamicLazerReader(dynamicRealm);
                }
                catch (Exception dynamicException)
                {
                    throw new LazerShareException(LazerShareFailure.Unreadable, dynamicException);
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

        #endregion

        #region Files

        private long missingHashesBytes(LazerInstall install, IEnumerable<string> hashes)
        {
            long bytes = 0;

            foreach (string hash in hashes)
            {
                if (string.IsNullOrEmpty(hash))
                    continue;

                string path = new RealmFile { Hash = hash }.GetStoragePath();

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
        public bool CanHardLink(LazerInstall install)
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

                if (hardLinks)
                {
                    string destination = fileStore.GetFullPath(path, true);

                    if (HardLinkHelper.TryCreateHardLink(destination, source))
                    {
                        result.LinkedFiles++;
                        continue;
                    }
                }

                if (!CopyWhenHardLinksUnavailable)
                {
                    result.ReferencedFiles++;
                    continue;
                }

                string copyDestination = fileStore.GetFullPath(path, true);
                File.Copy(source, copyDestination);
                result.CopiedFiles++;
                result.CopiedBytes += new System.IO.FileInfo(copyDestination).Length;
            }
        }

        /// <summary>
        /// Counts standalone (non-hardlinked) files inside TumThai's local <c>files/</c> folder that duplicate identical
        /// content-addressed files in <paramref name="install"/> (e.g. left over from an earlier cross-drive copy).
        /// </summary>
        public (int DuplicateFiles, long DuplicateBytes) CountDuplicatedLocalFiles(LazerInstall install, CancellationToken cancellationToken = default)
        {
            string localRoot = fileStore.GetFullPath(string.Empty);
            if (!Directory.Exists(localRoot) || !Directory.Exists(install.FilesPath) || LazerInstall.IsSameFolder(localRoot, install.FilesPath))
                return (0, 0);

            int count = 0;
            long bytes = 0;

            foreach (string localFile in Directory.EnumerateFiles(localRoot, @"*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();

                string hash = Path.GetFileName(localFile);
                if (hash.Length != 64)
                    continue;

                string relPath = Path.GetRelativePath(localRoot, localFile);
                string extFile = Path.Combine(install.FilesPath, relPath);
                if (!File.Exists(extFile))
                    continue;

                // Hard-linked files already share the same inode/MFT record and use 0 extra space; never touch them.
                if (HardLinkHelper.GetFileLinkCount(localFile) != 1)
                    continue;

                try
                {
                    long localLen = new System.IO.FileInfo(localFile).Length;
                    if (new System.IO.FileInfo(extFile).Length == localLen)
                    {
                        count++;
                        bytes += localLen;
                    }
                }
                catch
                {
                }
            }

            return (count, bytes);
        }

        /// <summary>
        /// Registers <paramref name="install"/> as a direct read-only file source and deletes standalone (non-hardlinked) copies in
        /// TumThai's local <c>files/</c> folder after verifying each external file's SHA-256 matches its content-addressed hash.
        /// </summary>
        public (int RemovedFiles, long FreedBytes) ReclaimDuplicatedFiles(LazerInstall install, CancellationToken cancellationToken = default)
        {
            string localRoot = fileStore.GetFullPath(string.Empty);
            if (!Directory.Exists(localRoot) || !Directory.Exists(install.FilesPath) || LazerInstall.IsSameFolder(localRoot, install.FilesPath))
                return (0, 0);

            SharedFileStorage.RegisterSource(storage, install.FilesPath);

            int removed = 0;
            long freed = 0;

            foreach (string localFile in Directory.EnumerateFiles(localRoot, @"*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();

                string hash = Path.GetFileName(localFile);
                if (hash.Length != 64)
                    continue;

                string relPath = Path.GetRelativePath(localRoot, localFile);
                string extFile = Path.Combine(install.FilesPath, relPath);
                if (!File.Exists(extFile))
                    continue;

                if (HardLinkHelper.GetFileLinkCount(localFile) != 1)
                    continue;

                try
                {
                    long localLen = new System.IO.FileInfo(localFile).Length;
                    if (new System.IO.FileInfo(extFile).Length != localLen)
                        continue;

                    using (var extStream = new FileStream(extFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        if (!string.Equals(extStream.ComputeSHA2Hash(), hash, StringComparison.OrdinalIgnoreCase))
                            continue;
                    }

                    File.Delete(localFile);
                    removed++;
                    freed += localLen;
                }
                catch
                {
                }
            }

            return (removed, freed);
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

            var supportedBeatmaps = new List<(BeatmapInfo beatmap, RulesetInfo ruleset)>(set.Beatmaps.Count);

            foreach (var beatmap in set.Beatmaps)
            {
                // Skip difficulties belonging to fork-only / uninstalled rulesets while still importing supported difficulties in the set.
                var ruleset = r.Find<RulesetInfo>(beatmap.Ruleset.ShortName);
                if (ruleset == null)
                    continue;

                if (r.Find<BeatmapInfo>(beatmap.ID) != null)
                    return false;

                supportedBeatmaps.Add((beatmap, ruleset));
            }

            if (supportedBeatmaps.Count == 0)
                return false;

            if (supportedBeatmaps.Count != set.Beatmaps.Count)
            {
                set.Beatmaps.Clear();
                foreach (var (beatmap, _) in supportedBeatmaps)
                    set.Beatmaps.Add(beatmap);
            }

            foreach (var (beatmap, ruleset) in supportedBeatmaps)
            {
                beatmap.Ruleset = ruleset;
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

        private int mergeCollections(ILazerDatabaseReader lazer)
        {
            var lazerCollections = lazer.ReadCollections();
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

        private readonly record struct CandidateSetSummary(Guid ID, IReadOnlyList<string> BeatmapRulesets, IReadOnlyList<string> FileHashes);

        private readonly record struct CandidateSkinSummary(Guid ID, IReadOnlyList<string> FileHashes);

        private interface ILazerDatabaseReader : IDisposable
        {
            IEnumerable<CandidateSetSummary> EnumerateCandidateSets(KnownContent known);
            IEnumerable<CandidateSkinSummary> EnumerateCandidateSkins(KnownContent known);
            int GetCollectionCount();
            DateTimeOffset GetNewestSetDateAdded();
            BeatmapSetInfo? ReadDetachedBeatmapSet(Guid id);
            SkinInfo? ReadDetachedSkin(Guid id);
            List<(string Name, List<string> Hashes)> ReadCollections();
            IEnumerable<string> GetAllUserSkinIds();
        }

        private sealed class TypedLazerReader : ILazerDatabaseReader
        {
            private readonly Realm lazer;

            public TypedLazerReader(Realm lazer)
            {
                this.lazer = lazer;
            }

            public IEnumerable<CandidateSetSummary> EnumerateCandidateSets(KnownContent known)
            {
                var sets = lazer.All<BeatmapSetInfo>().Where(s => !s.DeletePending && !s.Protected);

                if (known.Marker != null)
                    sets = sets.Where(s => s.DateAdded > known.Marker.Value);

                foreach (var set in sets)
                {
                    if (known.IsSetKnown(set.ID, set.Hash, set.OnlineID))
                        continue;

                    yield return new CandidateSetSummary(
                        set.ID,
                        set.Beatmaps.Select(b => b.Ruleset.ShortName).ToList(),
                        set.Files.Select(f => f.File.Hash).ToList());
                }
            }

            public IEnumerable<CandidateSkinSummary> EnumerateCandidateSkins(KnownContent known)
            {
                foreach (var skin in lazer.All<SkinInfo>().Where(s => !s.DeletePending && !s.Protected))
                {
                    if (known.IsSkinKnown(skin.ID, skin.Hash))
                        continue;

                    yield return new CandidateSkinSummary(
                        skin.ID,
                        skin.Files.Select(f => f.File.Hash).ToList());
                }
            }

            public int GetCollectionCount() => lazer.All<BeatmapCollection>().Count();

            public DateTimeOffset GetNewestSetDateAdded()
            {
                DateTimeOffset newest = DateTimeOffset.MinValue;

                foreach (var set in lazer.All<BeatmapSetInfo>().Where(s => !s.DeletePending && !s.Protected))
                {
                    if (set.DateAdded > newest)
                        newest = set.DateAdded;
                }

                return newest;
            }

            public BeatmapSetInfo? ReadDetachedBeatmapSet(Guid id)
            {
                var set = lazer.Find<BeatmapSetInfo>(id);
                return set != null ? detachWithFiles(set) : null;
            }

            public SkinInfo? ReadDetachedSkin(Guid id)
            {
                var skin = lazer.Find<SkinInfo>(id);
                return skin != null ? detachWithFiles(skin) : null;
            }

            public List<(string Name, List<string> Hashes)> ReadCollections() =>
                lazer.All<BeatmapCollection>().AsEnumerable().Select(c => (c.Name, c.BeatmapMD5Hashes.ToList())).ToList();

            public IEnumerable<string> GetAllUserSkinIds() =>
                lazer.All<SkinInfo>().Where(s => !s.Protected).AsEnumerable().Select(s => s.ID.ToString());

            public void Dispose() => lazer.Dispose();
        }

        private sealed class DynamicLazerReader : ILazerDatabaseReader
        {
            private readonly Realm lazer;

            public DynamicLazerReader(Realm lazer)
            {
                this.lazer = lazer;
            }

            public IEnumerable<CandidateSetSummary> EnumerateCandidateSets(KnownContent known)
            {
                if (!lazer.Schema.TryFindObjectSchema(@"BeatmapSet", out _))
                    yield break;

                foreach (var dynSet in lazer.DynamicApi.All(@"BeatmapSet"))
                {
                    if (getBool(dynSet, @"DeletePending") || getBool(dynSet, @"Protected"))
                        continue;

                    DateTimeOffset dateAdded = getDate(dynSet, @"DateAdded");
                    if (known.Marker != null && dateAdded <= known.Marker.Value)
                        continue;

                    Guid id = getGuid(dynSet, @"ID");
                    string hash = getString(dynSet, @"Hash");
                    int onlineId = getInt(dynSet, @"OnlineID", -1);

                    if (known.IsSetKnown(id, hash, onlineId))
                        continue;

                    var rulesetNames = new List<string>();
                    foreach (var dynBeatmap in getObjectList(lazer, dynSet, @"Beatmaps"))
                    {
                        var dynRuleset = getObject(dynBeatmap, @"Ruleset");
                        rulesetNames.Add(dynRuleset != null ? getString(dynRuleset, @"ShortName", @"osu") : @"osu");
                    }

                    var fileHashes = new List<string>();
                    foreach (var dynUsage in getObjectList(lazer, dynSet, @"Files"))
                    {
                        var dynFile = getObject(dynUsage, @"File");
                        string fileHash = dynFile != null ? getString(dynFile, @"Hash") : string.Empty;
                        if (!string.IsNullOrEmpty(fileHash))
                            fileHashes.Add(fileHash);
                    }

                    yield return new CandidateSetSummary(id, rulesetNames, fileHashes);
                }
            }

            public IEnumerable<CandidateSkinSummary> EnumerateCandidateSkins(KnownContent known)
            {
                if (!lazer.Schema.TryFindObjectSchema(@"Skin", out _))
                    yield break;

                foreach (var dynSkin in lazer.DynamicApi.All(@"Skin"))
                {
                    if (getBool(dynSkin, @"DeletePending") || getBool(dynSkin, @"Protected"))
                        continue;

                    Guid id = getGuid(dynSkin, @"ID");
                    string hash = getString(dynSkin, @"Hash");

                    if (known.IsSkinKnown(id, hash))
                        continue;

                    var fileHashes = new List<string>();
                    foreach (var dynUsage in getObjectList(lazer, dynSkin, @"Files"))
                    {
                        var dynFile = getObject(dynUsage, @"File");
                        string fileHash = dynFile != null ? getString(dynFile, @"Hash") : string.Empty;
                        if (!string.IsNullOrEmpty(fileHash))
                            fileHashes.Add(fileHash);
                    }

                    yield return new CandidateSkinSummary(id, fileHashes);
                }
            }

            public int GetCollectionCount() =>
                lazer.Schema.TryFindObjectSchema(@"BeatmapCollection", out _)
                    ? lazer.DynamicApi.All(@"BeatmapCollection").Count()
                    : 0;

            public DateTimeOffset GetNewestSetDateAdded()
            {
                if (!lazer.Schema.TryFindObjectSchema(@"BeatmapSet", out _))
                    return DateTimeOffset.MinValue;

                DateTimeOffset newest = DateTimeOffset.MinValue;

                foreach (var dynSet in lazer.DynamicApi.All(@"BeatmapSet"))
                {
                    if (getBool(dynSet, @"DeletePending") || getBool(dynSet, @"Protected"))
                        continue;

                    DateTimeOffset dateAdded = getDate(dynSet, @"DateAdded");
                    if (dateAdded > newest)
                        newest = dateAdded;
                }

                return newest;
            }

            public BeatmapSetInfo? ReadDetachedBeatmapSet(Guid id)
            {
                if (!lazer.Schema.TryFindObjectSchema(@"BeatmapSet", out _))
                    return null;

                var dynSet = lazer.DynamicApi.Find(@"BeatmapSet", (Guid?)id);
                if (dynSet == null)
                    return null;

                var set = new BeatmapSetInfo
                {
                    ID = getGuid(dynSet, @"ID", id),
                    OnlineID = getInt(dynSet, @"OnlineID", -1),
                    DateAdded = getDate(dynSet, @"DateAdded"),
                    DateSubmitted = getNullableDate(dynSet, @"DateSubmitted"),
                    DateRanked = getNullableDate(dynSet, @"DateRanked"),
                    StatusInt = getInt(dynSet, @"Status", (int)BeatmapOnlineStatus.None),
                    DeletePending = getBool(dynSet, @"DeletePending"),
                    Hash = getString(dynSet, @"Hash"),
                    Protected = getBool(dynSet, @"Protected"),
                    OnlineOffset = (short)getInt(dynSet, @"OnlineOffset", 0),
                };

                foreach (var usage in readFileUsages(lazer, dynSet))
                    set.Files.Add(usage);

                foreach (var dynBeatmap in getObjectList(lazer, dynSet, @"Beatmaps"))
                    set.Beatmaps.Add(readBeatmap(lazer, dynBeatmap));

                return set;
            }

            public SkinInfo? ReadDetachedSkin(Guid id)
            {
                if (!lazer.Schema.TryFindObjectSchema(@"Skin", out _))
                    return null;

                var dynSkin = lazer.DynamicApi.Find(@"Skin", (Guid?)id);
                if (dynSkin == null)
                    return null;

                var skin = new SkinInfo(
                    getString(dynSkin, @"Name"),
                    getString(dynSkin, @"Creator"),
                    getString(dynSkin, @"InstantiationInfo"))
                {
                    ID = getGuid(dynSkin, @"ID", id),
                    Hash = getString(dynSkin, @"Hash"),
                    Protected = getBool(dynSkin, @"Protected"),
                    DeletePending = getBool(dynSkin, @"DeletePending"),
                };

                foreach (var usage in readFileUsages(lazer, dynSkin))
                    skin.Files.Add(usage);

                return skin;
            }

            public List<(string Name, List<string> Hashes)> ReadCollections()
            {
                var list = new List<(string Name, List<string> Hashes)>();

                if (!lazer.Schema.TryFindObjectSchema(@"BeatmapCollection", out _))
                    return list;

                foreach (var dynCol in lazer.DynamicApi.All(@"BeatmapCollection"))
                {
                    string name = getString(dynCol, @"Name");
                    var hashes = getStringList(dynCol, @"BeatmapMD5Hashes").ToList();
                    list.Add((name, hashes));
                }

                return list;
            }

            public IEnumerable<string> GetAllUserSkinIds()
            {
                if (!lazer.Schema.TryFindObjectSchema(@"Skin", out _))
                    yield break;

                foreach (var dynSkin in lazer.DynamicApi.All(@"Skin"))
                {
                    if (!getBool(dynSkin, @"Protected"))
                        yield return getGuid(dynSkin, @"ID").ToString();
                }
            }

            public void Dispose() => lazer.Dispose();

            private static BeatmapInfo readBeatmap(Realm realm, IRealmObjectBase dynBeatmap)
            {
                var dynRuleset = getObject(dynBeatmap, @"Ruleset");
                var ruleset = new RulesetInfo
                {
                    ShortName = dynRuleset != null ? getString(dynRuleset, @"ShortName", @"osu") : @"osu",
                    OnlineID = dynRuleset != null ? getInt(dynRuleset, @"OnlineID", -1) : -1,
                    Name = dynRuleset != null ? getString(dynRuleset, @"Name") : string.Empty,
                    InstantiationInfo = dynRuleset != null ? getString(dynRuleset, @"InstantiationInfo") : string.Empty,
                };

                var dynDiff = getObject(dynBeatmap, @"Difficulty");
                var difficulty = new BeatmapDifficulty
                {
                    DrainRate = dynDiff != null ? getFloat(dynDiff, @"DrainRate", BeatmapDifficulty.DEFAULT_DIFFICULTY) : BeatmapDifficulty.DEFAULT_DIFFICULTY,
                    CircleSize = dynDiff != null ? getFloat(dynDiff, @"CircleSize", BeatmapDifficulty.DEFAULT_DIFFICULTY) : BeatmapDifficulty.DEFAULT_DIFFICULTY,
                    OverallDifficulty = dynDiff != null ? getFloat(dynDiff, @"OverallDifficulty", BeatmapDifficulty.DEFAULT_DIFFICULTY) : BeatmapDifficulty.DEFAULT_DIFFICULTY,
                    ApproachRate = dynDiff != null ? getFloat(dynDiff, @"ApproachRate", BeatmapDifficulty.DEFAULT_DIFFICULTY) : BeatmapDifficulty.DEFAULT_DIFFICULTY,
                    SliderMultiplier = dynDiff != null ? getDouble(dynDiff, @"SliderMultiplier", 1.4) : 1.4,
                    SliderTickRate = dynDiff != null ? getDouble(dynDiff, @"SliderTickRate", 1.0) : 1.0,
                };

                var dynMeta = getObject(dynBeatmap, @"Metadata");
                var dynAuthor = dynMeta != null ? getObject(dynMeta, @"Author") : null;
                var author = new RealmUser
                {
                    OnlineID = dynAuthor != null ? getInt(dynAuthor, @"OnlineID", 1) : 1,
                    Username = dynAuthor != null ? getString(dynAuthor, @"Username") : string.Empty,
                    CountryString = dynAuthor != null ? getString(dynAuthor, @"CountryCode", @"Unknown") : @"Unknown",
                };

                var metadata = new BeatmapMetadata(author)
                {
                    Title = dynMeta != null ? getString(dynMeta, @"Title") : string.Empty,
                    TitleUnicode = dynMeta != null ? getString(dynMeta, @"TitleUnicode") : string.Empty,
                    Artist = dynMeta != null ? getString(dynMeta, @"Artist") : string.Empty,
                    ArtistUnicode = dynMeta != null ? getString(dynMeta, @"ArtistUnicode") : string.Empty,
                    Source = dynMeta != null ? getString(dynMeta, @"Source") : string.Empty,
                    Tags = dynMeta != null ? getString(dynMeta, @"Tags") : string.Empty,
                    PreviewTime = dynMeta != null ? getInt(dynMeta, @"PreviewTime", -1) : -1,
                    AudioFile = dynMeta != null ? getString(dynMeta, @"AudioFile") : string.Empty,
                    BackgroundFile = dynMeta != null ? getString(dynMeta, @"BackgroundFile") : string.Empty,
                };

                if (dynMeta != null)
                {
                    foreach (string tag in getStringList(dynMeta, @"UserTags"))
                        metadata.UserTags.Add(tag);
                }

                var dynUserSettings = getObject(dynBeatmap, @"UserSettings");
                var beatmap = new BeatmapInfo(ruleset, difficulty, metadata)
                {
                    ID = getGuid(dynBeatmap, @"ID", Guid.NewGuid()),
                    DifficultyName = getString(dynBeatmap, @"DifficultyName"),
                    UserSettings = new BeatmapUserSettings
                    {
                        Offset = dynUserSettings != null ? getDouble(dynUserSettings, @"Offset") : 0,
                    },
                    StatusInt = getInt(dynBeatmap, @"Status", (int)BeatmapOnlineStatus.None),
                    OnlineID = getInt(dynBeatmap, @"OnlineID", -1),
                    Length = getDouble(dynBeatmap, @"Length"),
                    BPM = getDouble(dynBeatmap, @"BPM"),
                    Hash = getString(dynBeatmap, @"Hash"),
                    StarRating = getDouble(dynBeatmap, @"StarRating", -1),
                    MD5Hash = getString(dynBeatmap, @"MD5Hash"),
                    OnlineMD5Hash = getString(dynBeatmap, @"OnlineMD5Hash"),
                    LastLocalUpdate = getNullableDate(dynBeatmap, @"LastLocalUpdate"),
                    LastOnlineUpdate = getNullableDate(dynBeatmap, @"LastOnlineUpdate"),
                    Hidden = getBool(dynBeatmap, @"Hidden"),
                    EndTimeObjectCount = getInt(dynBeatmap, @"EndTimeObjectCount", -1),
                    TotalObjectCount = getInt(dynBeatmap, @"TotalObjectCount", -1),
                    LastPlayed = getNullableDate(dynBeatmap, @"LastPlayed"),
                    BeatDivisor = getInt(dynBeatmap, @"BeatDivisor", 4),
                    EditorTimestamp = getNullableDouble(dynBeatmap, @"EditorTimestamp"),
                };

                return beatmap;
            }

            private static IEnumerable<RealmNamedFileUsage> readFileUsages(Realm realm, IRealmObjectBase parent)
            {
                foreach (var dynUsage in getObjectList(realm, parent, @"Files"))
                {
                    var dynFile = getObject(dynUsage, @"File");
                    string hash = dynFile != null ? getString(dynFile, @"Hash") : string.Empty;
                    string filename = getString(dynUsage, @"Filename");

                    if (!string.IsNullOrEmpty(hash))
                        yield return new RealmNamedFileUsage(new RealmFile { Hash = hash }, filename);
                }
            }

            private static bool tryGetScalar(IRealmObjectBase obj, string name, out RealmValue value)
            {
                if (obj.ObjectSchema?.TryFindProperty(name, out var prop) == true
                    && (prop.Type & (PropertyType.Array | PropertyType.Set | PropertyType.Dictionary)) == 0
                    && (prop.Type & ~PropertyType.Flags) != PropertyType.LinkingObjects)
                {
                    value = obj.DynamicApi.Get<RealmValue>(name);
                    return value.Type != RealmValueType.Null;
                }

                value = RealmValue.Null;
                return false;
            }

            private static string getString(IRealmObjectBase obj, string name, string fallback = "") =>
                tryGetScalar(obj, name, out var v) && v.Type == RealmValueType.String ? v.AsString() : fallback;

            private static bool getBool(IRealmObjectBase obj, string name, bool fallback = false) =>
                tryGetScalar(obj, name, out var v) && v.Type == RealmValueType.Bool ? v.AsBool() : fallback;

            private static int getInt(IRealmObjectBase obj, string name, int fallback = 0) =>
                tryGetScalar(obj, name, out var v) && v.Type == RealmValueType.Int ? (int)v.AsInt64() : fallback;

            private static float getFloat(IRealmObjectBase obj, string name, float fallback = 0f)
            {
                if (!tryGetScalar(obj, name, out var v))
                    return fallback;

                return v.Type switch
                {
                    RealmValueType.Float => v.AsFloat(),
                    RealmValueType.Double => (float)v.AsDouble(),
                    RealmValueType.Int => v.AsInt64(),
                    _ => fallback,
                };
            }

            private static double getDouble(IRealmObjectBase obj, string name, double fallback = 0.0)
            {
                if (!tryGetScalar(obj, name, out var v))
                    return fallback;

                return v.Type switch
                {
                    RealmValueType.Double => v.AsDouble(),
                    RealmValueType.Float => v.AsFloat(),
                    RealmValueType.Int => v.AsInt64(),
                    _ => fallback,
                };
            }

            private static double? getNullableDouble(IRealmObjectBase obj, string name)
            {
                if (!tryGetScalar(obj, name, out var v))
                    return null;

                return v.Type switch
                {
                    RealmValueType.Double => v.AsDouble(),
                    RealmValueType.Float => v.AsFloat(),
                    RealmValueType.Int => v.AsInt64(),
                    _ => null,
                };
            }

            private static Guid getGuid(IRealmObjectBase obj, string name, Guid fallback = default) =>
                tryGetScalar(obj, name, out var v) && v.Type == RealmValueType.Guid ? v.AsGuid() : fallback;

            private static DateTimeOffset getDate(IRealmObjectBase obj, string name, DateTimeOffset fallback = default) =>
                tryGetScalar(obj, name, out var v) && v.Type == RealmValueType.Date ? v.AsDate() : fallback;

            private static DateTimeOffset? getNullableDate(IRealmObjectBase obj, string name) =>
                tryGetScalar(obj, name, out var v) && v.Type == RealmValueType.Date ? v.AsDate() : null;

            private static IRealmObjectBase? getObject(IRealmObjectBase obj, string name) =>
                tryGetScalar(obj, name, out var v) && v.Type == RealmValueType.Object ? v.AsIRealmObject() : null;

            private static IEnumerable<IRealmObjectBase> getObjectList(Realm realm, IRealmObjectBase parent, string name)
            {
                if (parent.ObjectSchema?.TryFindProperty(name, out var prop) != true
                    || !prop.Type.HasFlag(PropertyType.Array)
                    || (prop.Type & ~PropertyType.Flags) != PropertyType.Object)
                    return Enumerable.Empty<IRealmObjectBase>();

                if (prop.ObjectType != null && realm.Schema.TryFindObjectSchema(prop.ObjectType, out var targetSchema)
                    && targetSchema.BaseType == ObjectSchema.ObjectType.EmbeddedObject)
                {
                    return parent.DynamicApi.GetList<IEmbeddedObject>(name);
                }

                return parent.DynamicApi.GetList<IRealmObject>(name);
            }

            private static IEnumerable<string> getStringList(IRealmObjectBase parent, string name)
            {
                if (parent.ObjectSchema?.TryFindProperty(name, out var prop) != true
                    || !prop.Type.HasFlag(PropertyType.Array)
                    || (prop.Type & ~PropertyType.Flags) != PropertyType.String)
                    return Enumerable.Empty<string>();

                return parent.DynamicApi.GetList<string>(name);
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
            public readonly HashSet<string> RulesetShortNames = new HashSet<string>();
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

                foreach (var ruleset in r.All<RulesetInfo>())
                    RulesetShortNames.Add(ruleset.ShortName);

                SeenSkinIds = SeenSkins(config);

                if (long.TryParse(config.Get<string>(OsuSetting.LazerShareMarker), NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms))
                    Marker = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            }

            public bool IsSetKnown(Guid id, string hash, int onlineId) =>
                SetIds.Contains(id) || (!string.IsNullOrEmpty(hash) && SetHashes.Contains(hash)) || (onlineId > 0 && SetOnlineIds.Contains(onlineId));

            public bool IsSkinKnown(Guid id, string hash) =>
                SkinIds.Contains(id) || SeenSkinIds.Contains(id.ToString()) || (!string.IsNullOrEmpty(hash) && SkinHashes.Contains(hash));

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
        public bool DirectReferenceAvailable = true;

        /// <summary>
        /// The disk space a sync takes: none with hard links or direct cross-drive file lookup, the files' size only when forced to copy.
        /// </summary>
        public long SpaceNeeded => HardLinksAvailable || DirectReferenceAvailable ? 0 : MissingBytes;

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
        public int ReferencedFiles;
        public int CopiedFiles;
        public long CopiedBytes;
        public int MissingFiles;
        public TimeSpan Elapsed;
        public readonly List<Guid> AddedSetIds = new List<Guid>();

        public override string ToString() =>
            $"{BeatmapSets} sets ({Beatmaps} difficulties, {SkippedSets} skipped), {Skins} skins, {Collections} collections; "
            + $"{LinkedFiles} files linked, {ReferencedFiles} referenced in-place, {CopiedFiles} copied ({CopiedBytes / 1048576.0:N1} MB), {MissingFiles} missing; {Elapsed.TotalSeconds:N1} s";
    }

    public enum LazerShareFailure
    {
        /// <summary>Database is newer than this TumThai's typed schema (retained for compatibility).</summary>
        LazerNewer,

        /// <summary>The source client's database couldn't be read (often: the client was writing to it; close it and try again).</summary>
        Unreadable,
    }

    public class LazerShareException : Exception
    {
        public readonly LazerShareFailure Failure;

        public LazerShareException(LazerShareFailure failure, Exception inner)
            : base(failure == LazerShareFailure.LazerNewer
                ? "This client's database is newer than TumThai. Update TumThai to share with it."
                : "The client's database couldn't be read. Close the other client and try again.", inner)
        {
            Failure = failure;
        }
    }
}
