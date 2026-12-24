// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Rulesets;

namespace osu.Game.Overlays.Settings.Sections.Input
{
    public partial class KeyBindingPanel : SettingsSubPanel
    {
        [Resolved(canBeNull: true)]
        private RealmKeyBindingStore? keyBindingStore { get; set; }

        private RulesetStore? rulesetStore;
        private readonly HashSet<string> addedRulesetShortNames = new HashSet<string>(StringComparer.Ordinal);

        protected override Drawable CreateHeader() => new SettingsHeader(InputSettingsStrings.KeyBindingPanelHeader, InputSettingsStrings.KeyBindingPanelDescription);

        public void ShowForRuleset(RulesetInfo rulesetInfo)
        {
            SearchTextBox.Current.SetDefault();
            Show();
            scrollToRulesetWhenLoaded(rulesetInfo.ShortName);
        }

        private void scrollToRulesetWhenLoaded(string shortName)
        {
            if (!SectionsContainer.Any())
            {
                Scheduler.Add(() => scrollToRulesetWhenLoaded(shortName));
                return;
            }

            var target = SectionsContainer.OfType<RulesetBindingsSection>()
                                          .FirstOrDefault(s => string.Equals(s.Ruleset.ShortName, shortName, StringComparison.Ordinal));
            if (target != null)
                SectionsContainer.ScrollTo(target);
        }

        [BackgroundDependencyLoader(permitNulls: true)]
        private void load(RulesetStore? rulesets)
        {
            AddSection(new GlobalKeyBindingsSection(FontAwesome.Solid.Globe, InputSettingsStrings.GlobalKeyBindingHeader)
            {
                Children = new[]
                {
                    new GlobalKeyBindingsSubsection(CommonStrings.General, GlobalActionCategory.General),
                    new GlobalKeyBindingsSubsection(InputSettingsStrings.AudioSection, GlobalActionCategory.AudioControl),
                    new GlobalKeyBindingsSubsection(InputSettingsStrings.OverlaysSection, GlobalActionCategory.Overlays),
                }
            });

            AddSection(new GlobalKeyBindingsSection(OsuIcon.GameplayC, GameplaySettingsStrings.GameplaySectionHeader)
            {
                Children = new[]
                {
                    new GlobalKeyBindingsSubsection(CommonStrings.General, GlobalActionCategory.InGame),
                    new GlobalKeyBindingsSubsection(InputSettingsStrings.ReplaySection, GlobalActionCategory.Replay),
                }
            });

            if (rulesets != null)
            {
                foreach (var ruleset in rulesets.AvailableRulesets)
                {
                    if (addedRulesetShortNames.Add(ruleset.ShortName))
                        AddSection(new RulesetBindingsSection(ruleset));
                }
            }

            AddSection(new GlobalKeyBindingsSection(OsuIcon.Beatmap, InputSettingsStrings.SongSelectSection)
            {
                Children = new[]
                {
                    new GlobalKeyBindingsSubsection(CommonStrings.General, GlobalActionCategory.SongSelect),
                }
            });

            List<KeyBindingsSubsection> rulesetEditorVariants = new List<KeyBindingsSubsection>();

            if (rulesets != null)
            {
                foreach (var ruleset in rulesets.AvailableRulesets)
                    rulesetEditorVariants.Add(new RulesetEditorBindingsSubsection(ruleset));
            }

            AddSection(new GlobalKeyBindingsSection(OsuIcon.EditorSelect, InputSettingsStrings.EditorSection)
            {
                ChildrenEnumerable = new KeyBindingsSubsection[]
                {
                    new GlobalKeyBindingsSubsection(CommonStrings.General, GlobalActionCategory.Editor),
                    new GlobalKeyBindingsSubsection(InputSettingsStrings.EditorTestPlaySection, GlobalActionCategory.EditorTestPlay),
                }.Concat(rulesetEditorVariants),
            });

            if (rulesets != null)
            {
                rulesetStore = rulesets;
                rulesetStore.RulesetAdded += onRulesetAdded;
            }
        }

        private void onRulesetAdded(RulesetInfo added) => Schedule(() => addRulesetsDynamic(new[] { added }));

        protected override void Dispose(bool isDisposing)
        {
            if (rulesetStore != null)
                rulesetStore.RulesetAdded -= onRulesetAdded;

            base.Dispose(isDisposing);
        }

        private void addRulesetsDynamic(IReadOnlyList<RulesetInfo> newRulesets)
        {
            var toAdd = newRulesets.Where(r => addedRulesetShortNames.Add(r.ShortName)).ToList();
            if (toAdd.Count == 0)
                return;

            keyBindingStore?.RegisterRulesets(toAdd);

            foreach (var ruleset in toAdd)
                AddSectionDynamic(new RulesetBindingsSection(ruleset));
        }
    }
}
