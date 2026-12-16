// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Extensions;

namespace osu.Game.Rulesets
{
    public abstract partial class RulesetSelector : TabControl<RulesetInfo>
    {
        [Resolved]
        protected RulesetStore Rulesets { get; private set; }

        protected override Dropdown<RulesetInfo> CreateDropdown() => null;

        protected virtual bool LegacyOnly => false;

        [BackgroundDependencyLoader]
        private void load()
        {
            foreach (var ruleset in Rulesets.AvailableRulesets)
            {
                if (!ruleset.IsLegacyRuleset() && LegacyOnly)
                    continue;

                try
                {
                    AddItem(ruleset);
                }
                catch (Exception e)
                {
                    RulesetStore.LogRulesetFailure(ruleset, e);
                }
            }

            // TumThai: a custom ruleset installed (or removed) while the game runs shows here (or goes) without a restart.
            Rulesets.RulesetAdded += onRulesetAdded;
            Rulesets.RulesetRemoved += onRulesetRemoved;
        }

        private void onRulesetRemoved(RulesetInfo ruleset) => Schedule(() =>
        {
            var item = Items.FirstOrDefault(r => r.ShortName == ruleset.ShortName);
            if (item != null)
                RemoveItem(item);
        });

        private void onRulesetAdded(RulesetInfo ruleset) => Schedule(() =>
        {
            if (LegacyOnly || Items.Contains(ruleset))
                return;

            try
            {
                var tab = CreateTabItem(ruleset);

                // Load textures, DllResourceStore icons, and audio samples asynchronously off the update thread
                // so installing a custom ruleset at runtime never stalls frame rendering.
                LoadComponentAsync(tab, loaded =>
                {
                    if (!LegacyOnly && !Items.Contains(ruleset))
                        AddTabItem(loaded);
                });
            }
            catch (Exception e)
            {
                RulesetStore.LogRulesetFailure(ruleset, e);
            }
        });

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (Rulesets != null)
            {
                Rulesets.RulesetAdded -= onRulesetAdded;
                Rulesets.RulesetRemoved -= onRulesetRemoved;
            }
        }
    }
}
