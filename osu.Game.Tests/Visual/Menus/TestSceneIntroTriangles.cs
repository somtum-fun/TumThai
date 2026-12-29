// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Testing;
using osu.Game.Screens.Menu;

namespace osu.Game.Tests.Visual.Menus
{
    [TestFixture]
    public partial class TestSceneIntroTriangles : IntroTestScene
    {
        private bool useLocalAudio;

        [Test]
        public void TestInstalledIntroKeepsExitVoice()
        {
            if (Environment.GetEnvironmentVariable("TUMTHAI_TEST_LAZER_DIR") == null)
                Assert.Ignore("Requires a local lazer audio fixture.");

            AddStep("enable local audio", () => useLocalAudio = true);
            RestartIntro();
            WaitForMenu();
            AddAssert("exit voice loaded independently", () => ((TestTriangles)Intro).HasVoice);
            AddAssert("no theme imported", () => !((TestTriangles)Intro).ImportedTheme);
            AddAssert("menu shows local song", () => Beatmap.Value.Metadata.Artist == "cYsmix" && Beatmap.Value.Metadata.Title == "triangles");
            AddAssert("menu has full track", () => MusicController.CurrentTrack.Length > 120000);
            AddUntilStep("track continues beyond intro", () => MusicController.CurrentTrack.CurrentTime > 3500);
            AddStep("pause theme", () => MusicController.Stop());
            AddUntilStep("theme paused", () => !MusicController.IsPlaying);
            AddStep("resume theme", () => MusicController.Play());
            AddUntilStep("theme resumed", () => MusicController.IsPlaying && MusicController.CurrentTrack.CurrentTime > 3500);
            AddStep("switch to gameplay beatmap", () => Beatmap.Value = CreateWorkingBeatmap(Ruleset.Value));
            AddAssert("theme did not transfer to another map", () => Beatmap.Value.Track != ((TestTriangles)Intro).IntroTrack);
            AddStep("clear local audio preference", () => useLocalAudio = false);
        }

        private partial class TestTriangles : IntroTriangles
        {
            public osu.Framework.Audio.Track.ITrack IntroTrack => Track;
            public bool HasVoice => LocalExitVoice is ISample;
            public bool ImportedTheme => UsingThemedIntro;
        }

        protected override bool IntroReliesOnTrack => true;
        protected override IntroScreen CreateScreen() => useLocalAudio
            ? new TestTriangles { LocalMusic = LocalLazerMusic.Open(Environment.GetEnvironmentVariable("TUMTHAI_TEST_LAZER_DIR")!) }
            : new IntroTriangles();
    }
}
