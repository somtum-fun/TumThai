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
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Database;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osu.Game.Tests.Gameplay;
using osuTK;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestSceneLegacyComboBurst : OsuTestScene
    {
        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        [Resolved]
        private IRenderer renderer { get; set; } = null!;

        private ScoreProcessor scoreProcessor = null!;
        private TestGameplayClock gameplayClock = null!;
        private LegacyComboBurst comboBurst = null!;
        private Container hostContainer = null!;

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            Ruleset.Value = new OsuRuleset().RulesetInfo;
            skinManager.CurrentSkinInfo.SetDefault();
            scoreProcessor = TestGameplayState.Create(new OsuRuleset()).ScoreProcessor;
            gameplayClock = new TestGameplayClock(Clock);
            Clear();
        });

        [Test]
        public void TestComboThresholdsAndAlternatingSides()
        {
            Live<SkinInfo> testSkin = null!;
            Sprite? rightSprite = null;

            AddStep("import 2-frame burst skin and mount", () =>
            {
                testSkin = importBurstSkin("burst-2-frames", ("comboburst-0.png", 100, 200), ("comboburst-1.png", 120, 220));
                skinManager.CurrentSkinInfo.Value = testSkin;
                mountWithThemeHudSkin();
            });

            AddStep("set combo 29 (no burst)", () => scoreProcessor.Combo.Value = 29);
            AddAssert("no burst at 29", () => !comboBurst.ChildrenOfType<Sprite>().Any());

            AddStep("set combo 30 (left burst frame 0)", () => scoreProcessor.Combo.Value = 30);
            AddAssert("left burst spawned with frame 0", () =>
            {
                var sprites = comboBurst.ChildrenOfType<Sprite>().ToArray();
                if (sprites.Length != 1)
                    return false;

                var s = sprites[0];
                return s.Anchor == Anchor.BottomLeft
                       && s.Origin == Anchor.BottomLeft
                       && s.Scale == Vector2.One
                       && Precision.AlmostEquals(s.DrawWidth, 100);
            });

            AddUntilStep("left burst enters container bounds", () =>
                comboBurst.ChildrenOfType<Sprite>().First().ScreenSpaceDrawQuad.AABBFloat.IntersectsWith(comboBurst.ScreenSpaceDrawQuad.AABBFloat));

            AddStep("set combo 50 (no new burst)", () => scoreProcessor.Combo.Value = 50);
            AddAssert("still only 1 burst at 50", () => comboBurst.ChildrenOfType<Sprite>().Count() == 1);

            AddStep("set combo 60 (right burst frame 1)", () => scoreProcessor.Combo.Value = 60);
            AddAssert("right burst uses Anchor.BottomRight, Origin.BottomLeft, Scale(-1,1) and frame 1", () =>
            {
                rightSprite = comboBurst.ChildrenOfType<Sprite>().LastOrDefault();
                return rightSprite != null
                       && rightSprite.Anchor == Anchor.BottomRight
                       && rightSprite.Origin == Anchor.BottomLeft
                       && rightSprite.Scale == new Vector2(-1, 1)
                       && Precision.AlmostEquals(rightSprite.DrawWidth, 120);
            });

            AddUntilStep("right burst slides on-screen inside container bounds", () =>
            {
                if (rightSprite == null)
                    return false;

                var burstRect = rightSprite.ScreenSpaceDrawQuad.AABBFloat;
                var hostRect = comboBurst.ScreenSpaceDrawQuad.AABBFloat;
                return burstRect.IntersectsWith(hostRect) && burstRect.Right <= hostRect.Right + 1f;
            });

            AddStep("set combo 100 (wraps to left frame 0)", () => scoreProcessor.Combo.Value = 100);
            AddAssert("100 triggers left frame 0", () =>
            {
                var s = comboBurst.ChildrenOfType<Sprite>().Last();
                return s.Anchor == Anchor.BottomLeft && Precision.AlmostEquals(s.DrawWidth, 100);
            });

            AddStep("set combo 150 (right frame 1)", () => scoreProcessor.Combo.Value = 150);
            AddAssert("150 triggers right frame 1", () =>
            {
                var s = comboBurst.ChildrenOfType<Sprite>().Last();
                return s.Anchor == Anchor.BottomRight && s.Origin == Anchor.BottomLeft && Precision.AlmostEquals(s.DrawWidth, 120);
            });

            AddStep("rewind to 100 (must not trigger)", () =>
            {
                int countBefore = comboBurst.ChildrenOfType<Sprite>().Count();
                gameplayClock.IsRewinding = true;
                scoreProcessor.Combo.Value = 100;
                gameplayClock.IsRewinding = false;
                Assert.That(comboBurst.ChildrenOfType<Sprite>().Count(), Is.EqualTo(countBefore));
            });

            AddStep("reset combo to 0 then trigger 30", () =>
            {
                scoreProcessor.Combo.Value = 0;
                scoreProcessor.Combo.Value = 30;
            });
            AddAssert("side and frame reset to left frame 0", () =>
            {
                var s = comboBurst.ChildrenOfType<Sprite>().Last();
                return s.Anchor == Anchor.BottomLeft && Precision.AlmostEquals(s.DrawWidth, 100);
            });
        }

        [Test]
        public void TestSkipsOneByOneBlankTextureWithoutFallback()
        {
            Live<SkinInfo> blankDefaultSkin = null!;
            Live<SkinInfo> blankManiaSkin = null!;

            AddStep("import 1x1 blank comboburst skins", () =>
            {
                blankDefaultSkin = importBurstSkin("blank-burst", ("comboburst.png", 1, 1));
                blankManiaSkin = importBurstSkin("blank-mania-burst", ("comboburst-mania.png", 1, 1), ("comboburst.png", 100, 200));
            });

            AddStep("mount with 1x1 comboburst.png", () =>
            {
                skinManager.CurrentSkinInfo.Value = blankDefaultSkin;
                mountWithThemeHudSkin();
            });

            AddStep("trigger combo 30", () => scoreProcessor.Combo.Value = 30);
            AddAssert("1x1 blank comboburst.png produces zero burst sprites", () => !comboBurst.ChildrenOfType<Sprite>().Any());

            AddStep("switch to mania ruleset and 1x1 comboburst-mania.png skin", () =>
            {
                Ruleset.Value = new ManiaRuleset().RulesetInfo;
                skinManager.CurrentSkinInfo.Value = blankManiaSkin;
                mountWithThemeHudSkin();
            });

            AddStep("trigger combo 30 in mania", () => scoreProcessor.Combo.Value = 30);
            AddAssert("1x1 blank comboburst-mania.png does not fall back to comboburst.png", () => !comboBurst.ChildrenOfType<Sprite>().Any());
        }

        [Test]
        public void TestComboBurstRandomAndCustomSoundsViaGetConfig()
        {
            TrackingLegacySkin customSkin = null!;

            AddStep("mount LegacyComboBurst inside SkinProvidingContainer with config flags", () =>
            {
                customSkin = new TrackingLegacySkin(
                    renderer.CreateTexture(80, 160),
                    renderer.CreateTexture(100, 160),
                    renderer.CreateTexture(120, 160));
                customSkin.Configuration.ConfigDictionary[@"ComboBurstRandom"] = @"1";
                customSkin.Configuration.ConfigDictionary[@"CustomComboBurstSounds"] = @"1";

                var deps = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(ScoreProcessor), scoreProcessor),
                        (typeof(IGameplayClock), gameplayClock),
                    },
                    Child = new SkinProvidingContainer(customSkin)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = comboBurst = new LegacyComboBurst(),
                    }
                };

                Child = hostContainer = new Container
                {
                    Size = new Vector2(1024, 768),
                    Child = deps,
                };
            });

            AddAssert("CustomComboBurstSounds read through DisableableSkinSource", () =>
                customSkin.RequestedSamples.Contains(@"Gameplay/comboburst-0")
                && customSkin.RequestedSamples.Contains(@"Gameplay/comboburst-1")
                && customSkin.RequestedSamples.Contains(@"Gameplay/comboburst-2"));

            AddStep("trigger 15 combo bursts", () =>
            {
                int[] milestones = { 30, 60, 100, 150, 200, 250, 300, 350, 400, 450, 500, 550, 600, 650, 700 };
                foreach (int m in milestones)
                    scoreProcessor.Combo.Value = m;
            });

            AddAssert("ComboBurstRandom selects non-strictly-sequential widths", () =>
            {
                float[] widths = comboBurst.ChildrenOfType<Sprite>().Select(s => s.DrawWidth).ToArray();
                if (widths.Length != 15)
                    return false;

                float[] sequential = Enumerable.Range(0, 15).Select(i => 80f + (i % 3) * 20f).ToArray();
                return !widths.SequenceEqual(sequential);
            });
        }

        [Test]
        public void TestReloadCurrentSkinUpdatesBurstTextures()
        {
            Live<SkinInfo> skinA = null!;
            Live<SkinInfo> skinB = null!;
            Texture? textureBeforeReload = null;

            AddStep("import two burst skins", () =>
            {
                skinA = importBurstSkin("reload-burst-a", ("comboburst.png", 80, 160));
                skinB = importBurstSkin("reload-burst-b", ("comboburst.png", 140, 180));
                skinManager.CurrentSkinInfo.Value = skinA;
                mountWithThemeHudSkin();
            });

            AddStep("trigger combo 30 on skin A", () => scoreProcessor.Combo.Value = 30);
            AddAssert("skin A burst width is 80", () => Precision.AlmostEquals(comboBurst.ChildrenOfType<Sprite>().Single().DrawWidth, 80));

            AddStep("switch to skin B and trigger combo 60", () =>
            {
                skinManager.CurrentSkinInfo.Value = skinB;
                scoreProcessor.Combo.Value = 60;
            });
            AddAssert("skin B burst width is 140", () =>
            {
                var s = comboBurst.ChildrenOfType<Sprite>().Last();
                textureBeforeReload = s.Texture;
                return Precision.AlmostEquals(s.DrawWidth, 140);
            });

            AddStep("call ReloadCurrentSkin and trigger combo 100", () =>
            {
                skinManager.ReloadCurrentSkin();
                scoreProcessor.Combo.Value = 100;
            });
            AddAssert("ReloadCurrentSkin re-instantiates burst texture", () =>
            {
                var s = comboBurst.ChildrenOfType<Sprite>().Last();
                return s.Texture != null
                       && s.Texture != textureBeforeReload
                       && Precision.AlmostEquals(s.DrawWidth, 140);
            });
        }

        private void mountWithThemeHudSkin()
        {
            var deps = new DependencyProvidingContainer
            {
                RelativeSizeAxes = Axes.Both,
                CachedDependencies = new (Type, object)[]
                {
                    (typeof(ScoreProcessor), scoreProcessor),
                    (typeof(IGameplayClock), gameplayClock),
                },
                Child = new SkinProvidingContainer(new ThemeHudSkin(skinManager.DefaultClassicSkin, skinManager))
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = comboBurst = new LegacyComboBurst(),
                }
            };

            Child = hostContainer = new Container
            {
                Size = new Vector2(1024, 768),
                Child = deps,
            };
        }

        private Live<SkinInfo> importBurstSkin(string name, params (string filename, int width, int height)[] textures)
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
                    using var image = new Image<Rgba32>(width, height, new Rgba32(255, 180, 60, 255));
                    image.SaveAsPng(stream);
                }
            }

            ms.Position = 0;
            return skinManager.Import(new ImportTask(ms, $"{name}.osk")).GetResultSafely()!;
        }

        private class TrackingLegacySkin : LegacySkin
        {
            private readonly Texture[] textures;
            public readonly HashSet<string> RequestedSamples = new HashSet<string>(StringComparer.Ordinal);

            public TrackingLegacySkin(params Texture[] textures)
                : base(new SkinInfo { Name = "Tracking" }, null, null, string.Empty)
            {
                this.textures = textures;
            }

            public override Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT)
            {
                if (componentName.StartsWith("comboburst-", StringComparison.Ordinal)
                    && int.TryParse(componentName["comboburst-".Length..], out int index)
                    && index >= 0 && index < textures.Length)
                    return textures[index];

                return null;
            }

            public override ISample? GetSample(ISampleInfo sampleInfo)
            {
                foreach (string name in sampleInfo.LookupNames)
                    RequestedSamples.Add(name);

                return null;
            }
        }

        private class TestGameplayClock : IGameplayClock
        {
            private readonly IFrameBasedClock parentClock;

            public TestGameplayClock(IFrameBasedClock parentClock)
            {
                this.parentClock = parentClock;
            }

            public double StartTime => 0;
            public double GameplayStartTime => 0;
            public IAdjustableAudioComponent AdjustmentsFromMods { get; } = new AudioAdjustments();
            public IBindable<bool> IsPaused { get; } = new BindableBool();
            public bool IsRewinding { get; set; }
            public double CurrentTime => parentClock.CurrentTime;
            public double Rate => parentClock.Rate;
            public bool IsRunning => parentClock.IsRunning;
            public void ProcessFrame() { }
            public double ElapsedFrameTime => parentClock.ElapsedFrameTime;
            public double FramesPerSecond => parentClock.FramesPerSecond;
            public FrameTimeInfo TimeInfo => parentClock.TimeInfo;
        }
    }
}
