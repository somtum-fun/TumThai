// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Configuration.Tracking;
using osu.Framework.Development;
using osu.Framework.Extensions;
using osu.Game.Configuration;
using osu.Game.Database;

namespace osu.Game.Rulesets.Configuration
{
    internal interface ICustomRulesetScrollSpeedConfig
    {
        bool HasAdjustableScrollSpeed { get; }

        bool TryAdjustScrollSpeed(int direction, string shortcut, out SettingDescription description);
    }

    public abstract class RulesetConfigManager<TLookup> : ConfigManager<TLookup>, IRulesetConfigManager, ICustomRulesetScrollSpeedConfig
        where TLookup : struct, Enum
    {
        private readonly RealmAccess realm;

        private readonly int variant;

        private Dictionary<string, string> databasedSettings = new Dictionary<string, string>(StringComparer.Ordinal);

        private readonly List<RealmRulesetSetting> pendingDefaultInserts = new List<RealmRulesetSetting>();

        private bool isInitialisingDefaults;

        private readonly string rulesetName;

        protected RulesetConfigManager(SettingsStore store, RulesetInfo ruleset, int? variant = null)
        {
            realm = store?.Realm;

            rulesetName = ruleset.ShortName;

            this.variant = variant ?? 0;

            Load();

            isInitialisingDefaults = true;

            try
            {
                InitialiseDefaults();
            }
            finally
            {
                isInitialisingDefaults = false;
            }

            flushPendingDefaultInserts();
        }

        protected override void PerformLoad()
        {
            if (realm != null)
            {
                // Detach key/value strings inside realm.Run so RulesetConfigManager can be constructed safely on background threads too.
                databasedSettings = realm.Run(r => r.All<RealmRulesetSetting>()
                                                    .Where(b => b.RulesetName == rulesetName && b.Variant == variant)
                                                    .ToList()
                                                    .ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal));
            }
        }

        private readonly HashSet<TLookup> pendingWrites = new HashSet<TLookup>();

        protected override bool PerformSave()
        {
            TLookup[] changed;

            lock (pendingWrites)
            {
                changed = pendingWrites.ToArray();
                pendingWrites.Clear();
            }

            if (!changed.Any())
                return true;

            void writeChanges(Realms.Realm r)
            {
                foreach (var c in changed)
                {
                    string key = c.ToString();
                    string val = ConfigStore[c].ToString(CultureInfo.InvariantCulture);
                    var setting = r.All<RealmRulesetSetting>().FirstOrDefault(s => s.RulesetName == rulesetName && s.Variant == variant && s.Key == key);

                    if (setting != null)
                        setting.Value = val;
                    else
                    {
                        r.Add(new RealmRulesetSetting
                        {
                            Key = key,
                            Value = val,
                            RulesetName = rulesetName,
                            Variant = variant,
                        });
                    }
                }
            }

            if (realm != null)
            {
                if (ThreadSafety.IsUpdateThread)
                    realm.WriteAsync(writeChanges);
                else
                    realm.Write(writeChanges);
            }

            return true;
        }

        protected override void AddBindable<TBindable>(TLookup lookup, Bindable<TBindable> bindable)
        {
            base.AddBindable(lookup, bindable);

            string key = lookup.ToString();

            if (databasedSettings.TryGetValue(key, out string existingValue))
            {
                bindable.Parse(existingValue, CultureInfo.InvariantCulture);
            }
            else
            {
                string defaultValue = bindable.ToString(CultureInfo.InvariantCulture);
                var setting = new RealmRulesetSetting
                {
                    Key = key,
                    Value = defaultValue,
                    RulesetName = rulesetName,
                    Variant = variant,
                };

                databasedSettings[key] = defaultValue;

                if (isInitialisingDefaults)
                {
                    pendingDefaultInserts.Add(setting);
                }
                else if (realm != null)
                {
                    if (ThreadSafety.IsUpdateThread)
                        realm.WriteAsync(r => r.Add(setting));
                    else
                        realm.Write(r => r.Add(setting));
                }
            }

            bindable.ValueChanged += _ =>
            {
                lock (pendingWrites)
                    pendingWrites.Add(lookup);
            };
        }

        private void flushPendingDefaultInserts()
        {
            if (pendingDefaultInserts.Count == 0 || realm == null)
            {
                pendingDefaultInserts.Clear();
                return;
            }

            var toInsert = pendingDefaultInserts.ToArray();
            pendingDefaultInserts.Clear();

            void insertAll(Realms.Realm r)
            {
                foreach (var setting in toInsert)
                {
                    if (!r.All<RealmRulesetSetting>().Any(s => s.RulesetName == setting.RulesetName && s.Variant == setting.Variant && s.Key == setting.Key))
                        r.Add(setting);
                }
            }

            if (ThreadSafety.IsUpdateThread)
                realm.WriteAsync(insertAll);
            else
                realm.Write(insertAll);
        }

        bool ICustomRulesetScrollSpeedConfig.HasAdjustableScrollSpeed => tryGetSpaceApproachRateBindable() != null;

        bool ICustomRulesetScrollSpeedConfig.TryAdjustScrollSpeed(int direction, string shortcut, out SettingDescription description)
        {
            var bindable = tryGetSpaceApproachRateBindable();

            if (bindable == null || bindable.Disabled)
            {
                description = null;
                return false;
            }

            float step = bindable.Precision > 0 ? bindable.Precision : 1f;
            bindable.Value = Math.Clamp(bindable.Value + direction * step, bindable.MinValue, bindable.MaxValue);
            description = new SettingDescription(
                rawValue: bindable.Value,
                name: "Approach Rate",
                value: $"{bindable.Value:0.#} m/s",
                shortcut: shortcut);
            return true;
        }

        private BindableNumber<float> tryGetSpaceApproachRateBindable()
        {
            if (!string.Equals(rulesetName, "osuspaceruleset", StringComparison.OrdinalIgnoreCase))
                return null;

            if (!Enum.TryParse<TLookup>("approachRate", ignoreCase: true, out var key))
                return null;

            return ConfigStore.TryGetValue(key, out var bindable) ? bindable as BindableNumber<float> : null;
        }
    }
}
