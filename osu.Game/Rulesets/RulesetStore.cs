// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using osu.Framework;
using osu.Framework.Logging;
using osu.Framework.Platform;

namespace osu.Game.Rulesets
{
    public abstract class RulesetStore : IDisposable, IRulesetStore
    {
        private const string ruleset_library_prefix = @"osu.Game.Rulesets";

        protected readonly Dictionary<Assembly, Type> LoadedAssemblies = new Dictionary<Assembly, Type>();
        protected readonly HashSet<Assembly> UserRulesetAssemblies = new HashSet<Assembly>();
        protected readonly Storage? RulesetStorage;

        /// <summary>
        /// All available rulesets.
        /// </summary>
        public abstract IEnumerable<RulesetInfo> AvailableRulesets { get; }

        protected RulesetStore(Storage? storage = null)
        {
            // On android in release configuration assemblies are loaded from the apk directly into memory.
            // We cannot read assemblies from cwd, so should check loaded assemblies instead.
            loadFromAppDomain();

            // This check prevents Android from attempting to load the rulesets from disk,
            // as the underlying path "AppContext.BaseDirectory" returns an empty string on Android.
            // See https://github.com/xamarin/xamarin-android/issues/3489.
            if (!string.IsNullOrEmpty(RuntimeInfo.StartupDirectory))
                loadFromDisk();

            // the event handler contains code for resolving dependency on the game assembly for rulesets located outside the base game directory.
            // It needs to be attached to the assembly lookup event before the actual call to loadUserRulesets() else rulesets located out of the base game directory will fail
            // to load as unable to locate the game core assembly.
            AppDomain.CurrentDomain.AssemblyResolve += resolveRulesetDependencyAssembly;

            RulesetStorage = storage?.GetStorageForDirectory(@"rulesets");
            if (RulesetStorage != null)
            {
                // TumThai: custom ruleset updates and removals Settings left for this start.
                Online.SomtumCustomRulesets.ApplyPending(RulesetStorage.GetFullPath(@"."));
                loadUserRulesets(RulesetStorage);
            }
        }

        /// <summary>
        /// Retrieve a ruleset using a known ID.
        /// </summary>
        /// <param name="id">The ruleset's internal ID.</param>
        /// <returns>A ruleset, if available, else null.</returns>
        public RulesetInfo? GetRuleset(int id) =>
            AvailableRulesets.FirstOrDefault(r => r.OnlineID == id)
            // TumThai: a custom ruleset the server ranks, by the server's id (multiplayer rooms, spectating).
            ?? (id >= 10 ? osu.Game.Online.SomtumCustomRulesets.Current?.LocalRulesetFor(id) : null);

        /// <summary>
        /// Retrieve a ruleset using a known short name.
        /// </summary>
        /// <param name="shortName">The ruleset's short name.</param>
        /// <returns>A ruleset, if available, else null.</returns>
        public RulesetInfo? GetRuleset(string shortName) => AvailableRulesets.FirstOrDefault(r => r.ShortName == shortName);

        private Assembly? resolveRulesetDependencyAssembly(object? sender, ResolveEventArgs args)
        {
            var asm = new AssemblyName(args.Name);

            // the requesting assembly may be located out of the executable's base directory, thus requiring manual resolving of its dependencies.
            // this attempts resolving the ruleset dependencies on game core and framework assemblies by returning assemblies with the same assembly name
            // already loaded in the AppDomain.
            var domainAssembly = AppDomain.CurrentDomain.GetAssemblies()
                                          // Given name is always going to be equally-or-more qualified than the assembly name.
                                          .Where(a =>
                                          {
                                              string? name = a.GetName().Name;
                                              if (name == null)
                                                  return false;

                                              return args.Name.Contains(name, StringComparison.Ordinal);
                                          }).MaxBy(a => a.GetName().Version);

            if (domainAssembly != null)
                return domainAssembly;

            return LoadedAssemblies.Keys.FirstOrDefault(a => a.FullName == asm.FullName);
        }

        /// <summary>
        /// TumThai: a ruleset added while the game runs (Settings > Custom rulesets installs one without a restart). Raised
        /// on the thread that added it: listeners schedule their work.
        /// </summary>
        public event Action<RulesetInfo>? RulesetAdded;

        protected void OnRulesetAdded(RulesetInfo ruleset) => RulesetAdded?.Invoke(ruleset);

        /// <summary>
        /// TumThai: a ruleset taken out while the game runs (Settings > Custom rulesets removes one: its file goes on the next
        /// start, as a loaded DLL is locked). Raised on the thread that took it out: listeners schedule their work.
        /// </summary>
        public event Action<RulesetInfo>? RulesetRemoved;

        protected void OnRulesetRemoved(RulesetInfo ruleset) => RulesetRemoved?.Invoke(ruleset);

        /// <summary>TumThai: takes a ruleset out of <see cref="AvailableRulesets"/> for this session. False if it wasn't in.</summary>
        public virtual bool HideRuleset(string shortName) => false;

        /// <summary>TumThai: puts back a ruleset <see cref="HideRuleset"/> took out (its removal was undone).</summary>
        public virtual bool UnhideRuleset(string shortName) => false;

        /// <summary>
        /// TumThai: the rulesets loaded while the game runs, by instantiation info. <see cref="RulesetInfo.CreateInstance"/>
        /// looks here first: a name lookup (Type.GetType) of an assembly that failed to bind earlier in the session (its DLL
        /// wasn't there at startup) keeps failing even once it's loaded.
        /// </summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type> RuntimeLoadedTypes =
            new System.Collections.Concurrent.ConcurrentDictionary<string, Type>(StringComparer.Ordinal);

        /// <summary>
        /// TumThai: loads a ruleset DLL put in the rulesets folder while the game runs, and makes it available (the
        /// toolbar and song select get it). Null when it couldn't be loaded (it's then loaded on the next start, as before).
        /// </summary>
        public virtual RulesetInfo? LoadAdditionalRuleset(string path) => null;

        /// <summary>TumThai: loads one ruleset DLL as a user ruleset; the type it brings, or null.</summary>
        protected Type? LoadUserRulesetFile(string path)
        {
            var assembly = loadRulesetFromFile(path);
            if (assembly == null)
                return null;
            UserRulesetAssemblies.Add(assembly);
            return LoadedAssemblies.TryGetValue(assembly, out var type) ? type : null;
        }

        private void loadFromAppDomain()
        {
            foreach (var ruleset in AppDomain.CurrentDomain.GetAssemblies())
            {
                string? rulesetName = ruleset.GetName().Name;

                if (rulesetName == null)
                    continue;

                if (!rulesetName.StartsWith(ruleset_library_prefix, StringComparison.InvariantCultureIgnoreCase) || rulesetName.Contains(@"Tests"))
                    continue;

                addRuleset(ruleset);
            }
        }

        private void loadUserRulesets(Storage rulesetStorage)
        {
            var rulesets = rulesetStorage.GetFiles(@".", @$"{ruleset_library_prefix}.*.dll");

            foreach (string? ruleset in rulesets.Where(f => !f.Contains(@"Tests")))
            {
                var assembly = loadRulesetFromFile(rulesetStorage.GetFullPath(ruleset));
                if (assembly != null)
                    UserRulesetAssemblies.Add(assembly);
            }
        }

        private void loadFromDisk()
        {
            try
            {
                string[] files = Directory.GetFiles(RuntimeInfo.StartupDirectory, @$"{ruleset_library_prefix}.*.dll");

                foreach (string file in files.Where(f => !Path.GetFileName(f).Contains("Tests")))
                    loadRulesetFromFile(file);
            }
            catch (Exception e)
            {
                Logger.Error(e, $"Could not load rulesets from directory {RuntimeInfo.StartupDirectory}");
            }
        }

        private Assembly? loadRulesetFromFile(string file)
        {
            string filename = Path.GetFileNameWithoutExtension(file);

            if (LoadedAssemblies.Values.Any(t => Path.GetFileNameWithoutExtension(t.Assembly.Location) == filename))
                return null;

            try
            {
                var assembly = Assembly.LoadFrom(file);
                addRuleset(assembly);
                return assembly;
            }
            catch (Exception e)
            {
                FailedAssemblies[filename] = true;
                logRulesetFailure(filename, e);
                RulesetFailed?.Invoke(filename);
            }

            return null;
        }

        private void addRuleset(Assembly assembly)
        {
            if (LoadedAssemblies.ContainsKey(assembly))
                return;

            // the same assembly may be loaded twice in the same AppDomain (currently a thing in certain Rider versions https://youtrack.jetbrains.com/issue/RIDER-48799).
            // as a failsafe, also compare by FullName.
            if (LoadedAssemblies.Any(a => a.Key.FullName == assembly.FullName))
                return;

            try
            {
                LoadedAssemblies[assembly] = assembly.GetTypes().First(t => t.IsPublic && t.IsSubclassOf(typeof(Ruleset)));
            }
            catch (Exception e)
            {
                string failedName = assembly.GetName().Name!;
                FailedAssemblies[failedName] = true;
                logRulesetFailure(failedName.Split('.').Last(), e);
                RulesetFailed?.Invoke(failedName);
            }
        }

        /// <summary>
        /// TumThai: the assemblies of rulesets that failed to load or run this session (built for another lazer version),
        /// for Settings to say so instead of showing them as installed.
        /// </summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> FailedAssemblies = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// TumThai: raised whenever a custom ruleset DLL fails to load or instantiate at startup or runtime.
        /// </summary>
        public static event Action<string>? RulesetFailed;

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected void Dispose(bool disposing)
        {
            AppDomain.CurrentDomain.AssemblyResolve -= resolveRulesetDependencyAssembly;
        }

        public static void LogRulesetFailure(RulesetInfo ruleset, Exception e)
        {
            string? assembly = osu.Game.Online.SomtumCustomRulesets.AssemblyOf(ruleset);
            if (assembly != null)
                FailedAssemblies[assembly] = true;
            logRulesetFailure(ruleset.Name, e);
            RulesetFailed?.Invoke(assembly ?? ruleset.Name);
        }

        private static void logRulesetFailure(string name, Exception exception)
        {
            Logger.Log($"An issue with ruleset \"{name}\" occurred. Please check for an update from the developer.", level: LogLevel.Error);
            Logger.Log(exception.ToString());
        }

        #region Implementation of IRulesetStore

        IRulesetInfo? IRulesetStore.GetRuleset(int id) => GetRuleset(id);
        IRulesetInfo? IRulesetStore.GetRuleset(string shortName) => GetRuleset(shortName);
        IEnumerable<IRulesetInfo> IRulesetStore.AvailableRulesets => AvailableRulesets;

        #endregion
    }
}
