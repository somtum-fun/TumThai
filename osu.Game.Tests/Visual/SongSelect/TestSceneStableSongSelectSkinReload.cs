// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osu.Game.Users;
using osu.Game.Users.Drawables;
using osuTK;
using osuTK.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.Visual.SongSelect
{
    public partial class TestSceneStableSongSelectSkinReload : OsuManualInputManagerTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        private BeatmapSetInfo testBeatmapSet = null!;
        private BeatmapInfo testBeatmap = null!;

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            config.SetValue(OsuSetting.InterfaceTheme, InterfaceTheme.OsuStable);
            skinManager.CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged();

            if (testBeatmapSet == null)
            {
                var imported = beatmaps.Import(TestResources.CreateTestBeatmapSetInfo(2, new[] { new OsuRuleset().RulesetInfo }))!;
                testBeatmapSet = imported.PerformRead(s => s.Detach());
                testBeatmap = testBeatmapSet.Beatmaps.First();
            }

            Clear();
        });

        [Test]
        public void TestPanelSkinReloadAndPooling()
        {
            Live<SkinInfo> skinA = null!;
            Live<SkinInfo> skinB = null!;

            DrawablePool<PanelBeatmap> beatmapPool = null!;
            DrawablePool<PanelBeatmapSet> setPool = null!;
            DrawablePool<PanelBeatmapStandalone> standalonePool = null!;
            Container hostContainer = null!;

            PanelBeatmap panelBeatmap = null!;
            PanelBeatmapSet panelSet = null!;
            PanelBeatmapStandalone panelStandalone = null!;

            Texture? beatmapTexBeforeReload = null;
            Texture? setTexBeforeReload = null;
            Texture? standaloneTexBeforeReload = null;

            AddStep("import panel skins", () =>
            {
                skinA = importTestSkin(skinManager, "panel-skin-a",
                    new Dictionary<string, (int, int, Rgba32)>
                    {
                        ["menu-button-background.png"] = (200, 50, new Rgba32(100, 150, 200, 255)),
                    },
                    activeText: new Color4(12, 34, 56, 255),
                    inactiveText: new Color4(210, 180, 90, 255));

                skinB = importTestSkin(skinManager, "panel-skin-b",
                    new Dictionary<string, (int, int, Rgba32)>
                    {
                        ["menu-button-background.png"] = (240, 60, new Rgba32(200, 100, 50, 255)),
                    },
                    activeText: new Color4(80, 120, 160, 255),
                    inactiveText: new Color4(150, 200, 100, 255));
            });

            AddStep("create pools", () =>
            {
                Children = new Drawable[]
                {
                    beatmapPool = new DrawablePool<PanelBeatmap>(2),
                    setPool = new DrawablePool<PanelBeatmapSet>(2),
                    standalonePool = new DrawablePool<PanelBeatmapStandalone>(2),
                    hostContainer = new Container
                    {
                        Width = 600,
                        AutoSizeAxes = Axes.Y,
                    },
                };
            });

            AddUntilStep("wait pools loaded", () => beatmapPool.IsLoaded && setPool.IsLoaded && standalonePool.IsLoaded);

            AddStep("create pooled panels", () =>
            {
                hostContainer.Children = new Drawable[]
                {
                    panelBeatmap = beatmapPool.Get(p =>
                    {
                        p.Item = new CarouselItem(new GroupedBeatmap(null, testBeatmap));
                        p.Selected.Value = true;
                    }),
                    panelSet = setPool.Get(p =>
                    {
                        p.Y = 90;
                        p.Item = new CarouselItem(new GroupedBeatmapSet(null, testBeatmapSet));
                    }),
                    panelStandalone = standalonePool.Get(p =>
                    {
                        p.Y = 180;
                        p.Item = new CarouselItem(new GroupedBeatmap(null, testBeatmap));
                        p.Selected.Value = true;
                    }),
                };
            });

            AddUntilStep("wait panels loaded", () => panelBeatmap.IsLoaded && panelSet.IsLoaded && panelStandalone.IsLoaded);

            AddStep("assert default Argon skin uses default classic textures and colours", () =>
            {
                var s1 = getStretchSprite(panelBeatmap);
                var s2 = getStretchSprite(panelSet);
                var s3 = getStretchSprite(panelStandalone);

                Assert.That(s1.Texture, Is.Not.Null);
                Assert.That(s1.Texture!.Width, Is.Not.EqualTo(200));
                Assert.That(s2.Texture, Is.Not.Null);
                Assert.That(s2.Texture!.Width, Is.Not.EqualTo(200));
                Assert.That(s3.Texture, Is.Not.Null);
                Assert.That(s3.Texture!.Width, Is.Not.EqualTo(200));
            });

            AddStep("switch to skin A", () => skinManager.CurrentSkinInfo.Value = skinA);

            AddStep("assert skinned panels show menu-button-background and skin.ini colours", () =>
            {
                var s1 = getStretchSprite(panelBeatmap);
                var s2 = getStretchSprite(panelSet);
                var s3 = getStretchSprite(panelStandalone);

                beatmapTexBeforeReload = s1.Texture;
                setTexBeforeReload = s2.Texture;
                standaloneTexBeforeReload = s3.Texture;

                Color4 expectedActive = new Color4(12, 34, 56, 255);
                Color4 expectedInactive = new Color4(210, 180, 90, 255);

                Assert.That(s1.Texture, Is.Not.Null);
                Assert.That(s1.Texture!.Width, Is.EqualTo(200).Within(0.1f));
                Assert.That(s1.Alpha, Is.GreaterThan(0.5f));
                Assert.That(s2.Texture, Is.Not.Null);
                Assert.That(s2.Texture!.Width, Is.EqualTo(200).Within(0.1f));
                Assert.That(s2.Alpha, Is.GreaterThan(0.5f));
                Assert.That(s3.Texture, Is.Not.Null);
                Assert.That(s3.Texture!.Width, Is.EqualTo(200).Within(0.1f));
                Assert.That(s3.Alpha, Is.GreaterThan(0.5f));
                Assert.That(hasTextWithColour(panelBeatmap, expectedActive), Is.True);
                Assert.That(hasTextWithColour(panelSet, expectedInactive), Is.True);
                Assert.That(hasTextWithColour(panelStandalone, expectedActive), Is.True);
            });

            AddStep("reload current skin", () => skinManager.ReloadCurrentSkin());

            AddStep("assert ReloadCurrentSkin refreshes textures on live panels", () =>
            {
                var s1 = getStretchSprite(panelBeatmap);
                var s2 = getStretchSprite(panelSet);
                var s3 = getStretchSprite(panelStandalone);
                Assert.That(s1.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(s1.Texture, beatmapTexBeforeReload), Is.False);
                Assert.That(s2.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(s2.Texture, setTexBeforeReload), Is.False);
                Assert.That(s3.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(s3.Texture, standaloneTexBeforeReload), Is.False);
            });

            AddStep("return panels to pool and switch to skin B", () =>
            {
                var prevBeatmap = panelBeatmap;
                var prevSet = panelSet;
                var prevStandalone = panelStandalone;

                hostContainer.Remove(prevBeatmap, false);
                hostContainer.Remove(prevSet, false);
                hostContainer.Remove(prevStandalone, false);

                skinManager.CurrentSkinInfo.Value = skinB;

                hostContainer.Add(panelBeatmap = beatmapPool.Get(p =>
                {
                    p.Item = new CarouselItem(new GroupedBeatmap(null, testBeatmap));
                    p.Selected.Value = true;
                }));
                hostContainer.Add(panelSet = setPool.Get(p =>
                {
                    p.Y = 90;
                    p.Item = new CarouselItem(new GroupedBeatmapSet(null, testBeatmapSet));
                }));
                hostContainer.Add(panelStandalone = standalonePool.Get(p =>
                {
                    p.Y = 180;
                    p.Item = new CarouselItem(new GroupedBeatmap(null, testBeatmap));
                    p.Selected.Value = true;
                }));

                Assert.That(ReferenceEquals(panelBeatmap, prevBeatmap), Is.True);
                Assert.That(ReferenceEquals(panelSet, prevSet), Is.True);
                Assert.That(ReferenceEquals(panelStandalone, prevStandalone), Is.True);
            });

            AddWaitStep("wait pooled panels prepared", 1);

            AddStep("assert reused pooled panels reflect skin B", () =>
            {
                var s1 = getStretchSprite(panelBeatmap);
                var s2 = getStretchSprite(panelSet);
                var s3 = getStretchSprite(panelStandalone);

                Color4 expectedActive = new Color4(80, 120, 160, 255);
                Color4 expectedInactive = new Color4(150, 200, 100, 255);

                Assert.That(s1.Texture, Is.Not.Null);
                Assert.That(s1.Texture!.Width, Is.EqualTo(240).Within(0.1f));
                Assert.That(s2.Texture, Is.Not.Null);
                Assert.That(s2.Texture!.Width, Is.EqualTo(240).Within(0.1f));
                Assert.That(s3.Texture, Is.Not.Null);
                Assert.That(s3.Texture!.Width, Is.EqualTo(240).Within(0.1f));
                Assert.That(hasTextWithColour(panelBeatmap, expectedActive), Is.True);
                Assert.That(hasTextWithColour(panelSet, expectedInactive), Is.True);
                Assert.That(hasTextWithColour(panelStandalone, expectedActive), Is.True);
            });

            AddStep("switch back to unskinned Argon", () => skinManager.CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged());

            AddStep("assert panels revert to default classic textures and colours", () =>
            {
                var s1 = getStretchSprite(panelBeatmap);
                var s2 = getStretchSprite(panelSet);
                var s3 = getStretchSprite(panelStandalone);

                Assert.That(s1.Texture, Is.Not.Null);
                Assert.That(s1.Texture!.Width, Is.Not.EqualTo(240));
                Assert.That(s2.Texture, Is.Not.Null);
                Assert.That(s2.Texture!.Width, Is.Not.EqualTo(240));
                Assert.That(s3.Texture, Is.Not.Null);
                Assert.That(s3.Texture!.Width, Is.Not.EqualTo(240));
                Assert.That(hasTextWithColour(panelBeatmap, Color4.Black), Is.True);
                Assert.That(hasTextWithColour(panelSet, Color4.White), Is.True);
                Assert.That(hasTextWithColour(panelStandalone, Color4.Black), Is.True);
            });
        }

        [Test]
        public void TestSongSelectChromeAndMenuSkinReload()
        {
            Live<SkinInfo> skinFull = null!;

            StableSongSelectHeader header = null!;
            StableSongSelectFooter footer = null!;
            BeatmapLeaderboardScore scoreRow = null!;
            StableUserPanel userPanel = null!;
            ButtonSystem buttonSystem = null!;
            StableMainMenuContent menuContent = null!;

            Texture? topTexBeforeReload = null;
            Texture? bottomTexBeforeReload = null;
            Texture? modeMedBeforeReload = null;
            Texture? rankTexBeforeReload = null;
            Texture? userBgBeforeReload = null;
            Texture? npBeforeReload = null;
            Texture? pillBeforeReload = null;
            Texture? directBeforeReload = null;

            AddStep("import full test skin", () =>
            {
                skinFull = importTestSkin(skinManager, "full-chrome-skin",
                    new Dictionary<string, (int, int, Rgba32)>
                    {
                        ["songselect-top.png"] = (321, 55, new Rgba32(50, 80, 120, 255)),
                        ["selection-tab.png"] = (88, 19, new Rgba32(180, 40, 40, 255)),
                        ["songselect-bottom.png"] = (400, 80, new Rgba32(40, 60, 90, 255)),
                        ["mode-osu-med.png"] = (64, 64, new Rgba32(255, 120, 180, 255)),
                        ["mode-taiko-med.png"] = (64, 64, new Rgba32(255, 80, 80, 255)),
                        ["mode-fruits-med.png"] = (64, 64, new Rgba32(80, 220, 120, 255)),
                        ["mode-mania-med.png"] = (64, 64, new Rgba32(120, 120, 255, 255)),
                        ["ranking-S-small.png"] = (33, 37, new Rgba32(255, 220, 50, 255)),
                        ["user-bg.png"] = (111, 31, new Rgba32(60, 70, 80, 255)),
                        ["user-border.png"] = (113, 33, new Rgba32(255, 255, 255, 255)),
                        ["levelbar-bg.png"] = (115, 11, new Rgba32(40, 40, 40, 255)),
                        ["levelbar.png"] = (117, 13, new Rgba32(250, 180, 20, 255)),
                        ["menu-np.png"] = (91, 23, new Rgba32(120, 200, 255, 255)),
                        ["menu-button-play.png"] = (210, 50, new Rgba32(100, 80, 200, 255)),
                        ["menu-button-play-over.png"] = (210, 50, new Rgba32(140, 120, 240, 255)),
                        ["menu-osudirect.png"] = (95, 82, new Rgba32(100, 220, 60, 255)),
                        ["menu-osudirect-over.png"] = (95, 82, new Rgba32(140, 255, 100, 255)),
                    });
            });

            AddStep("create song select chrome, leaderboard score, user panel, and menu", () =>
            {
                var filterControl = new FilterControl { Alpha = 0 };
                var modOverlay = new ModSelectOverlay { State = { Value = Visibility.Hidden } };
                var testScore = new ScoreInfo
                {
                    Position = 1,
                    Rank = ScoreRank.S,
                    Accuracy = 0.98,
                    MaxCombo = 200,
                    TotalScore = 900_000,
                    Ruleset = new OsuRuleset().RulesetInfo,
                    User = new APIUser { Id = 2, Username = "Player" },
                    Date = DateTimeOffset.Now,
                };

                Children = new Drawable[]
                {
                    filterControl,
                    modOverlay,
                    new Container
                    {
                        Size = new Vector2(1366, 768),
                        Children = new Drawable[]
                        {
                            header = new StableSongSelectHeader(filterControl) { State = { Value = Visibility.Visible } },
                            footer = new StableSongSelectFooter(modOverlay, () => { }, () => { }, () => { }, () => { })
                            {
                                State = { Value = Visibility.Visible },
                            },
                            scoreRow = new BeatmapLeaderboardScore(testScore)
                            {
                                Y = 140,
                                Width = 400,
                                RelativeSizeAxes = Axes.None,
                            },
                            userPanel = new StableUserPanel
                            {
                                Y = 210,
                            },
                            buttonSystem = new ButtonSystem
                            {
                                Alpha = 0,
                                State = ButtonSystemState.TopLevel,
                            },
                            menuContent = new StableMainMenuContent(buttonSystem),
                        },
                    },
                };
                buttonSystem.State = ButtonSystemState.TopLevel;
            });

            AddUntilStep("wait components loaded", () =>
                header.IsLoaded && footer.IsLoaded && scoreRow.IsLoaded && userPanel.IsLoaded && menuContent.IsLoaded);

            AddStep("assert initial Argon skin uses default classic textures", () =>
            {
                Assert.That(getHeaderTopSprite(header).Texture?.Width, Is.Not.EqualTo(321));
                Assert.That(getHeaderTabSprites(header).All(s => s.Texture == null || !Precision.AlmostEquals(s.Texture.Width, 88)), Is.True);
                Assert.That(getFooterBottomSprite(footer).Texture?.Width, Is.Not.EqualTo(400));
                Assert.That(getModeMenuMedSprites(footer).All(s => s.Texture == null || !Precision.AlmostEquals(s.Texture.Width, 64)), Is.True);
                Assert.That(getLeaderboardRankSprite(scoreRow).Texture?.Width, Is.Not.EqualTo(33));
                Assert.That(getUserBgSprite(userPanel).Texture?.Width, Is.Not.EqualTo(111));
                Assert.That(getUserBorderSprite(userPanel).Texture?.Width, Is.Not.EqualTo(113));
                Assert.That(getMenuNpSprite(menuContent).Texture?.Width, Is.Not.EqualTo(91));
                Assert.That(getPillNormalSprite(getMenuPlayPill(menuContent)).Texture?.Width, Is.Not.EqualTo(210));
                Assert.That(getDirectNormalSprite(getMenuOsuDirectTab(menuContent)).Texture?.Width, Is.Not.EqualTo(95));
            });

            AddStep("switch to full test skin", () => skinManager.CurrentSkinInfo.Value = skinFull);

            AddStep("assert all components update to full skin textures", () =>
            {
                var topSprite = getHeaderTopSprite(header);
                var tabSprites = getHeaderTabSprites(header);
                var bottomSprite = getFooterBottomSprite(footer);
                var modeMedSprites = getModeMenuMedSprites(footer);
                var rankSprite = getLeaderboardRankSprite(scoreRow);
                var userBgSprite = getUserBgSprite(userPanel);
                var borderSprite = getUserBorderSprite(userPanel);
                var levelBgSprite = getLevelBarBgSprite(userPanel);
                var levelFillSprite = getLevelBarFillSprite(userPanel);
                var npSprite = getMenuNpSprite(menuContent);
                var playPill = getMenuPlayPill(menuContent);
                var playNormalSprite = getPillNormalSprite(playPill);
                var directTab = getMenuOsuDirectTab(menuContent);
                var directNormalSprite = getDirectNormalSprite(directTab);

                topTexBeforeReload = topSprite.Texture;
                bottomTexBeforeReload = bottomSprite.Texture;
                modeMedBeforeReload = modeMedSprites.First().Texture;
                rankTexBeforeReload = rankSprite.Texture;
                userBgBeforeReload = userBgSprite.Texture;
                npBeforeReload = npSprite.Texture;
                pillBeforeReload = playNormalSprite.Texture;
                directBeforeReload = directNormalSprite.Texture;

                Assert.That(topSprite.Texture, Is.Not.Null);
                Assert.That(topSprite.Texture!.Width, Is.EqualTo(321).Within(0.1f));
                Assert.That(topSprite.Alpha, Is.EqualTo(1));
                Assert.That(tabSprites.All(s => s.Texture != null && Precision.AlmostEquals(s.Texture.Width, 88) && s.Alpha == 1), Is.True);
                Assert.That(bottomSprite.Texture, Is.Not.Null);
                Assert.That(bottomSprite.Texture!.Width, Is.EqualTo(400).Within(0.1f));
                Assert.That(bottomSprite.Alpha, Is.EqualTo(1));
                Assert.That(modeMedSprites.All(s => s.Texture != null && Precision.AlmostEquals(s.Texture.Width, 64)), Is.True);
                Assert.That(rankSprite.Texture, Is.Not.Null);
                Assert.That(rankSprite.Texture!.Width, Is.EqualTo(33).Within(0.1f));
                Assert.That(rankSprite.Alpha, Is.EqualTo(1));
                Assert.That(userBgSprite.Texture, Is.Not.Null);
                Assert.That(userBgSprite.Texture!.Width, Is.EqualTo(111).Within(0.1f));
                Assert.That(userBgSprite.Alpha, Is.EqualTo(1));
                Assert.That(borderSprite.Texture, Is.Not.Null);
                Assert.That(borderSprite.Texture!.Width, Is.EqualTo(113).Within(0.1f));
                Assert.That(borderSprite.Alpha, Is.EqualTo(1));
                Assert.That(levelBgSprite.Texture, Is.Not.Null);
                Assert.That(levelBgSprite.Texture!.Width, Is.EqualTo(115).Within(0.1f));
                Assert.That(levelBgSprite.Alpha, Is.EqualTo(1));
                Assert.That(levelFillSprite.Texture, Is.Not.Null);
                Assert.That(levelFillSprite.Texture!.Width, Is.EqualTo(117).Within(0.1f));
                Assert.That(levelFillSprite.Alpha, Is.EqualTo(1));
                Assert.That(npSprite.Texture, Is.Not.Null);
                Assert.That(npSprite.Texture!.Width, Is.EqualTo(91).Within(0.1f));
                Assert.That(npSprite.Alpha, Is.EqualTo(1));
                Assert.That(playPill.Width, Is.EqualTo(210).Within(0.1f));
                Assert.That(playNormalSprite.Texture, Is.Not.Null);
                Assert.That(playNormalSprite.Texture!.Width, Is.EqualTo(210).Within(0.1f));
                Assert.That(directTab.Width, Is.EqualTo(95).Within(0.1f));
                Assert.That(directNormalSprite.Texture, Is.Not.Null);
                Assert.That(directNormalSprite.Texture!.Width, Is.EqualTo(95).Within(0.1f));
            });

            AddStep("reload current skin", () => skinManager.ReloadCurrentSkin());

            AddStep("assert ReloadCurrentSkin re-instantiates textures across all components", () =>
            {
                var topSprite = getHeaderTopSprite(header);
                var bottomSprite = getFooterBottomSprite(footer);
                var modeMedSprite = getModeMenuMedSprites(footer).First();
                var rankSprite = getLeaderboardRankSprite(scoreRow);
                var userBgSprite = getUserBgSprite(userPanel);
                var npSprite = getMenuNpSprite(menuContent);
                var playNormalSprite = getPillNormalSprite(getMenuPlayPill(menuContent));
                var directNormalSprite = getDirectNormalSprite(getMenuOsuDirectTab(menuContent));

                Assert.That(topSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(topSprite.Texture, topTexBeforeReload), Is.False);
                Assert.That(bottomSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(bottomSprite.Texture, bottomTexBeforeReload), Is.False);
                Assert.That(modeMedSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(modeMedSprite.Texture, modeMedBeforeReload), Is.False);
                Assert.That(rankSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(rankSprite.Texture, rankTexBeforeReload), Is.False);
                Assert.That(userBgSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(userBgSprite.Texture, userBgBeforeReload), Is.False);
                Assert.That(npSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(npSprite.Texture, npBeforeReload), Is.False);
                Assert.That(playNormalSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(playNormalSprite.Texture, pillBeforeReload), Is.False);
                Assert.That(directNormalSprite.Texture, Is.Not.Null);
                Assert.That(ReferenceEquals(directNormalSprite.Texture, directBeforeReload), Is.False);
            });

            AddStep("switch back to unskinned Argon", () => skinManager.CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged());

            AddStep("assert all components cleanly revert to default classic textures", () =>
            {
                Assert.That(getHeaderTopSprite(header).Texture?.Width, Is.Not.EqualTo(321));
                Assert.That(getHeaderTabSprites(header).All(s => s.Texture == null || !Precision.AlmostEquals(s.Texture.Width, 88)), Is.True);
                Assert.That(getFooterBottomSprite(footer).Texture?.Width, Is.Not.EqualTo(400));
                Assert.That(getModeMenuMedSprites(footer).All(s => s.Texture == null || !Precision.AlmostEquals(s.Texture.Width, 64)), Is.True);
                Assert.That(getLeaderboardRankSprite(scoreRow).Texture?.Width, Is.Not.EqualTo(33));
                Assert.That(getUserBgSprite(userPanel).Texture?.Width, Is.Not.EqualTo(111));
                Assert.That(getUserBorderSprite(userPanel).Texture?.Width, Is.Not.EqualTo(113));
                Assert.That(getLevelBarBgSprite(userPanel).Texture?.Width, Is.Not.EqualTo(115));
                Assert.That(getLevelBarFillSprite(userPanel).Texture?.Width, Is.Not.EqualTo(117));
                Assert.That(getMenuNpSprite(menuContent).Texture?.Width, Is.Not.EqualTo(91));
                Assert.That(getPillNormalSprite(getMenuPlayPill(menuContent)).Texture?.Width, Is.Not.EqualTo(210));
                Assert.That(getDirectNormalSprite(getMenuOsuDirectTab(menuContent)).Texture?.Width, Is.Not.EqualTo(95));
            });
        }

        [Test]
        public void TestFallbackBoxToggleWhenClassicTexturesUnavailable()
        {
            SkinManager isolatedSkins = null!;
            Live<SkinInfo> skinFull = null!;

            PanelBeatmap panelBeatmap = null!;
            PanelBeatmapSet panelSet = null!;
            PanelBeatmapStandalone panelStandalone = null!;
            StableSongSelectHeader header = null!;
            StableSongSelectFooter footer = null!;
            BeatmapLeaderboardScore scoreRow = null!;
            StableUserPanel userPanel = null!;
            ButtonSystem buttonSystem = null!;
            StableMainMenuContent menuContent = null!;

            AddStep("create isolated SkinManager without default classic textures and import full skin", () =>
            {
                isolatedSkins = new SkinManager(LocalStorage, Realm, host, new ResourceStore<byte[]>(), audio, Scheduler);
                isolatedSkins.CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged();

                skinFull = importTestSkin(isolatedSkins, "fallback-toggle-skin",
                    new Dictionary<string, (int, int, Rgba32)>
                    {
                        ["menu-button-background.png"] = (200, 50, new Rgba32(100, 150, 200, 255)),
                        ["songselect-top.png"] = (321, 55, new Rgba32(50, 80, 120, 255)),
                        ["selection-tab.png"] = (88, 19, new Rgba32(180, 40, 40, 255)),
                        ["songselect-bottom.png"] = (400, 80, new Rgba32(40, 60, 90, 255)),
                        ["ranking-S-small.png"] = (33, 37, new Rgba32(255, 220, 50, 255)),
                        ["user-bg.png"] = (111, 31, new Rgba32(60, 70, 80, 255)),
                        ["user-border.png"] = (113, 33, new Rgba32(255, 255, 255, 255)),
                        ["levelbar-bg.png"] = (115, 11, new Rgba32(40, 40, 40, 255)),
                        ["levelbar.png"] = (117, 13, new Rgba32(250, 180, 20, 255)),
                        ["menu-np.png"] = (91, 23, new Rgba32(120, 200, 255, 255)),
                        ["menu-button-play.png"] = (210, 50, new Rgba32(100, 80, 200, 255)),
                        ["menu-button-play-over.png"] = (210, 50, new Rgba32(140, 120, 240, 255)),
                        ["menu-osudirect.png"] = (95, 82, new Rgba32(100, 220, 60, 255)),
                        ["menu-osudirect-over.png"] = (95, 82, new Rgba32(140, 255, 100, 255)),
                    });
            });

            AddStep("create all components under isolated SkinManager (unskinned)", () =>
            {
                var filterControl = new FilterControl { Alpha = 0 };
                var modOverlay = new ModSelectOverlay { State = { Value = Visibility.Hidden } };
                var testScore = new ScoreInfo
                {
                    Position = 1,
                    Rank = ScoreRank.S,
                    Accuracy = 0.98,
                    MaxCombo = 200,
                    TotalScore = 900_000,
                    Ruleset = new OsuRuleset().RulesetInfo,
                    User = new APIUser { Id = 2, Username = "Player" },
                    Date = DateTimeOffset.Now,
                };

                Children = new Drawable[]
                {
                    new DependencyProvidingContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        CachedDependencies = new (Type, object)[]
                        {
                            (typeof(SkinManager), isolatedSkins),
                            (typeof(ISkinSource), isolatedSkins),
                        },
                        Children = new Drawable[]
                        {
                            filterControl,
                            modOverlay,
                            new Container
                            {
                                Size = new Vector2(1366, 768),
                                Children = new Drawable[]
                                {
                                    panelBeatmap = new PanelBeatmap
                                    {
                                        Width = 500,
                                        Item = new CarouselItem(new GroupedBeatmap(null, testBeatmap)),
                                        Selected = { Value = true },
                                    },
                                    panelSet = new PanelBeatmapSet
                                    {
                                        Y = 85,
                                        Width = 500,
                                        Item = new CarouselItem(new GroupedBeatmapSet(null, testBeatmapSet)),
                                    },
                                    panelStandalone = new PanelBeatmapStandalone
                                    {
                                        Y = 170,
                                        Width = 500,
                                        Item = new CarouselItem(new GroupedBeatmap(null, testBeatmap)),
                                        Selected = { Value = true },
                                    },
                                    header = new StableSongSelectHeader(filterControl) { State = { Value = Visibility.Visible } },
                                    footer = new StableSongSelectFooter(modOverlay, () => { }, () => { }, () => { }, () => { })
                                    {
                                        State = { Value = Visibility.Visible },
                                    },
                                    scoreRow = new BeatmapLeaderboardScore(testScore)
                                    {
                                        Y = 260,
                                        Width = 400,
                                        RelativeSizeAxes = Axes.None,
                                    },
                                    userPanel = new StableUserPanel
                                    {
                                        Y = 320,
                                    },
                                    buttonSystem = new ButtonSystem
                                    {
                                        Alpha = 0,
                                        State = ButtonSystemState.TopLevel,
                                    },
                                    menuContent = new StableMainMenuContent(buttonSystem),
                                },
                            },
                        },
                    },
                };
                buttonSystem.State = ButtonSystemState.TopLevel;
            });

            AddUntilStep("wait isolated components loaded", () =>
                panelBeatmap.IsLoaded && panelSet.IsLoaded && panelStandalone.IsLoaded
                && header.IsLoaded && footer.IsLoaded && scoreRow.IsLoaded && userPanel.IsLoaded && menuContent.IsLoaded);

            AddStep("assert unskinned state shows fallback boxes and hides skinned sprites", () =>
            {
                Assert.That(getStretchSprite(panelBeatmap).Alpha, Is.EqualTo(0));
                Assert.That(getStretchSprite(panelSet).Alpha, Is.EqualTo(0));
                Assert.That(getStretchSprite(panelStandalone).Alpha, Is.EqualTo(0));
                Assert.That(getHeaderTopSprite(header).Alpha, Is.EqualTo(0));
                Assert.That(getHeaderTabSprites(header).All(s => s.Alpha == 0), Is.True);
                Assert.That(getFooterBottomSprite(footer).Alpha, Is.EqualTo(0));
                Assert.That(getLeaderboardRankSprite(scoreRow).Alpha, Is.EqualTo(0));
                Assert.That(scoreRow.ChildrenOfType<DrawableRank>().Single().Alpha, Is.EqualTo(1));
                Assert.That(getUserBgSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getUserBorderSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getLevelBarBgSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getLevelBarFillSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getMenuNpSprite(menuContent).Alpha, Is.EqualTo(0));
                Assert.That(getMenuPlayPill(menuContent).Width, Is.EqualTo(360).Within(0.1f));
                Assert.That(getMenuOsuDirectTab(menuContent).Width, Is.EqualTo(115).Within(0.1f));
            });

            AddStep("switch isolated SkinManager to full skin", () => isolatedSkins.CurrentSkinInfo.Value = skinFull);

            AddStep("assert skinned state shows sprites and hides fallback boxes", () =>
            {
                Assert.That(getStretchSprite(panelBeatmap).Alpha, Is.GreaterThan(0.5f));
                Assert.That(getStretchSprite(panelSet).Alpha, Is.GreaterThan(0.5f));
                Assert.That(getStretchSprite(panelStandalone).Alpha, Is.GreaterThan(0.5f));
                Assert.That(getHeaderTopSprite(header).Alpha, Is.EqualTo(1));
                Assert.That(getHeaderTabSprites(header).All(s => s.Alpha == 1 && s.Texture != null), Is.True);
                Assert.That(getFooterBottomSprite(footer).Alpha, Is.EqualTo(1));
                Assert.That(getLeaderboardRankSprite(scoreRow).Alpha, Is.EqualTo(1));
                Assert.That(scoreRow.ChildrenOfType<DrawableRank>().Single().Alpha, Is.EqualTo(0));
                Assert.That(getUserBgSprite(userPanel).Alpha, Is.EqualTo(1));
                Assert.That(getUserBorderSprite(userPanel).Alpha, Is.EqualTo(1));
                Assert.That(getLevelBarBgSprite(userPanel).Alpha, Is.EqualTo(1));
                Assert.That(getLevelBarFillSprite(userPanel).Alpha, Is.EqualTo(1));
                Assert.That(getMenuNpSprite(menuContent).Alpha, Is.EqualTo(1));
                Assert.That(getMenuPlayPill(menuContent).Width, Is.EqualTo(210).Within(0.1f));
                Assert.That(getMenuOsuDirectTab(menuContent).Width, Is.EqualTo(95).Within(0.1f));
            });

            AddStep("switch isolated SkinManager back to unskinned Argon", () => isolatedSkins.CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged());

            AddStep("assert unskinned state cleanly restores all fallback boxes and sizes", () =>
            {
                Assert.That(getStretchSprite(panelBeatmap).Texture, Is.Null);
                Assert.That(getStretchSprite(panelBeatmap).Alpha, Is.EqualTo(0));
                Assert.That(getStretchSprite(panelSet).Texture, Is.Null);
                Assert.That(getStretchSprite(panelSet).Alpha, Is.EqualTo(0));
                Assert.That(getStretchSprite(panelStandalone).Texture, Is.Null);
                Assert.That(getStretchSprite(panelStandalone).Alpha, Is.EqualTo(0));
                Assert.That(getHeaderTopSprite(header).Texture, Is.Null);
                Assert.That(getHeaderTopSprite(header).Alpha, Is.EqualTo(0));
                Assert.That(getHeaderTabSprites(header).All(s => s.Texture == null && s.Alpha == 0), Is.True);
                Assert.That(getFooterBottomSprite(footer).Texture, Is.Null);
                Assert.That(getFooterBottomSprite(footer).Alpha, Is.EqualTo(0));
                Assert.That(getLeaderboardRankSprite(scoreRow).Texture, Is.Null);
                Assert.That(getLeaderboardRankSprite(scoreRow).Alpha, Is.EqualTo(0));
                Assert.That(scoreRow.ChildrenOfType<DrawableRank>().Single().Alpha, Is.EqualTo(1));
                Assert.That(getUserBgSprite(userPanel).Texture, Is.Null);
                Assert.That(getUserBgSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getUserBorderSprite(userPanel).Texture, Is.Null);
                Assert.That(getUserBorderSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getLevelBarBgSprite(userPanel).Texture, Is.Null);
                Assert.That(getLevelBarBgSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getLevelBarFillSprite(userPanel).Texture, Is.Null);
                Assert.That(getLevelBarFillSprite(userPanel).Alpha, Is.EqualTo(0));
                Assert.That(getMenuNpSprite(menuContent).Texture, Is.Null);
                Assert.That(getMenuNpSprite(menuContent).Alpha, Is.EqualTo(0));
                Assert.That(getMenuPlayPill(menuContent).Width, Is.EqualTo(360).Within(0.1f));
                Assert.That(getMenuOsuDirectTab(menuContent).Width, Is.EqualTo(115).Within(0.1f));
            });
        }

        [Test]
        public void TestFooter16By10OversizedOverlayFit()
        {
            Live<SkinInfo> wideOverlaySkin = null!;
            Container viewportHost = null!;
            StableSongSelectFooter footer = null!;

            AddStep("import skin with 1371x900 (@2x 2742x1800) selection-mode overlay", () =>
            {
                wideOverlaySkin = importTestSkin(skinManager, "wide-overlay-skin",
                    new Dictionary<string, (int, int, Rgba32)>
                    {
                        ["selection-mode@2x.png"] = (2742, 1800, new Rgba32(40, 120, 220, 220)),
                        ["selection-mode-over@2x.png"] = (2742, 1800, new Rgba32(80, 160, 255, 220)),
                    });
            });

            AddStep("create footer at 1180.9x768 (16:10)", () =>
            {
                var modOverlay = new ModSelectOverlay { State = { Value = Visibility.Hidden } };

                Children = new Drawable[]
                {
                    modOverlay,
                    viewportHost = new Container
                    {
                        Size = new Vector2(1180.9f, 768f),
                        Child = footer = new StableSongSelectFooter(modOverlay, () => { }, () => { }, () => { }, () => { })
                        {
                            State = { Value = Visibility.Visible },
                        },
                    },
                };

                skinManager.CurrentSkinInfo.Value = wideOverlaySkin;
            });

            AddUntilStep("wait footer loaded", () => footer.IsLoaded);
            AddWaitStep("wait layout update", 2);

            AddStep("assert 1180.9x768 fits 1371x900 overlay within DrawWidth and preserves 77x90 hitbox", () =>
            {
                var modeButton = getFooterModeButton(footer);
                var normalContainer = getButtonNormalContainer(modeButton);

                float expectedFitX = (1180.9f - modeButton.X) / 1371f;
                float drawnRight = modeButton.X + normalContainer.DrawWidth * normalContainer.Scale.X;

                Vector2 insideHitbox = modeButton.ToScreenSpace(new Vector2(38f, modeButton.DrawHeight - 45f));
                Vector2 outsideHitbox = modeButton.ToScreenSpace(new Vector2(85f, modeButton.DrawHeight - 45f));

                Assert.That(modeButton.X, Is.EqualTo(224f).Within(0.01f));
                Assert.That(normalContainer.DrawWidth, Is.EqualTo(1371f).Within(1f));
                Assert.That(normalContainer.Scale.X, Is.EqualTo(expectedFitX).Within(0.005f));
                Assert.That(normalContainer.Scale.Y, Is.EqualTo(1f).Within(0.001f));
                Assert.That(drawnRight, Is.LessThanOrEqualTo(footer.DrawWidth + 0.01f));
                Assert.That(modeButton.ReceivePositionalInputAt(insideHitbox), Is.True);
                Assert.That(modeButton.ReceivePositionalInputAt(outsideHitbox), Is.False);
            });

            AddStep("resize viewport to 1228.8x768 (16:10)", () => viewportHost.Size = new Vector2(1228.8f, 768f));
            AddWaitStep("wait layout update", 2);

            AddStep("assert 1228.8x768 scales overlay proportionally within DrawWidth", () =>
            {
                var modeButton = getFooterModeButton(footer);
                var normalContainer = getButtonNormalContainer(modeButton);

                float expectedFitX = (1228.8f - modeButton.X) / 1371f;
                float drawnRight = modeButton.X + normalContainer.DrawWidth * normalContainer.Scale.X;

                Assert.That(normalContainer.Scale.X, Is.EqualTo(expectedFitX).Within(0.005f));
                Assert.That(normalContainer.Scale.Y, Is.EqualTo(1f).Within(0.001f));
                Assert.That(drawnRight, Is.LessThanOrEqualTo(footer.DrawWidth + 0.01f));
            });

            AddStep("resize viewport to 1600x768 (wide)", () => viewportHost.Size = new Vector2(1600f, 768f));
            AddWaitStep("wait layout update", 2);

            AddStep("assert wide viewport resets overlay scale to Vector2.One", () =>
            {
                var modeButton = getFooterModeButton(footer);
                var normalContainer = getButtonNormalContainer(modeButton);
                Assert.That(normalContainer.Scale.X, Is.EqualTo(1f).Within(0.001f));
                Assert.That(normalContainer.Scale.Y, Is.EqualTo(1f).Within(0.001f));
            });
        }

        private static Sprite getStretchSprite(Panel panel) =>
            panel.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.FillMode == FillMode.Stretch);

        private static bool hasTextWithColour(Drawable root, Color4 colour) =>
            root.ChildrenOfType<OsuSpriteText>().Any(t =>
            {
                Color4 actual = t.Colour.AverageColour;
                return Precision.AlmostEquals(actual.R, colour.R, 0.02f)
                       && Precision.AlmostEquals(actual.G, colour.G, 0.02f)
                       && Precision.AlmostEquals(actual.B, colour.B, 0.02f);
            });

        private static Sprite getHeaderTopSprite(StableSongSelectHeader header) =>
            header.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.Anchor == Anchor.TopLeft && s.Origin == Anchor.TopLeft);

        private static List<Sprite> getHeaderTabSprites(StableSongSelectHeader header) =>
            header.ChildrenOfType<Sprite>().Where(s => s.GetType() == typeof(Sprite) && s.Origin == Anchor.BottomLeft && s.FillMode == FillMode.Stretch).ToList();

        private static Sprite getFooterBottomSprite(StableSongSelectFooter footer) =>
            footer.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.Anchor == Anchor.BottomLeft && s.Origin == Anchor.BottomLeft && s.RelativeSizeAxes == Axes.X);

        private static List<Sprite> getModeMenuMedSprites(StableSongSelectFooter footer) =>
            footer.ChildrenOfType<Sprite>().Where(s => s.GetType() == typeof(Sprite) && s.Anchor == Anchor.CentreLeft && s.Origin == Anchor.Centre).ToList();

        private static OsuClickableContainer getFooterModeButton(StableSongSelectFooter footer) =>
            footer.ChildrenOfType<OsuClickableContainer>().First(c => c.Anchor == Anchor.BottomLeft && Precision.AlmostEquals(c.X, 224f));

        private static Container getButtonNormalContainer(OsuClickableContainer button) =>
            button.ChildrenOfType<Container>().First(c => c != button && c.Anchor == Anchor.BottomLeft && c.Origin == Anchor.BottomLeft && c.AutoSizeAxes == Axes.Both);

        private static Sprite getLeaderboardRankSprite(BeatmapLeaderboardScore row) =>
            row.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.FillMode == FillMode.Fit && s.Size == new Vector2(24, 28));

        private static Sprite getUserBgSprite(StableUserPanel panel) =>
            panel.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.RelativeSizeAxes == Axes.Both && s.Colour != Color4.Black);

        private static Sprite getUserBorderSprite(StableUserPanel panel) =>
            panel.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.RelativeSizeAxes == Axes.Both && s.Colour == Color4.Black);

        private static Sprite getLevelBarBgSprite(StableUserPanel panel) =>
            panel.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.Size == new Vector2(180f, 10f) && s.Colour == Color4.White);

        private static Sprite getLevelBarFillSprite(StableUserPanel panel) =>
            panel.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.Size == new Vector2(180f, 10f) && s.Colour == new Color4(252, 184, 6, 255));

        private static Sprite getMenuNpSprite(StableMainMenuContent menu) =>
            menu.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.Anchor == Anchor.TopRight && s.Origin == Anchor.TopLeft);

        private static OsuClickableContainer getMenuPlayPill(StableMainMenuContent menu) =>
            menu.ChildrenOfType<Container>().First(c => c.Anchor == Anchor.Centre && c.Origin == Anchor.CentreLeft)
                .ChildrenOfType<OsuClickableContainer>().First();

        private static Sprite getPillNormalSprite(OsuClickableContainer pill) =>
            pill.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.Anchor == Anchor.CentreLeft && s.Origin == Anchor.CentreLeft);

        private static OsuClickableContainer getMenuOsuDirectTab(StableMainMenuContent menu) =>
            menu.ChildrenOfType<OsuClickableContainer>().Last(c => c.Anchor == Anchor.CentreRight);

        private static Sprite getDirectNormalSprite(OsuClickableContainer tab) =>
            tab.ChildrenOfType<Sprite>().First(s => s.GetType() == typeof(Sprite) && s.Anchor == Anchor.CentreRight && s.Origin == Anchor.CentreRight);

        private static Live<SkinInfo> importTestSkin(
            SkinManager targetSkinManager,
            string name,
            Dictionary<string, (int Width, int Height, Rgba32 Colour)> textures,
            Color4? activeText = null,
            Color4? inactiveText = null)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                string ini = $"[General]\nName: {name}\nAuthor: test\nVersion: 2.5\n[Colours]\n";
                if (activeText.HasValue)
                {
                    var c = activeText.Value;
                    ini += $"SongSelectActiveText: {(byte)(c.R * 255)},{(byte)(c.G * 255)},{(byte)(c.B * 255)}\n";
                }
                if (inactiveText.HasValue)
                {
                    var c = inactiveText.Value;
                    ini += $"SongSelectInactiveText: {(byte)(c.R * 255)},{(byte)(c.G * 255)},{(byte)(c.B * 255)}\n";
                }

                writeEntry(zip, "skin.ini", ini);

                foreach (var (filename, (w, h, colour)) in textures)
                    writePngEntry(zip, filename, w, h, colour);
            }

            ms.Position = 0;
            return targetSkinManager.Import(new ImportTask(ms, $"{name}.osk")).GetResultSafely()!;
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
    }
}
