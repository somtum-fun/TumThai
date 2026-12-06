// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.Visual.UserInterface
{
    [TestFixture]
    public partial class TestSceneCursors : OsuManualInputManagerTestScene
    {
        private readonly GlobalCursorDisplay globalCursorDisplay;
        private readonly CustomCursorBox[] cursorBoxes = new CustomCursorBox[6];

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        public TestSceneCursors()
        {
            Child = globalCursorDisplay = new GlobalCursorDisplay
            {
                RelativeSizeAxes = Axes.Both,
                Children = new[]
                {
                    // Middle user
                    cursorBoxes[0] = new CustomCursorBox(Color4.Green)
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.5f),
                    },
                    // Top-left user
                    cursorBoxes[1] = new CustomCursorBox(Color4.Blue)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.4f)
                    },
                    // Bottom-right user
                    cursorBoxes[2] = new CustomCursorBox(Color4.Red)
                    {
                        Anchor = Anchor.BottomRight,
                        Origin = Anchor.BottomRight,
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.4f)
                    },
                    // Bottom-left local
                    cursorBoxes[3] = new CustomCursorBox(Color4.Magenta, false)
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.4f)
                    },
                    // Top-right local
                    cursorBoxes[4] = new CustomCursorBox(Color4.Cyan, false)
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.4f)
                    },
                    // Left-local
                    cursorBoxes[5] = new CustomCursorBox(Color4.Yellow, false)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.2f, 1),
                    },
                }
            };

            AddToggleStep("Smooth transitions", b => cursorBoxes.ForEach(box => box.SmoothTransition = b));
        }

        [SetUp]
        public void SetUp() => Schedule(moveOut);

        /// <summary>
        /// -- Green Box --
        /// Tests whether hovering in and out of a drawable that provides the user cursor (green)
        /// results in the correct visibility state for that cursor.
        /// </summary>
        [Test]
        public void TestUserCursor()
        {
            AddStep("Move to green area", () => InputManager.MoveMouseTo(cursorBoxes[0]));
            AddAssert("Check green cursor visible", () => checkVisible(cursorBoxes[0].Cursor));
            AddAssert("Check green cursor at mouse", () => checkAtMouse(cursorBoxes[0].Cursor));
            AddStep("Move out", moveOut);
            AddAssert("Check green cursor invisible", () => !checkVisible(cursorBoxes[0].Cursor));
            AddAssert("Check global cursor visible", () => checkVisible(globalCursorDisplay.MenuCursor));
        }

        /// <summary>
        /// -- Purple Box --
        /// Tests whether hovering in and out of a drawable that provides a local cursor (purple)
        /// results in the correct visibility and state for that cursor.
        /// </summary>
        [Test]
        public void TestLocalCursor()
        {
            AddStep("Move to purple area", () => InputManager.MoveMouseTo(cursorBoxes[3]));
            AddAssert("Check purple cursor visible", () => checkVisible(cursorBoxes[3].Cursor));
            AddAssert("Check purple cursor at mouse", () => checkAtMouse(cursorBoxes[3].Cursor));
            AddAssert("Check global cursor visible", () => checkVisible(globalCursorDisplay.MenuCursor));
            AddAssert("Check global cursor at mouse", () => checkAtMouse(globalCursorDisplay.MenuCursor));
            AddStep("Move out", moveOut);
            AddAssert("Check purple cursor visible", () => checkVisible(cursorBoxes[3].Cursor));
            AddAssert("Check global cursor visible", () => checkVisible(globalCursorDisplay.MenuCursor));
        }

        /// <summary>
        /// -- Blue-Green Box Boundary --
        /// Tests whether overriding a user cursor (green) with another user cursor (blue)
        /// results in the correct visibility and states for the cursors.
        /// </summary>
        [Test]
        public void TestUserCursorOverride()
        {
            AddStep("Move to blue-green boundary", () => InputManager.MoveMouseTo(cursorBoxes[1].ScreenSpaceDrawQuad.BottomRight - new Vector2(10)));
            AddAssert("Check blue cursor visible", () => checkVisible(cursorBoxes[1].Cursor));
            AddAssert("Check green cursor invisible", () => !checkVisible(cursorBoxes[0].Cursor));
            AddAssert("Check blue cursor at mouse", () => checkAtMouse(cursorBoxes[1].Cursor));
            AddStep("Move out", moveOut);
            AddAssert("Check blue cursor not visible", () => !checkVisible(cursorBoxes[1].Cursor));
            AddAssert("Check green cursor not visible", () => !checkVisible(cursorBoxes[0].Cursor));
        }

        /// <summary>
        /// -- Yellow-Purple Box Boundary --
        /// Tests whether multiple local cursors (purple + yellow) may be visible and at the mouse position at the same time.
        /// </summary>
        [Test]
        public void TestMultipleLocalCursors()
        {
            AddStep("Move to yellow-purple boundary", () => InputManager.MoveMouseTo(cursorBoxes[5].ScreenSpaceDrawQuad.BottomRight - new Vector2(10)));
            AddAssert("Check purple cursor visible", () => checkVisible(cursorBoxes[3].Cursor));
            AddAssert("Check purple cursor at mouse", () => checkAtMouse(cursorBoxes[3].Cursor));
            AddAssert("Check yellow cursor visible", () => checkVisible(cursorBoxes[5].Cursor));
            AddAssert("Check yellow cursor at mouse", () => checkAtMouse(cursorBoxes[5].Cursor));
            AddStep("Move out", moveOut);
            AddAssert("Check purple cursor visible", () => checkVisible(cursorBoxes[3].Cursor));
            AddAssert("Check yellow cursor visible", () => checkVisible(cursorBoxes[5].Cursor));
        }

        /// <summary>
        /// -- Yellow-Blue Box Boundary --
        /// Tests whether a local cursor (yellow) may be displayed along with a user cursor override (blue).
        /// </summary>
        [Test]
        public void TestUserOverrideWithLocal()
        {
            AddStep("Move to yellow-blue boundary", () => InputManager.MoveMouseTo(cursorBoxes[5].ScreenSpaceDrawQuad.TopRight - new Vector2(10, 0)));
            AddAssert("Check blue cursor visible", () => checkVisible(cursorBoxes[1].Cursor));
            AddAssert("Check blue cursor at mouse", () => checkAtMouse(cursorBoxes[1].Cursor));
            AddAssert("Check yellow cursor visible", () => checkVisible(cursorBoxes[5].Cursor));
            AddAssert("Check yellow cursor at mouse", () => checkAtMouse(cursorBoxes[5].Cursor));
            AddStep("Move out", moveOut);
            AddAssert("Check blue cursor invisible", () => !checkVisible(cursorBoxes[1].Cursor));
            AddAssert("Check yellow cursor visible", () => checkVisible(cursorBoxes[5].Cursor));
        }

        /// <summary>
        /// Ensures non-mouse input hides global cursor on a "local cursor" area (which doesn't hide global cursor).
        /// </summary>
        [Test]
        public void TestKeyboardLocalCursor([Values] bool clickToShow)
        {
            AddStep("Enable cursor hiding", () => globalCursorDisplay.MenuCursor.HideCursorOnNonMouseInput = true);
            AddStep("Move to purple area", () => InputManager.MoveMouseTo(cursorBoxes[3].ScreenSpaceDrawQuad.Centre + new Vector2(10, 0)));
            AddAssert("Check purple cursor visible", () => checkVisible(cursorBoxes[3].Cursor));
            AddAssert("Check global cursor alpha is 1", () => globalCursorDisplay.MenuCursor.Alpha == 1);

            AddStep("Press key", () => InputManager.Key(Key.A));
            AddAssert("Check purple cursor still visible", () => checkVisible(cursorBoxes[3].Cursor));
            AddUntilStep("Check global cursor alpha is 0", () => globalCursorDisplay.MenuCursor.ActiveCursor.Alpha == 0);

            if (clickToShow)
                AddStep("Click mouse", () => InputManager.Click(MouseButton.Left));
            else
                AddStep("Move mouse", () => InputManager.MoveMouseTo(InputManager.CurrentState.Mouse.Position + Vector2.One));

            AddAssert("Check purple cursor still visible", () => checkVisible(cursorBoxes[3].Cursor));
            AddUntilStep("Check global cursor alpha is 1", () => globalCursorDisplay.MenuCursor.ActiveCursor.Alpha == 1);
        }

        /// <summary>
        /// Ensures mouse input after non-mouse input doesn't show global cursor on a "user cursor" area (which hides global cursor).
        /// </summary>
        [Test]
        public void TestKeyboardUserCursor([Values] bool clickToShow)
        {
            AddStep("Enable cursor hiding", () => globalCursorDisplay.MenuCursor.HideCursorOnNonMouseInput = true);
            AddStep("Move to green area", () => InputManager.MoveMouseTo(cursorBoxes[0]));
            AddAssert("Check green cursor visible", () => checkVisible(cursorBoxes[0].Cursor));
            AddAssert("Check global cursor alpha is 0", () => !checkVisible(globalCursorDisplay.MenuCursor) && globalCursorDisplay.MenuCursor.ActiveCursor.Alpha == 0);

            AddStep("Press key", () => InputManager.Key(Key.A));
            AddAssert("Check green cursor still visible", () => checkVisible(cursorBoxes[0].Cursor));
            AddAssert("Check global cursor alpha is still 0", () => !checkVisible(globalCursorDisplay.MenuCursor) && globalCursorDisplay.MenuCursor.ActiveCursor.Alpha == 0);

            if (clickToShow)
                AddStep("Click mouse", () => InputManager.Click(MouseButton.Left));
            else
                AddStep("Move mouse", () => InputManager.MoveMouseTo(InputManager.CurrentState.Mouse.Position + Vector2.One));

            AddAssert("Check green cursor still visible", () => checkVisible(cursorBoxes[0].Cursor));
            AddAssert("Check global cursor alpha is still 0", () => !checkVisible(globalCursorDisplay.MenuCursor) && globalCursorDisplay.MenuCursor.ActiveCursor.Alpha == 0);
        }

        [Test]
        public void TestForceLazerCursor()
        {
            AddStep("enable osu!stable theme", () =>
            {
                globalCursorDisplay.MenuCursor.HideCursorOnNonMouseInput = false;
                globalCursorDisplay.MenuCursor.ForceLazerCursor.Value = false;
                config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable);
            });
            AddStep("move out", moveOut);
            AddUntilStep("stable cursor active and trail visible", () =>
            {
                var cursor = (MenuCursorContainer.Cursor)globalCursorDisplay.MenuCursor.ActiveCursor;
                var trail = globalCursorDisplay.MenuCursor.ChildrenOfType<StableMenuCursorTrail>().Single();
                return cursor.UsingStableCursor && trail.Alpha > 0;
            });

            AddStep("force lazer cursor", () => globalCursorDisplay.MenuCursor.ForceLazerCursor.Value = true);
            AddUntilStep("lazer cursor active and stable trail hidden", () =>
            {
                var cursor = (MenuCursorContainer.Cursor)globalCursorDisplay.MenuCursor.ActiveCursor;
                var trail = globalCursorDisplay.MenuCursor.ChildrenOfType<StableMenuCursorTrail>().Single();
                return !cursor.UsingStableCursor && trail.Alpha == 0;
            });

            AddStep("disable force lazer cursor", () => globalCursorDisplay.MenuCursor.ForceLazerCursor.Value = false);
            AddUntilStep("stable cursor and trail restored", () =>
            {
                var cursor = (MenuCursorContainer.Cursor)globalCursorDisplay.MenuCursor.ActiveCursor;
                var trail = globalCursorDisplay.MenuCursor.ChildrenOfType<StableMenuCursorTrail>().Single();
                return cursor.UsingStableCursor && trail.Alpha > 0;
            });

            AddStep("restore TumThai theme", () =>
            {
                globalCursorDisplay.MenuCursor.ForceLazerCursor.Value = false;
                config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai);
            });
        }

        [Test]
        public void TestStableCursorLiveSkinSwitchingAndTrailClearing()
        {
            Live<SkinInfo> skin125 = null!;
            Live<SkinInfo> skin55 = null!;
            Live<SkinInfo> skinMiddle = null!;

            AddStep("import cursor skins", () =>
            {
                skin125 = importCursorSkin("cursor-125", ("cursor@2x.png", 250, 250), ("cursortrail.png", 20, 20));
                skin55 = importCursorSkin("cursor-55", ("cursor.png", 55, 55), ("cursortrail.png", 20, 20));
                skinMiddle = importCursorSkin("cursor-middle", ("cursor.png", 3, 3), ("cursormiddle@2x.png", 256, 256), ("cursortrail.png", 15, 15));
            });

            AddStep("enable osu!stable theme and select 125x125 cursor skin", () =>
            {
                globalCursorDisplay.MenuCursor.HideCursorOnNonMouseInput = false;
                globalCursorDisplay.MenuCursor.ForceLazerCursor.Value = false;
                config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable);
                skinManager.CurrentSkinInfo.Value = skin125;
            });

            AddUntilStep("125x125 cursor active and stableCursor.Size is zero", () =>
            {
                var (stableCursor, cursorSprite, middleSprite) = getStableCursorParts();
                return stableCursor.Alpha > 0
                       && stableCursor.Size == Vector2.Zero
                       && Precision.AlmostEquals(cursorSprite.DrawSize, new Vector2(125, 125))
                       && middleSprite.Alpha == 0;
            });

            AddStep("switch live to 55x55 cursor skin", () => skinManager.CurrentSkinInfo.Value = skin55);
            AddUntilStep("55x55 cursor DrawSize updates cleanly", () =>
            {
                var (stableCursor, cursorSprite, middleSprite) = getStableCursorParts();
                return stableCursor.Size == Vector2.Zero
                       && Precision.AlmostEquals(cursorSprite.DrawSize, new Vector2(55, 55))
                       && middleSprite.Alpha == 0;
            });

            AddStep("switch live to 3x3 cursor + 128x128 cursormiddle skin", () => skinManager.CurrentSkinInfo.Value = skinMiddle);
            AddUntilStep("3x3 cursor and 128x128 cursormiddle DrawSize update cleanly", () =>
            {
                var (stableCursor, cursorSprite, middleSprite) = getStableCursorParts();
                return stableCursor.Size == Vector2.Zero
                       && Precision.AlmostEquals(cursorSprite.DrawSize, new Vector2(3, 3))
                       && middleSprite.Alpha == 1
                       && Precision.AlmostEquals(middleSprite.DrawSize, new Vector2(128, 128));
            });

            AddStep("switch live to default Triangles skin", () => skinManager.CurrentSkinInfo.Value = TrianglesSkin.CreateInfo().ToLiveUnmanaged());
            AddUntilStep("default classic cursor DrawSize updates cleanly", () =>
            {
                var (stableCursor, cursorSprite, _) = getStableCursorParts();
                var expectedSize = skinManager.DefaultClassicSkin.GetTexture(@"cursor")!.DisplaySize;
                return stableCursor.Size == Vector2.Zero
                       && Precision.AlmostEquals(cursorSprite.DrawSize, expectedSize);
            });

            AddStep("move mouse to populate stable trail", () =>
                InputManager.MoveMouseTo(InputManager.ScreenSpaceDrawQuad.TopLeft + new Vector2(40, 40)));
            AddStep("move mouse across screen for trail parts", () =>
                InputManager.MoveMouseTo(InputManager.ScreenSpaceDrawQuad.TopLeft + new Vector2(300, 260)));
            AddUntilStep("stable trail has active parts", () =>
                globalCursorDisplay.MenuCursor.ChildrenOfType<StableMenuCursorTrail>().Single().HasActiveTrailParts);

            AddStep("enable ForceLazerCursor", () => globalCursorDisplay.MenuCursor.ForceLazerCursor.Value = true);
            AddUntilStep("ForceLazerCursor hides stable cursor and clears stableTrail", () =>
            {
                var cursor = (MenuCursorContainer.Cursor)globalCursorDisplay.MenuCursor.ActiveCursor;
                var trail = globalCursorDisplay.MenuCursor.ChildrenOfType<StableMenuCursorTrail>().Single();
                return !cursor.UsingStableCursor && trail.Alpha == 0 && !trail.HasActiveTrailParts;
            });

            AddStep("restore defaults", () =>
            {
                globalCursorDisplay.MenuCursor.ForceLazerCursor.Value = false;
                skinManager.CurrentSkinInfo.SetDefault();
                config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.TumThai);
            });
        }

        private (Container stableCursor, Sprite cursorSprite, Sprite middleSprite) getStableCursorParts()
        {
            var cursor = (MenuCursorContainer.Cursor)globalCursorDisplay.MenuCursor.ActiveCursor;
            var stableCursor = cursor.Children.OfType<Container>().Skip(1).First();
            var sprites = stableCursor.Children.OfType<Sprite>().ToArray();
            return (stableCursor, sprites[0], sprites[1]);
        }

        private Live<SkinInfo> importCursorSkin(string name, params (string filename, int width, int height)[] textures)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var ini = zip.CreateEntry("skin.ini");
                using (var writer = new StreamWriter(ini.Open()))
                    writer.Write($"[General]\nName: {name}\nAuthor: test\nVersion: 2.5\n");

                foreach (var (filename, width, height) in textures)
                {
                    var entry = zip.CreateEntry(filename);
                    using var stream = entry.Open();
                    using var image = new Image<Rgba32>(width, height, new Rgba32(255, 255, 255, 255));
                    image.SaveAsPng(stream);
                }
            }

            ms.Position = 0;
            return skinManager.Import(new ImportTask(ms, $"{name}.osk")).GetResultSafely()!;
        }

        /// <summary>
        /// Moves the cursor to a point not covered by any cursor containers.
        /// </summary>
        private void moveOut()
            => InputManager.MoveMouseTo(new Vector2(InputManager.ScreenSpaceDrawQuad.Centre.X, InputManager.ScreenSpaceDrawQuad.TopLeft.Y));

        /// <summary>
        /// Checks if a cursor is visible.
        /// </summary>
        /// <param name="cursorContainer">The cursor to check.</param>
        private bool checkVisible(CursorContainer cursorContainer) => cursorContainer.State.Value == Visibility.Visible;

        /// <summary>
        /// Checks if a cursor is at the current inputmanager screen position.
        /// </summary>
        /// <param name="cursorContainer">The cursor to check.</param>
        private bool checkAtMouse(CursorContainer cursorContainer)
            => Precision.AlmostEquals(InputManager.CurrentState.Mouse.Position, cursorContainer.ToScreenSpace(cursorContainer.ActiveCursor.DrawPosition));

        private partial class CustomCursorBox : Container, IProvideCursor
        {
            public bool SmoothTransition;

            public CursorContainer Cursor { get; }
            public bool ProvidingUserCursor { get; }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => base.ReceivePositionalInputAt(screenSpacePos) || (SmoothTransition && !ProvidingUserCursor);

            private readonly Box background;

            public CustomCursorBox(Color4 cursorColour, bool providesUserCursor = true)
            {
                ProvidingUserCursor = providesUserCursor;

                Colour = cursorColour;
                Masking = true;

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0.1f
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = providesUserCursor ? "User cursor" : "Local cursor"
                    },
                    Cursor = new TestCursorContainer
                    {
                        State = { Value = providesUserCursor ? Visibility.Hidden : Visibility.Visible },
                    }
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                background.FadeTo(0.4f, 250, Easing.OutQuint);
                return false;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                background.FadeTo(0.1f, 250);
                base.OnHoverLost(e);
            }
        }

        private partial class TestCursorContainer : CursorContainer
        {
            protected override Drawable CreateCursor() => new TestCursor();

            private partial class TestCursor : CircularContainer
            {
                public TestCursor()
                {
                    Origin = Anchor.Centre;

                    Size = new Vector2(50);
                    Masking = true;

                    Blending = BlendingParameters.Additive;
                    Alpha = 0.5f;

                    Child = new Box { RelativeSizeAxes = Axes.Both };
                }
            }
        }
    }
}
