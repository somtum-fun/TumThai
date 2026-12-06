// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Graphics;
using osu.Game.Rulesets.Catch;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Taiko;
using osu.Framework.Bindables;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Testing;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using NUnit.Framework;
using osu.Framework.Graphics.Containers;
using osuTK;
using osu.Framework.Allocation;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneOverlayRulesetSelector : OsuTestScene
    {
        private readonly OverlayRulesetSelector selector;
        private readonly Bindable<RulesetInfo> ruleset = new Bindable<RulesetInfo>();

        public TestSceneOverlayRulesetSelector()
        {
            Add(new FillFlowContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 5),
                Children = new[]
                {
                    new ColourProvidedContainer(OverlayColourScheme.Green, selector = new OverlayRulesetSelector { Current = ruleset }),
                    new ColourProvidedContainer(OverlayColourScheme.Blue, new OverlayRulesetSelector { Current = ruleset }),
                    new ColourProvidedContainer(OverlayColourScheme.Orange, new OverlayRulesetSelector { Current = ruleset }),
                    new ColourProvidedContainer(OverlayColourScheme.Pink, new OverlayRulesetSelector { Current = ruleset }),
                    new ColourProvidedContainer(OverlayColourScheme.Purple, new OverlayRulesetSelector { Current = ruleset }),
                    new ColourProvidedContainer(OverlayColourScheme.Red, new OverlayRulesetSelector { Current = ruleset }),
                }
            });
        }

        private partial class ColourProvidedContainer : Container
        {
            [Cached]
            private readonly OverlayColourProvider colourProvider;

            public ColourProvidedContainer(OverlayColourScheme colourScheme, OverlayRulesetSelector rulesetSelector)
            {
                colourProvider = new OverlayColourProvider(colourScheme);
                AutoSizeAxes = Axes.Both;
                Add(rulesetSelector);
            }
        }

        [Test]
        public void TestSelection()
        {
            AddStep("Select osu!", () => ruleset.Value = new OsuRuleset().RulesetInfo);
            AddAssert("Check osu! selected", () => selector.Current.Value.Equals(new OsuRuleset().RulesetInfo));

            AddStep("Select mania", () => ruleset.Value = new ManiaRuleset().RulesetInfo);
            AddAssert("Check mania selected", () => selector.Current.Value.Equals(new ManiaRuleset().RulesetInfo));

            AddStep("Select taiko", () => ruleset.Value = new TaikoRuleset().RulesetInfo);
            AddAssert("Check taiko selected", () => selector.Current.Value.Equals(new TaikoRuleset().RulesetInfo));

            AddStep("Select catch", () => ruleset.Value = new CatchRuleset().RulesetInfo);
            AddAssert("Check catch selected", () => selector.Current.Value.Equals(new CatchRuleset().RulesetInfo));
        }

        [Test]
        public void TestNullAndDisabledCurrentRuleset()
        {
            OverlayRulesetSelector nullSelector = null!;
            RulesetsPopover popover = null!;
            Popover? tabPopover = null;

            AddStep("create selector and clear Current.Value", () =>
            {
                nullSelector = new OverlayRulesetSelector();
                Add(new ColourProvidedContainer(OverlayColourScheme.Green, nullSelector));
            });

            AddStep("set Current.Value to null", () => nullSelector.Current.Value = null!);

            AddAssert("RulesetsPopover with null Current.Value does not throw", () =>
            {
                popover = new RulesetsPopover(new OsuRuleset().RulesetInfo, nullSelector);
                return popover != null && nullSelector.Current.Value == null;
            });

            AddAssert("OverlayRulesetTabItem TooltipText and GetPopover do not throw when Current.Value or Value is null", () =>
            {
                var tabItems = nullSelector.ChildrenOfType<OverlayRulesetTabItem>().ToArray();
                if (tabItems.Length == 0)
                    return false;

                foreach (var item in tabItems)
                {
                    _ = item.TooltipText;
                    tabPopover ??= item.GetPopover();
                }

                var nullValueTab = new OverlayRulesetTabItem(null!, nullSelector);
                return tabPopover is RulesetsPopover
                       && string.IsNullOrEmpty(nullValueTab.TooltipText.ToString())
                       && nullValueTab.GetPopover() == null;
            });

            AddStep("disable Current and invoke RulesetMenuItem action", () =>
            {
                nullSelector.Current.Disabled = true;
                var menuItem = new RulesetMenuItem(nullSelector, new OsuRuleset().RulesetInfo, () => { });
                menuItem.Action.Value?.Invoke();
            });

            AddAssert("disabled Current.Value remains null", () => nullSelector.Current.Value == null);
        }
    }
}
