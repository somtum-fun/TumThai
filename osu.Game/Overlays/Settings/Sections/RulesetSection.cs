// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Localisation;
using osu.Game.Rulesets;

namespace osu.Game.Overlays.Settings.Sections
{
    public partial class RulesetSection : SettingsSection
    {
        private readonly Ruleset ruleset;

        public RulesetInfo RulesetInfo => ruleset.RulesetInfo;

        public RulesetSection(Ruleset ruleset, SettingsSubsection section)
            : this(ruleset, section, null)
        {
        }

        public RulesetSection(Ruleset ruleset, SettingsSubsection? section, Action? openKeyBindings)
        {
            UseSmallerSidebarButton = true;

            this.ruleset = ruleset;

            if (section != null)
                Add(section);

            if (openKeyBindings != null && ruleset.GameplayVariants.Any(v => ruleset.GetDefaultKeyBindings(v).Any()))
                Add(new RulesetKeyBindingsShortcutSubsection(ruleset.RulesetInfo, openKeyBindings));
        }

        public override LocalisableString Header => ruleset.RulesetInfo.Name;

        public override Drawable CreateIcon() => ruleset.CreateIcon();

        private partial class RulesetKeyBindingsShortcutSubsection : SettingsSubsection
        {
            private readonly RulesetInfo rulesetInfo;

            protected override LocalisableString Header => BindingSettingsStrings.ShortcutAndGameplayBindings;

            public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[]
            {
                @"keybindings",
                @"controls",
                @"keyboard",
                @"keys",
                @"buttons",
                rulesetInfo.Name,
                rulesetInfo.ShortName,
            });

            public RulesetKeyBindingsShortcutSubsection(RulesetInfo rulesetInfo, Action openKeyBindings)
            {
                this.rulesetInfo = rulesetInfo;

                Children = new Drawable[]
                {
                    new SettingsButtonV2
                    {
                        Text = LocalisableString.Interpolate($@"{BindingSettingsStrings.Configure}..."),
                        TooltipText = BindingSettingsStrings.ChangeBindingsButton,
                        Action = openKeyBindings,
                    },
                };
            }
        }
    }
}
