// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Development;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Rulesets.Configuration;

namespace osu.Game.Rulesets
{
    public partial class RulesetConfigCache : Component, IRulesetConfigCache
    {
        private readonly RealmAccess realm;
        private readonly RulesetStore rulesets;

        private readonly Dictionary<string, IRulesetConfigManager?> configCache = new Dictionary<string, IRulesetConfigManager?>();

        public RulesetConfigCache(RealmAccess realm, RulesetStore rulesets)
        {
            this.realm = realm;
            this.rulesets = rulesets;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var settingsStore = new SettingsStore(realm);

            // let's keep things simple for now and just retrieve all the required configs at startup..
            lock (configCache)
            {
                foreach (var ruleset in rulesets.AvailableRulesets)
                {
                    if (string.IsNullOrEmpty(ruleset.ShortName))
                        continue;

                    configCache[ruleset.ShortName] = ruleset.CreateInstance().CreateConfig(settingsStore);
                }
            }

            // TumThai: a ruleset installed while the game runs gets its config built off the update thread.
            rulesets.RulesetAdded += onRulesetAdded;
        }

        private void onRulesetAdded(RulesetInfo ruleset)
        {
            if (string.IsNullOrEmpty(ruleset.ShortName))
                return;

            lock (configCache)
            {
                if (configCache.ContainsKey(ruleset.ShortName))
                    return;
            }

            void buildConfig()
            {
                try
                {
                    var created = ruleset.CreateInstance().CreateConfig(new SettingsStore(realm));

                    lock (configCache)
                    {
                        if (!configCache.TryAdd(ruleset.ShortName, created))
                            created?.Dispose();
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, $@"Failed to initialise config for ruleset {ruleset.ShortName}");
                }
            }

            if (ThreadSafety.IsUpdateThread)
                Task.Run(buildConfig);
            else
                buildConfig();
        }

        public IRulesetConfigManager? GetConfigFor(Ruleset ruleset)
        {
            if (!IsLoaded)
                throw new InvalidOperationException($@"Cannot retrieve {nameof(IRulesetConfigManager)} before {nameof(RulesetConfigCache)} has loaded");

            lock (configCache)
            {
                // TumThai: a ruleset added while the game runs, asked for before its background config finished.
                if (!configCache.ContainsKey(ruleset.RulesetInfo.ShortName) && !ruleset.RulesetInfo.IsLegacyRuleset()
                    && rulesets.AvailableRulesets.Any(r => r.ShortName == ruleset.RulesetInfo.ShortName))
                    configCache[ruleset.RulesetInfo.ShortName] = ruleset.CreateConfig(new SettingsStore(realm));

                if (!configCache.TryGetValue(ruleset.RulesetInfo.ShortName, out var config))
                    throw new InvalidOperationException($@"Attempted to retrieve {nameof(IRulesetConfigManager)} for an unavailable ruleset {ruleset.GetDisplayString()}");

                return config;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            rulesets.RulesetAdded -= onRulesetAdded;

            // ensures any potential database operations are finalised before game destruction.
            lock (configCache)
            {
                foreach (var c in configCache.Values)
                    c?.Dispose();
            }
        }
    }
}
