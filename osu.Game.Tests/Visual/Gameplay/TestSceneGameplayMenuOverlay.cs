// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osuTK;
using osuTK.Input;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.Visual.Gameplay
{
    [Description("player pause/fail screens")]
    public partial class TestSceneGameplayMenuOverlay : OsuManualInputManagerTestScene
    {
        private FailOverlay failOverlay = null!;
        private PauseOverlay pauseOverlay = null!;

        private GlobalActionContainer globalActionContainer = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        private bool triggeredRetryButton;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase game)
        {
            Children = new Drawable[]
            {
                globalActionContainer = new GlobalActionContainer(game)
            };
        }

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai);
            skinManager.CurrentSkinInfo.SetDefault();
            triggeredRetryButton = false;

            globalActionContainer.Children = new Drawable[]
            {
                pauseOverlay = new PauseOverlay
                {
                    OnResume = () => Logger.Log(@"Resume"),
                    OnRetry = () =>
                    {
                        Logger.Log(@"Retry");
                        triggeredRetryButton = true;
                    },
                    OnQuit = () => Logger.Log(@"Quit"),
                },
                failOverlay = new FailOverlay

                {
                    OnRetry = () => Logger.Log(@"Retry"),
                    OnQuit = () => Logger.Log(@"Quit"),
                }
            };

            InputManager.MoveMouseTo(Vector2.Zero);
        });

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("random background", () =>
                ChangeBackgroundColour(new Colour4(RNG.NextSingle(), RNG.NextSingle(), RNG.NextSingle(), 1)));
        }

        [Test]
        public void TestBasic()
        {
            showOverlay();
        }

        [Test]
        public void TestAdjustRetryCount()
        {
            showOverlay();

            int retryCount = 0;

            AddRepeatStep("Add retry", () =>
            {
                retryCount++;
                pauseOverlay.Retries = failOverlay.Retries = retryCount;
            }, 10);
        }

        /// <summary>
        /// Tests that pressing enter after an overlay shows doesn't trigger an event because a selection hasn't occurred.
        /// </summary>
        [Test]
        public void TestEnterWithoutSelection()
        {
            showOverlay();

            AddStep("Press select", () => press(GlobalAction.Select));
            AddAssert("Overlay still open", () => pauseOverlay.State.Value == Visibility.Visible);
        }

        /// <summary>
        /// Tests that pressing the up arrow from the initial state selects the last button.
        /// </summary>
        [Test]
        public void TestKeyUpFromInitial()
        {
            showOverlay();

            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Last button selected", () => pauseOverlay.Buttons.Last().State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing the down arrow from the initial state selects the first button.
        /// </summary>
        [Test]
        public void TestKeyDownFromInitial()
        {
            showOverlay();

            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing the up arrow repeatedly causes the selected button to wrap correctly.
        /// </summary>
        [Test]
        public void TestKeyUpWrapping()
        {
            AddStep("Show overlay", () => failOverlay.Show());

            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Last button selected", () => failOverlay.Buttons.Last().State == SelectionState.Selected);
            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("First button selected", () => failOverlay.Buttons.First().State == SelectionState.Selected);
            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Last button selected", () => failOverlay.Buttons.Last().State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing the down arrow repeatedly causes the selected button to wrap correctly.
        /// </summary>
        [Test]
        public void TestKeyDownWrapping()
        {
            AddStep("Show overlay", () => failOverlay.Show());

            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => failOverlay.Buttons.First().State == SelectionState.Selected);
            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("Last button selected", () => failOverlay.Buttons.Last().State == SelectionState.Selected);
            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => failOverlay.Buttons.First().State == SelectionState.Selected);
        }

        /// <summary>
        /// Test that hiding the overlay after hovering a button will reset the overlay to the initial state with no buttons selected.
        /// </summary>
        [Test]
        public void TestHideResets()
        {
            AddStep("Show overlay", () => failOverlay.Show());

            AddStep("Hover first button", () => InputManager.MoveMouseTo(failOverlay.Buttons.First()));
            AddStep("Hide overlay", () => failOverlay.Hide());

            AddAssert("Overlay state is reset", () => failOverlay.Buttons.All(b => b.State == SelectionState.NotSelected));
        }

        /// <summary>
        /// Tests that entering menu with cursor initially on button doesn't selects it immediately.
        /// This is to allow for stable keyboard navigation.
        /// </summary>
        [Test]
        public void TestInitialButtonHover()
        {
            showOverlay();

            AddStep("Hover first button", () => InputManager.MoveMouseTo(getButton(0)));

            AddStep("Hide overlay", () => pauseOverlay.Hide());
            showOverlay();

            AddAssert("First button not selected", () => getButton(0).State == SelectionState.NotSelected);

            AddStep("Move slightly", () => InputManager.MoveMouseTo(InputManager.CurrentState.Mouse.Position + new Vector2(1)));

            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that hovering a button that was previously selected with the keyboard correctly selects the new button and deselects the previous button.
        /// </summary>
        [Test]
        public void TestMouseSelectionAfterKeySelection()
        {
            showOverlay();

            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddStep("Hover second button", () => InputManager.MoveMouseTo(getButton(1)));
            AddAssert("First button not selected", () => getButton(0).State == SelectionState.NotSelected);
            AddAssert("Second button selected", () => getButton(1).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that pressing a key after selecting a button with a hover event correctly selects a new button and deselects the previous button.
        /// </summary>
        [Test]
        public void TestKeySelectionAfterMouseSelection()
        {
            AddStep("Show overlay", () =>
            {
                pauseOverlay.Show();
            });

            AddStep("Hover second button", () => InputManager.MoveMouseTo(getButton(1)));
            AddStep("Up arrow", () => InputManager.Key(Key.Up));
            AddAssert("Second button not selected", () => getButton(1).State == SelectionState.NotSelected);
            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected);
        }

        /// <summary>
        /// Tests that deselecting with the mouse by losing hover will reset the overlay to the initial state.
        /// </summary>
        [Test]
        public void TestMouseDeselectionResets()
        {
            showOverlay();

            AddStep("Hover second button", () => InputManager.MoveMouseTo(getButton(1)));
            AddStep("Unhover second button", () => InputManager.MoveMouseTo(Vector2.Zero));
            AddStep("Down arrow", () => InputManager.Key(Key.Down));
            AddAssert("First button selected", () => getButton(0).State == SelectionState.Selected); // Initial state condition
        }

        /// <summary>
        /// Tests that clicking on a button correctly causes a click event for that button.
        /// </summary>
        [Test]
        public void TestClickSelection()
        {
            showOverlay();

            AddStep("Click retry button", () => getButton(1).TriggerClick());

            AddAssert("Retry was triggered", () => triggeredRetryButton);
            AddAssert("Overlay is closed", () => pauseOverlay.State.Value == Visibility.Hidden);
        }

        /// <summary>
        /// Tests that pressing the enter key with a button selected correctly causes a click event for that button.
        /// </summary>
        [Test]
        public void TestEnterKeySelection()
        {
            showOverlay();

            AddStep("Select second button", () =>
            {
                InputManager.Key(Key.Down);
                InputManager.Key(Key.Down);
            });

            AddStep("Press enter", () => InputManager.Key(Key.Enter));

            AddAssert("Retry was triggered", () => triggeredRetryButton);
            AddAssert("Overlay is closed", () => pauseOverlay.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestSelectionResetOnVisibilityChange()
        {
            showOverlay();
            AddStep("Select last button", () => InputManager.Key(Key.Up));

            hideOverlay();
            showOverlay();

            AddAssert("No button selected",
                () => pauseOverlay.Buttons.All(button => button.State == SelectionState.NotSelected));
        }

        [Test]
        public void TestStableThemeOverlayAndSkinReload()
        {
            Live<SkinInfo> skinA = null!;
            Live<SkinInfo> skinB = null!;
            Texture? pauseTexA = null;
            Texture? failTexA = null;
            Texture? buttonTexA = null;
            Texture? buttonTexB = null;
            Texture? pauseTexBeforeReload = null;

            AddStep("import skinned overlays", () =>
            {
                skinA = importTestSkin("overlay-skin-a", 160, 90, 16, new Rgba32(220, 40, 40, 217));
                skinB = importTestSkin("overlay-skin-b", 200, 100, 24, new Rgba32(40, 200, 80, 230));
            });

            AddStep("set stable theme and skin A", () =>
            {
                config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable);
                skinManager.CurrentSkinInfo.Value = skinA;
            });

            showOverlay();

            AddAssert("pause overlay shows pause-overlay with FillMode.Fill and 0.75 backing box", () =>
            {
                var overlaySprite = getOverlaySprite(pauseOverlay);
                var backingBox = pauseOverlay.ChildrenOfType<Box>().First();
                pauseTexA = overlaySprite.Texture;
                return overlaySprite.Alpha == 1
                       && overlaySprite.FillMode == FillMode.Fill
                       && overlaySprite.Anchor == Anchor.Centre
                       && overlaySprite.Origin == Anchor.Centre
                       && pauseTexA != null
                       && Precision.AlmostEquals(pauseTexA.Width, 160)
                       && Precision.AlmostEquals(backingBox.Alpha, 0.75f);
            });

            AddAssert("button shows stable sprite and sized layout", () =>
            {
                var btn = getButton(0);
                var buttonSprite = getButtonStableSprite(btn);
                buttonTexA = buttonSprite.Texture;
                return buttonSprite.Alpha == 1
                       && buttonTexA != null
                       && Precision.AlmostEquals(btn.Width, 411)
                       && Precision.AlmostEquals(btn.Height, 122);
            });

            AddStep("select first button", () => InputManager.Key(Key.Down));
            AddUntilStep("arrows visible on selected button", () =>
                getButton(0).ChildrenOfType<Sprite>().Where(s => s is not Box && s.Anchor != Anchor.Centre).All(a => a.Alpha > 0.5f));

            AddStep("show fail overlay", () => failOverlay.Show());

            AddAssert("fail overlay shows fail-background with FillMode.Fill and 0.75 backing box", () =>
            {
                var overlaySprite = getOverlaySprite(failOverlay);
                var backingBox = failOverlay.ChildrenOfType<Box>().First();
                failTexA = overlaySprite.Texture;
                return overlaySprite.Alpha == 1
                       && overlaySprite.FillMode == FillMode.Fill
                       && failTexA != null
                       && Precision.AlmostEquals(failTexA.Width, 160)
                       && Precision.AlmostEquals(backingBox.Alpha, 0.75f);
            });

            AddStep("switch to skin B", () => skinManager.CurrentSkinInfo.Value = skinB);

            AddAssert("overlay and button textures reload for skin B", () =>
            {
                var pauseSprite = getOverlaySprite(pauseOverlay);
                var failSprite = getOverlaySprite(failOverlay);
                var btn = getButton(0);
                var buttonSprite = getButtonStableSprite(btn);
                var leftArrow = btn.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.CentreLeft);

                pauseTexBeforeReload = pauseSprite.Texture;
                buttonTexB = buttonSprite.Texture;

                return pauseSprite.Texture != null
                       && pauseSprite.Texture != pauseTexA
                       && Precision.AlmostEquals(pauseSprite.Texture.Width, 200)
                       && failSprite.Texture != null
                       && failSprite.Texture != failTexA
                       && buttonSprite.Texture != null
                       && buttonSprite.Texture != buttonTexA
                       && leftArrow.Texture != null
                       && Precision.AlmostEquals(leftArrow.Texture.Width, 24);
            });

            AddStep("reload current skin", () => skinManager.ReloadCurrentSkin());

            AddAssert("ReloadCurrentSkin re-instantiates textures", () =>
            {
                var pauseSprite = getOverlaySprite(pauseOverlay);
                return pauseSprite.Alpha == 1
                       && pauseSprite.Texture != null
                       && pauseSprite.Texture != pauseTexBeforeReload;
            });

            AddStep("switch to unskinned Triangles skin", () => skinManager.CurrentSkinInfo.Value = TrianglesSkin.CreateInfo().ToLiveUnmanaged());

            AddAssert("overlay and button fall back cleanly when user skin lacks textures", () =>
            {
                var pauseSprite = getOverlaySprite(pauseOverlay);
                var btn = getButton(0);
                var buttonSprite = getButtonStableSprite(btn);
                var expectedOverlay = skinManager.DefaultClassicSkin.GetTexture(@"pause-overlay");
                var expectedButton = skinManager.DefaultClassicSkin.GetTexture(@"pause-continue");

                bool overlayOk = expectedOverlay != null
                    ? (pauseSprite.Alpha == 1 && pauseSprite.Texture != null && pauseSprite.Texture != pauseTexBeforeReload)
                    : (pauseSprite.Alpha == 0 && pauseSprite.Texture == null);

                bool buttonOk = expectedButton != null
                    ? (buttonSprite.Alpha == 1 && buttonSprite.Texture != null && buttonSprite.Texture != buttonTexB && buttonSprite.Texture == expectedButton)
                    : (buttonSprite.Alpha == 0 && btn.RelativeSizeAxes == Axes.X);

                return overlayOk && buttonOk;
            });

            AddStep("switch back to skin B then TumThai theme", () =>
            {
                skinManager.CurrentSkinInfo.Value = skinB;
                config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai);
            });

            AddAssert("TumThai theme hides stable overlay and restores lazer button", () =>
            {
                var pauseSprite = getOverlaySprite(pauseOverlay);
                var btn = getButton(0);
                return pauseSprite.Alpha == 0 && btn.RelativeSizeAxes == Axes.X;
            });
        }

        [Test]
        public void TestStableButtonAndArrowDrawSizeUpdatesAcrossSkins()
        {
            Live<SkinInfo> skinLarge = null!;
            Live<SkinInfo> skinSmall = null!;

            AddStep("import differently sized button/arrow skins", () =>
            {
                skinLarge = importTestSkin("overlay-size-large", 200, 120, 300, 90, 48, new Rgba32(220, 40, 40, 217));
                skinSmall = importTestSkin("overlay-size-small", 160, 90, 120, 36, 16, new Rgba32(40, 200, 80, 230));
            });

            AddStep("set stable theme and large skin", () =>
            {
                config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable);
                skinManager.CurrentSkinInfo.Value = skinLarge;
            });

            showOverlay();
            AddStep("select first button", () => InputManager.Key(Key.Down));

            AddUntilStep("large skin button and arrow DrawSize match 300x90 and 48x48", () =>
            {
                var btn = getButton(0);
                var buttonSprite = getButtonStableSprite(btn);
                var leftArrow = btn.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.CentreLeft);
                var rightArrow = btn.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.CentreRight);

                return Precision.AlmostEquals(buttonSprite.DrawSize, new Vector2(300, 90))
                       && Precision.AlmostEquals(leftArrow.DrawSize, new Vector2(48, 48))
                       && Precision.AlmostEquals(rightArrow.DrawSize, new Vector2(48, 48));
            });

            AddStep("switch live to small skin", () => skinManager.CurrentSkinInfo.Value = skinSmall);

            AddUntilStep("small skin button and arrow DrawSize shrink to 120x36 and 16x16", () =>
            {
                var btn = getButton(0);
                var buttonSprite = getButtonStableSprite(btn);
                var leftArrow = btn.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.CentreLeft);
                var rightArrow = btn.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.CentreRight);

                return Precision.AlmostEquals(buttonSprite.DrawSize, new Vector2(120, 36))
                       && Precision.AlmostEquals(leftArrow.DrawSize, new Vector2(16, 16))
                       && Precision.AlmostEquals(rightArrow.DrawSize, new Vector2(16, 16));
            });

            AddStep("switch live back to large skin", () => skinManager.CurrentSkinInfo.Value = skinLarge);

            AddUntilStep("large skin button and arrow DrawSize restore to 300x90 and 48x48", () =>
            {
                var btn = getButton(0);
                var buttonSprite = getButtonStableSprite(btn);
                var leftArrow = btn.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.CentreLeft);
                var rightArrow = btn.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.CentreRight);

                return Precision.AlmostEquals(buttonSprite.DrawSize, new Vector2(300, 90))
                       && Precision.AlmostEquals(leftArrow.DrawSize, new Vector2(48, 48))
                       && Precision.AlmostEquals(rightArrow.DrawSize, new Vector2(48, 48));
            });
        }

        private static Sprite getOverlaySprite(GameplayMenuOverlay overlay) =>
            overlay.ChildrenOfType<Sprite>().First(s => s is not Box && s.FillMode == FillMode.Fill && s.RelativeSizeAxes == Axes.Both);

        private static Sprite getButtonStableSprite(DialogButton button) =>
            button.ChildrenOfType<Sprite>().First(s => s is not Box && s.Anchor == Anchor.Centre);

        private Live<SkinInfo> importTestSkin(string name, int bgWidth, int bgHeight, int arrowSize, Rgba32 colour) =>
            importTestSkin(name, bgWidth, bgHeight, 100, 40, arrowSize, colour);

        private Live<SkinInfo> importTestSkin(string name, int bgWidth, int bgHeight, int buttonWidth, int buttonHeight, int arrowSize, Rgba32 colour)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                writeEntry(zip, "skin.ini", $"[General]\nName: {name}\nAuthor: test\nVersion: 2.5\n");
                writePngEntry(zip, "pause-overlay.png", bgWidth, bgHeight, colour);
                writePngEntry(zip, "fail-background.png", bgWidth, bgHeight, colour);
                writePngEntry(zip, "pause-continue.png", buttonWidth, buttonHeight, colour);
                writePngEntry(zip, "pause-retry.png", buttonWidth, buttonHeight, colour);
                writePngEntry(zip, "pause-back.png", buttonWidth, buttonHeight, colour);
                writePngEntry(zip, "arrow-pause.png", arrowSize, arrowSize, colour);
            }

            ms.Position = 0;
            return skinManager.Import(new ImportTask(ms, $"{name}.osk")).GetResultSafely()!;
        }

        private static void writeEntry(ZipArchive zip, string name, string content)
        {
            var entry = zip.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }

        private static void writePngEntry(ZipArchive zip, string name, int width, int height, Rgba32 colour)
        {
            var entry = zip.CreateEntry(name);
            using var stream = entry.Open();
            using var image = new Image<Rgba32>(width, height, colour);
            image.SaveAsPng(stream);
        }

        private void showOverlay() => AddStep("Show overlay", () => pauseOverlay.Show());
        private void hideOverlay() => AddStep("Hide overlay", () => pauseOverlay.Hide());

        private DialogButton getButton(int index) => pauseOverlay.Buttons.Skip(index).First();

        private void press(GlobalAction action)
        {
            globalActionContainer.TriggerPressed(action);
            globalActionContainer.TriggerReleased(action);
        }
    }
}
