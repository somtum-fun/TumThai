// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Extensions;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;

namespace osu.Game.Online
{
    /// <summary>
    /// TumThai: the custom rulesets the server ranks (staff turn them on and pin a file for each). A play of one submits only
    /// when the ruleset it runs on is that exact file (by SHA-256); the Custom rulesets window installs, updates and removes
    /// them. Rulesets live in the data folder's <c>rulesets</c>. A new one is loaded at once (no restart); a loaded one can't
    /// be replaced while the game runs (Windows keeps its DLL locked), so its update is kept as <c>&lt;name&gt;.dll.update</c>
    /// (and a removal as <c>&lt;name&gt;.dll.delete</c>) and done by <see cref="ApplyPending"/> the next time TumThai starts.
    /// </summary>
    public partial class SomtumCustomRulesets : Component
    {
        private const string update_suffix = @".update";
        private const string delete_suffix = @".delete";
        private const string broken_suffix = @".broken";

        public static readonly string[] KnownBrokenRulesetFiles =
        {
            @"osu.Game.Rulesets.Diva.dll",
            @"osu.Game.Rulesets.OsuDiva.dll",
            @"osu.Game.Rulesets.Hitokori.dll",
            @"osu.Game.Rulesets.Solosu.dll",
        };

        /// <summary>Known-incompatible ruleset DLLs renamed to <c>.broken</c> during <see cref="ApplyPending"/>.</summary>
        public static readonly ConcurrentDictionary<string, bool> DisabledBrokenFiles =
            new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private static readonly HttpClient http = new HttpClient(TumThaiCertificatePins.CreateHandler()) { Timeout = TimeSpan.FromMinutes(2) };

        /// <summary>The rulesets the server ranks (empty until read, or when it has none).</summary>
        public IBindableList<APISomtumCustomRuleset> Available => available;

        /// <summary>Fired on the update thread whenever custom ruleset metadata or local install state changes.</summary>
        public event Action? Refreshed;

        private readonly ConcurrentDictionary<string, byte> installing = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        private readonly BindableList<APISomtumCustomRuleset> available = new BindableList<APISomtumCustomRuleset>();
        private readonly ConcurrentDictionary<string, (long Length, DateTime Written, string Hash)> hashes = new ConcurrentDictionary<string, (long, DateTime, string)>();
        private readonly ConcurrentDictionary<string, string> loadedAssemblyHashes = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, string?> loadedAssemblyLocations = buildLoadedAssemblyCache();
        private readonly IBindable<APIState> apiState = new Bindable<APIState>();

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private RulesetStore rulesets { get; set; } = null!;

        [Resolved]
        private Bindable<RulesetInfo> ruleset { get; set; } = null!;

        private bool fetched;
        private INotificationOverlay? notifications;
        private Action? openDialogAction;
        private readonly HashSet<string> alertedFailedAssemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string? lastOutdatedSummaryKey;
        private string? lastSelectedShortName;
        private string? lastSelectedAlertKey;

        [BackgroundDependencyLoader]
        private void load()
        {
            apiState.BindTo(api.State);
            Current = this;
        }

        /// <summary>The game's instance, for the few places outside the component tree that need a ruleset's server id.</summary>
        public static SomtumCustomRulesets? Current { get; private set; }

        /// <summary>
        /// A ruleset's id on the server, for multiplayer, playlists and spectating: osu!'s own id, or a custom ruleset's id when
        /// the loaded file is the one the server pinned; -1 otherwise (it can't be played online).
        /// </summary>
        public static int ServerIdOf(IRulesetInfo ruleset)
        {
            if (ruleset.IsLegacyRuleset() || ruleset.IsSpecialRuleset())
                return ruleset.OnlineID;

            try
            {
                return Current?.Submittable(ruleset)?.ID ?? -1;
            }
            catch (InvalidOperationException)
            {
                return -1; // the list was changing: as if not ranked, this once
            }
        }

        /// <summary>
        /// Whether a play in <paramref name="ruleset"/> is streamed to the spectator server: osu!'s rulesets, RX/AP, and a custom
        /// ruleset the server ranks when its pinned file is the one loaded (the server loads that same file).
        /// </summary>
        public static bool IsSpectatable(RulesetInfo ruleset)
            => ruleset.IsLegacyRuleset() || ruleset.IsSpecialRuleset() || ServerIdOf(ruleset) >= 0;

        /// <summary>The ruleset here for a server ruleset id (osu!'s or a custom one's), or null when it isn't loaded here.</summary>
        public static RulesetInfo? Resolve(RulesetStore store, int id)
            => store.AvailableRulesets.FirstOrDefault(r => (r.IsLegacyRuleset() || r.IsSpecialRuleset()) && r.OnlineID == id) ?? Current?.LocalRulesetFor(id);

        /// <summary>The server's entry for custom ruleset <paramref name="id"/>, or null.</summary>
        public APISomtumCustomRuleset? EntryFor(int id) => available.FirstOrDefault(r => r.ID == id);

        /// <summary>The ruleset here for the server's custom ruleset id <paramref name="id"/>, when its pinned file is loaded.</summary>
        public RulesetInfo? LocalRulesetFor(int id)
        {
            try
            {
                return rulesets.AvailableRulesets.FirstOrDefault(r => !r.IsLegacyRuleset() && !r.IsSpecialRuleset() && Submittable(r)?.ID == id);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>
        /// Resolves a server custom ruleset slug (or <c>slug:relax</c> / <c>slug:autopilot</c>) to an installed local
        /// <see cref="RulesetInfo"/>, or null when it is not a custom ruleset or not installed locally.
        /// </summary>
        public RulesetInfo? LocalRulesetForSlug(string? slugOrVariant, out string? bareSlug)
        {
            bareSlug = null;

            if (string.IsNullOrWhiteSpace(slugOrVariant))
                return null;

            int colon = slugOrVariant.IndexOf(':');
            string candidate = colon >= 0 ? slugOrVariant[..colon] : slugOrVariant;

            try
            {
                var entry = available.FirstOrDefault(r => string.Equals(r.Slug, candidate, StringComparison.OrdinalIgnoreCase));
                if (entry == null)
                    return null;

                bareSlug = entry.Slug;
                return rulesets.AvailableRulesets.FirstOrDefault(r => !r.IsLegacyRuleset() && !r.IsSpecialRuleset() && string.Equals(AssemblyOf(r), entry.Assembly, StringComparison.OrdinalIgnoreCase));
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>
        /// Connects the game's notification overlay and Custom rulesets dialog once <see cref="OsuGame"/> creates them,
        /// alerting the player about broken/incompatible DLLs, outdated ranked rulesets, or unsubmittable selections.
        /// </summary>
        public void AttachNotifications(INotificationOverlay? overlay, Action? openDialog = null)
        {
            notifications = overlay;
            openDialogAction = openDialog;

            RulesetStore.RulesetFailed -= onRulesetFailed;
            RulesetStore.RulesetFailed += onRulesetFailed;

            Schedule(() =>
            {
                notifyFailedRulesets();
                if (fetched)
                    notifyOutdatedRulesets();
                checkSelectedRuleset();
            });
        }

        /// <summary>
        /// Explains why a score in <paramref name="target"/> cannot be submitted right now, or null when it can submit
        /// (or when <paramref name="target"/> is an official/special ruleset or not on a TomYum server).
        /// </summary>
        public string? SubmissionProblem(IRulesetInfo? target, bool includeLoadingState = false)
        {
            if (target == null || target.IsLegacyRuleset() || target.IsSpecialRuleset())
                return null;

            if (!TumThaiClient.IsTomYumServer)
                return null;

            string? assembly = AssemblyOf(target);
            if (assembly != null && RulesetStore.FailedAssemblies.ContainsKey(assembly))
                return $@"{target.Name} is invalid or incompatible with this TumThai build — scores cannot be submitted.";

            if (!fetched)
            {
                return includeLoadingState && apiState.Value == APIState.Online
                    ? $@"{target.Name} hasn't been checked against the server's ranked custom rulesets yet — wait a moment and retry."
                    : null;
            }

            if (Submittable(target) != null)
                return null;

            var entry = Find(target);
            if (entry == null)
                return $@"{target.Name} is not a ranked custom ruleset on this server — scores will not be submitted.";

            return StateOf(entry) switch
            {
                CustomRulesetState.UpdateAvailable =>
                    $@"{entry.Name} is out of date{(string.IsNullOrWhiteSpace(entry.Version) ? string.Empty : $@" (server ranks {entry.Version})")} — scores will not be submitted. Update it in Settings > Custom rulesets.",
                CustomRulesetState.RestartToUpdate or CustomRulesetState.RestartToLoad =>
                    $@"{entry.Name} has a pending update — restart TumThai so scores can be submitted.",
                CustomRulesetState.RestartToRemove =>
                    $@"{entry.Name} is marked for removal — scores will not be submitted.",
                CustomRulesetState.Broken =>
                    $@"{entry.Name} failed to load properly on this TumThai version — scores will not be submitted.",
                _ =>
                    $@"{entry.Name} does not match the version ranked by this server — update it in Settings > Custom rulesets.",
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            apiState.BindValueChanged(state =>
            {
                if (state.NewValue == APIState.Online && !fetched)
                    Refresh();
            }, true);
            ruleset.BindValueChanged(_ => Schedule(checkSelectedRuleset), true);
        }

        /// <summary>Reads the server's list again.</summary>
        public void Refresh()
        {
            // a server that isn't TomYum has no custom rulesets to offer.
            if (!TumThaiClient.IsTomYumServer)
                return;

            var request = new GetSomtumCustomRulesetsRequest();
            request.Success += response =>
            {
                var valid = response.Rulesets.Where(r => r.ID > 0 && r.Assembly.Length > 0 && r.Sha256.Length == 64).ToList();

                // Pre-warm SHA-256 hashes of any loaded custom ruleset DLLs on a background thread so the update thread never blocks on disk I/O.
                Task.Run(() =>
                {
                    foreach (var entry in valid)
                        _ = LoadedHash(entry);
                }).ContinueWith(_ => Schedule(() =>
                {
                    fetched = true;

                    if (!entriesEqual(available, valid))
                    {
                        available.Clear();
                        available.AddRange(valid);
                    }

                    Refreshed?.Invoke();
                    notifyFailedRulesets();
                    notifyOutdatedRulesets();
                    checkSelectedRuleset();
                }));
            };
            api.Queue(request);
        }

        /// <summary>The server's entry for a ruleset (by its assembly), or null when the server doesn't rank it.</summary>
        public APISomtumCustomRuleset? Find(IRulesetInfo ruleset)
        {
            string? assembly = AssemblyOf(ruleset);
            return assembly == null ? null : available.FirstOrDefault(r => string.Equals(r.Assembly, assembly, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// The server's entry for a ruleset when its play can submit (the loaded file is the pinned one), or null.
        /// </summary>
        public APISomtumCustomRuleset? Submittable(IRulesetInfo ruleset)
        {
            var entry = Find(ruleset);
            return entry != null && string.Equals(LoadedHash(entry), entry.Sha256, StringComparison.OrdinalIgnoreCase) ? entry : null;
        }

        /// <summary>Where a ruleset stands here, for Settings.</summary>
        public CustomRulesetState StateOf(APISomtumCustomRuleset entry)
        {
            string path = pathFor(entry);
            if (File.Exists(path + update_suffix))
                return CustomRulesetState.RestartToUpdate;
            if (File.Exists(path + delete_suffix))
                return CustomRulesetState.RestartToRemove;

            string? loaded = LoadedHash(entry);
            if (loaded != null && RulesetStore.FailedAssemblies.ContainsKey(entry.Assembly))
                return CustomRulesetState.Broken;
            if (loaded != null)
                return string.Equals(loaded, entry.Sha256, StringComparison.OrdinalIgnoreCase) ? CustomRulesetState.Installed : CustomRulesetState.UpdateAvailable;

            return File.Exists(path) ? CustomRulesetState.RestartToLoad : CustomRulesetState.NotInstalled;
        }

        /// <summary>The SHA-256 of the file the ruleset was loaded from this session, or null when it isn't loaded.</summary>
        public string? LoadedHash(APISomtumCustomRuleset entry)
        {
            if (loadedAssemblyHashes.TryGetValue(entry.Assembly, out string? cachedHash))
                return cachedHash;

            if (!loadedAssemblyLocations.TryGetValue(entry.Assembly, out string? location))
            {
                var assembly = AppDomain.CurrentDomain.GetAssemblies()
                                        .FirstOrDefault(a => string.Equals(a.GetName().Name, entry.Assembly, StringComparison.OrdinalIgnoreCase));
                location = assembly == null ? null : SafeAssemblyLocation(assembly);
                loadedAssemblyLocations[entry.Assembly] = location;
            }

            if (string.IsNullOrEmpty(location) || !File.Exists(location))
                return null;

            string hash = hashOf(location);
            loadedAssemblyHashes[entry.Assembly] = hash;
            return hash;
        }

        /// <summary>
        /// Downloads the pinned file and checks it. A ruleset that isn't loaded is loaded at once (true: no restart); a
        /// loaded one is replaced on the next start (Windows keeps a loaded DLL locked).
        /// </summary>
        public Task<bool> InstallAsync(APISomtumCustomRuleset entry, CancellationToken cancellationToken = default)
            => InstallAsync(entry, cancellationToken, null);

        internal bool IsInstalling(APISomtumCustomRuleset entry) => installing.ContainsKey(pathFor(entry));

        internal async Task<bool> InstallAsync(APISomtumCustomRuleset entry, CancellationToken cancellationToken, IProgress<double>? progress)
        {
            string path = pathFor(entry);
            // The setup browser, Settings and spectating all share the same temporary download.
            if (!installing.TryAdd(path, 0))
                throw new InvalidOperationException($@"{entry.Name} is already downloading.");

            string download = path + @".download";
            try
            {
                Schedule(() => Refreshed?.Invoke());
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);

                using (var response = await http.GetAsync(entry.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    using var file = File.Create(download);
                    await CopyDownloadAsync(source, file, response.Content.Headers.ContentLength ?? entry.Size, progress, cancellationToken).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
                return installDownloaded(entry, path, download);
            }
            finally
            {
                try
                {
                    if (File.Exists(download))
                        File.Delete(download);
                }
                finally
                {
                    installing.TryRemove(path, out _);
                    Schedule(() => Refreshed?.Invoke());
                }
            }
        }

        internal static async Task CopyDownloadAsync(Stream input, Stream output, long size, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            if (progress == null || size <= 0)
            {
                await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                return;
            }

            byte[] buffer = new byte[65536];
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                total += read;
                progress.Report(Math.Min(1, (double)total / size));
            }
        }

        private bool installDownloaded(APISomtumCustomRuleset entry, string path, string download)
        {
            string hash = hashOf(download, cached: false);
            if (!string.Equals(hash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($@"The downloaded {entry.Name} isn't the file the server pinned. Try again later.");

            File.Delete(path + delete_suffix);
            if (LoadedHash(entry) != null)
            {
                File.Move(download, path + update_suffix, true);
                return false;
            }

            File.Move(download, path, true);

            // Seed the hash cache on this background thread so the update thread never re-hashes the DLL after install.
            string lowerHash = hash.ToLowerInvariant();
            var movedInfo = new FileInfo(path);
            hashes[path] = (movedInfo.Length, movedInfo.LastWriteTimeUtc, lowerHash);

            try
            {
                bool added = rulesets.LoadAdditionalRuleset(path) != null;
                if (added)
                {
                    loadedAssemblyLocations[entry.Assembly] = path;
                    loadedAssemblyHashes[entry.Assembly] = lowerHash;
                }

                return added;
            }
            catch (Exception e)
            {
                Logger.Error(e, $@"Couldn't load the {entry.Name} ruleset now: it loads the next time TumThai starts");
                return false;
            }
        }

        /// <summary>
        /// Removes the ruleset: its file now if it isn't loaded, on the next start if it is; either way it leaves the ruleset
        /// list at once (the game moves to osu! if it was on it). From the update thread.
        /// </summary>
        public void Remove(APISomtumCustomRuleset entry)
        {
            string path = pathFor(entry);
            File.Delete(path + update_suffix);
            if (LoadedHash(entry) != null)
                File.WriteAllText(path + delete_suffix, string.Empty);
            else
                File.Delete(path);

            var loaded = rulesets.AvailableRulesets.FirstOrDefault(r => string.Equals(AssemblyOf(r), entry.Assembly, StringComparison.OrdinalIgnoreCase));
            if (loaded != null)
            {
                if (ruleset.Value?.ShortName == loaded.ShortName)
                    ruleset.Value = rulesets.AvailableRulesets.First(r => r.ShortName != loaded.ShortName);
                rulesets.HideRuleset(loaded.ShortName);
            }

            Refreshed?.Invoke();
        }

        /// <summary>Undoes a removal that waits for the next start: the ruleset is back in the list.</summary>
        public void CancelRemoval(APISomtumCustomRuleset entry)
        {
            File.Delete(pathFor(entry) + delete_suffix);

            try
            {
                var loaded = AppDomain.CurrentDomain.GetAssemblies()
                                      .FirstOrDefault(a => string.Equals(a.GetName().Name, entry.Assembly, StringComparison.OrdinalIgnoreCase));
                var type = loaded?.GetTypes().FirstOrDefault(t => t.IsPublic && t.IsSubclassOf(typeof(Ruleset)));
                if (type != null && Activator.CreateInstance(type) is Ruleset instance)
                    rulesets.UnhideRuleset(instance.RulesetInfo.ShortName);
            }
            catch (Exception e)
            {
                Logger.Error(e, $@"Couldn't put the {entry.Name} ruleset back in the list: it's back after a restart");
            }

            Refreshed?.Invoke();
        }

        /// <summary>Whether two custom ruleset API entries carry identical display and file metadata.</summary>
        public static bool EntryEquals(APISomtumCustomRuleset a, APISomtumCustomRuleset b) =>
            a.ID == b.ID
            && a.Size == b.Size
            && string.Equals(a.Slug, b.Slug, StringComparison.Ordinal)
            && string.Equals(a.Name, b.Name, StringComparison.Ordinal)
            && string.Equals(a.Assembly, b.Assembly, StringComparison.Ordinal)
            && string.Equals(a.Description, b.Description, StringComparison.Ordinal)
            && string.Equals(a.Icon, b.Icon, StringComparison.Ordinal)
            && string.Equals(a.Version, b.Version, StringComparison.Ordinal)
            && string.Equals(a.DownloadUrl, b.DownloadUrl, StringComparison.Ordinal)
            && string.Equals(a.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Ranking, b.Ranking, StringComparison.Ordinal);

        private static bool entriesEqual(IReadOnlyList<APISomtumCustomRuleset> a, IReadOnlyList<APISomtumCustomRuleset> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!EntryEquals(a[i], b[i]))
                    return false;
            }

            return true;
        }

        /// <summary>The assembly a ruleset is in (from its instantiation info), or null.</summary>
        public static string? AssemblyOf(IRulesetInfo ruleset)
        {
            string[] parts = ruleset.InstantiationInfo.Split(',');
            return parts.Length > 1 ? parts[1].Trim() : null;
        }

        /// <summary>Populates <see cref="Available"/> in unit tests without hitting the API.</summary>
        internal void LoadRulesetsForTest(System.Collections.Generic.IEnumerable<APISomtumCustomRuleset> entries)
        {
            fetched = true;
            available.Clear();
            available.AddRange(entries);
        }

        /// <summary>
        /// Does what Settings left for the next start, before the rulesets are loaded: <c>x.dll.update</c> replaces
        /// <c>x.dll</c>, and <c>x.dll.delete</c> removes it.
        /// </summary>
        public static void ApplyPending(string rulesetDirectory)
        {
            if (!Directory.Exists(rulesetDirectory))
                return;

            foreach (string pending in Directory.GetFiles(rulesetDirectory, @"*.dll" + update_suffix))
            {
                try
                {
                    File.Move(pending, pending[..^update_suffix.Length], true);
                }
                catch (Exception e)
                {
                    Logger.Error(e, $@"Couldn't update the ruleset {Path.GetFileName(pending)}");
                }
            }

            foreach (string pending in Directory.GetFiles(rulesetDirectory, @"*.dll" + delete_suffix))
            {
                try
                {
                    File.Delete(pending[..^delete_suffix.Length]);
                    File.Delete(pending);
                }
                catch (Exception e)
                {
                    Logger.Error(e, $@"Couldn't remove the ruleset {Path.GetFileName(pending)}");
                }
            }

            foreach (string dll in Directory.GetFiles(rulesetDirectory, @"*.dll"))
            {
                string fileName = Path.GetFileName(dll);
                if (!KnownBrokenRulesetFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                    continue;

                try
                {
                    Logger.Log($@"Disabling incompatible custom ruleset {fileName} before loading.", level: LogLevel.Important);
                    File.Move(dll, dll + broken_suffix, true);
                    DisabledBrokenFiles[Path.GetFileNameWithoutExtension(fileName)] = true;
                }
                catch (Exception e)
                {
                    Logger.Error(e, $@"Couldn't disable incompatible ruleset {fileName}");
                }
            }
        }

        private string pathFor(APISomtumCustomRuleset entry) =>
            storage.GetFullPath(Path.Combine(@"rulesets", Path.GetFileName(entry.Assembly) + @".dll"));

        private string hashOf(string path, bool cached = true)
        {
            var info = new FileInfo(path);
            if (cached && hashes.TryGetValue(path, out var known) && known.Length == info.Length && known.Written == info.LastWriteTimeUtc)
                return known.Hash;

            using var stream = File.OpenRead(path);
            string hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (cached)
                hashes[path] = (info.Length, info.LastWriteTimeUtc, hash);
            return hash;
        }

        private void onRulesetFailed(string failedName) => Schedule(notifyFailedRulesets);

        private void notifyFailedRulesets()
        {
            if (notifications == null)
                return;

            var newFailures = RulesetStore.FailedAssemblies.Keys
                                          .Concat(DisabledBrokenFiles.Keys)
                                          .Where(name => !string.IsNullOrWhiteSpace(name) && alertedFailedAssemblies.Add(name))
                                          .Select(friendlyAssemblyName)
                                          .Distinct(StringComparer.OrdinalIgnoreCase)
                                          .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                                          .ToList();

            if (newFailures.Count == 0)
                return;

            string names = string.Join(@", ", newFailures);
            postWarningNotification($@"Invalid or incompatible custom ruleset could not be loaded: {names}. Scores cannot be submitted with broken rulesets (click to manage).");
        }

        private void notifyOutdatedRulesets()
        {
            if (notifications == null || !fetched)
                return;

            var outdated = available.Where(entry => StateOf(entry) == CustomRulesetState.UpdateAvailable)
                                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                                    .ToList();

            if (outdated.Count == 0)
            {
                lastOutdatedSummaryKey = null;
                return;
            }

            string summaryKey = string.Join(@"|", outdated.Select(e => $@"{e.Slug}:{e.Sha256}"));
            if (summaryKey == lastOutdatedSummaryKey)
                return;

            lastOutdatedSummaryKey = summaryKey;
            string names = string.Join(@", ", outdated.Select(e => string.IsNullOrWhiteSpace(e.Version) ? e.Name : $@"{e.Name} ({e.Version})"));
            postWarningNotification($@"Custom ruleset update available: {names}. Outdated custom rulesets cannot submit scores — click to update.");
        }

        private void checkSelectedRuleset()
        {
            if (notifications == null)
                return;

            var current = ruleset.Value;
            string? shortName = current?.ShortName;

            if (shortName != lastSelectedShortName)
            {
                lastSelectedShortName = shortName;
                lastSelectedAlertKey = null;
            }

            string? problem = SubmissionProblem(current);
            if (string.IsNullOrEmpty(problem))
                return;

            string key = $@"{shortName}:{problem}";
            if (key == lastSelectedAlertKey)
                return;

            lastSelectedAlertKey = key;
            postWarningNotification(problem);
        }

        private void postWarningNotification(string text)
        {
            if (notifications == null)
                return;

            notifications.Post(new SimpleNotification
            {
                Text = text,
                Icon = FontAwesome.Solid.ExclamationTriangle,
                Activated = () =>
                {
                    openDialogAction?.Invoke();
                    return true;
                },
            });
        }

        private string friendlyAssemblyName(string assemblyOrName)
        {
            var entry = available.FirstOrDefault(r => string.Equals(r.Assembly, assemblyOrName, StringComparison.OrdinalIgnoreCase));
            if (entry != null)
                return entry.Name;

            const string prefix = @"osu.Game.Rulesets.";
            return assemblyOrName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? assemblyOrName[prefix.Length..]
                : assemblyOrName;
        }

        private static ConcurrentDictionary<string, string?> buildLoadedAssemblyCache()
        {
            var dict = new ConcurrentDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

            AppDomain.CurrentDomain.AssemblyLoad += (_, args) =>
            {
                string? name = args.LoadedAssembly.GetName().Name;
                if (!string.IsNullOrEmpty(name))
                    dict[name] = SafeAssemblyLocation(args.LoadedAssembly);
            };

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string? name = asm.GetName().Name;
                if (!string.IsNullOrEmpty(name))
                    dict[name] = SafeAssemblyLocation(asm);
            }

            return dict;
        }

        private static string? SafeAssemblyLocation(Assembly assembly)
        {
            try
            {
                return assembly.IsDynamic ? null : assembly.Location;
            }
            catch
            {
                return null;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            RulesetStore.RulesetFailed -= onRulesetFailed;
            if (Current == this)
                Current = null;
        }
    }

    /// <summary>TumThai: where a custom ruleset stands on this computer.</summary>
    public enum CustomRulesetState
    {
        NotInstalled,
        Installed,
        UpdateAvailable,
        RestartToLoad,
        RestartToUpdate,
        RestartToRemove,

        /// <summary>Loaded, but it failed to load or run: built for another lazer version.</summary>
        Broken,
    }
}
