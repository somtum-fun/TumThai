// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Configuration;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.Settings.Sections.UserInterface;

namespace osu.Game.Tests.Visual.Settings
{
    [TestFixture]
    public partial class TestSceneRestartSettingsRevert : OsuManualInputManagerTestScene
    {
        private DialogOverlay dialogOverlay = null!;
        private OsuConfigManager localConfig = null!;
        private Bindable<InterfaceTheme> themeBindable = null!;
        private Bindable<bool> potatoBindable = null!;
        private Bindable<bool> ultraBindable = null!;

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            localConfig?.Dispose();
            localConfig = new OsuConfigManager(LocalStorage);

            Child = dialogOverlay = new DialogOverlay
            {
                RelativeSizeAxes = Axes.Both,
            };

            themeBindable = localConfig.GetBindable<InterfaceTheme>(OsuSetting.InterfaceTheme);
            themeBindable.Value = InterfaceTheme.TumThai;
            InterfaceThemeRestartCoordinator.EnsureRegistered(themeBindable, null, dialogOverlay, localConfig);

            potatoBindable = localConfig.GetBindable<bool>(OsuSetting.PotatoMode);
            ultraBindable = localConfig.GetBindable<bool>(OsuSetting.UltraUltimatePotatoMode);
            potatoBindable.Value = false;
            ultraBindable.Value = false;
            PotatoModeRestartCoordinator.EnsureRegistered(potatoBindable, null, dialogOverlay, localConfig);
            PotatoModeRestartCoordinator.EnsureUltraRegistered(ultraBindable, null, dialogOverlay, localConfig);
        });

        [Test]
        public void TestExtraThemeChangesBeforeCancelStillRevertToActiveTheme()
        {
            AddStep(@"change theme twice rapidly", () =>
            {
                themeBindable.Value = InterfaceTheme.OsuStable;
                themeBindable.Value = InterfaceTheme.OsuDroid;
            });

            AddUntilStep(@"single restart dialog visible", () => dialogOverlay.CurrentDialog != null);

            AddStep(@"dismiss dialog (cancel / click outside)", () => dialogOverlay.Hide());

            AddUntilStep(@"dialog dismissed", () => dialogOverlay.CurrentDialog == null);
            AddAssert(@"theme reverted all the way to initial TumThai", () => themeBindable.Value == InterfaceTheme.TumThai);
        }

        [Test]
        public void TestSelectingActiveThemeAgainAutoDismissesRestartDialog()
        {
            AddStep(@"change theme away", () => themeBindable.Value = InterfaceTheme.OsuStable);
            AddUntilStep(@"restart dialog visible", () => dialogOverlay.CurrentDialog != null);

            AddStep(@"change theme back to active TumThai", () => themeBindable.Value = InterfaceTheme.TumThai);
            AddUntilStep(@"restart dialog dismissed cleanly", () => dialogOverlay.CurrentDialog == null);
            AddAssert(@"theme remains TumThai", () => themeBindable.Value == InterfaceTheme.TumThai);
        }

        [Test]
        public void TestSimultaneousPotatoAndUltraFlipsCoalesceAndRevertBothOnCancel()
        {
            AddStep(@"flip both potato and ultra potato in one frame", () =>
            {
                potatoBindable.Value = true;
                ultraBindable.Value = true;
            });

            AddUntilStep(@"single restart dialog visible", () => dialogOverlay.CurrentDialog != null);
            AddAssert(@"both stay true while prompt is open", () => potatoBindable.Value && ultraBindable.Value);

            AddStep(@"dismiss dialog (cancel / click outside)", () => dialogOverlay.Hide());

            AddUntilStep(@"dialog dismissed", () => dialogOverlay.CurrentDialog == null);
            AddAssert(@"both potato and ultra reverted to false", () => !potatoBindable.Value && !ultraBindable.Value);
        }

        [Test]
        public void TestPreLoadSupersededDialogStillRunsCancelAction()
        {
            int firstCancelCount = 0;
            int secondCancelCount = 0;

            AddStep(@"push two dialogs in the same frame", () =>
            {
                dialogOverlay.Push(new ConfirmDialog(@"First", () => { }, () => firstCancelCount++));
                dialogOverlay.Push(new ConfirmDialog(@"Second", () => { }, () => secondCancelCount++));
            });

            AddAssert(@"first dialog cancel ran synchronously", () => firstCancelCount == 1);
            AddUntilStep(@"second dialog shown", () => dialogOverlay.CurrentDialog != null);

            AddStep(@"dismiss second dialog", () => dialogOverlay.Hide());
            AddUntilStep(@"second dialog dismissed", () => dialogOverlay.CurrentDialog == null);
            AddAssert(@"both cancel actions ran once", () => firstCancelCount == 1 && secondCancelCount == 1);
        }

        protected override void Dispose(bool isDisposing)
        {
            localConfig?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
