// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Online.Spectator;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Tests.NonVisual
{
    [HeadlessTest]
    public partial class SpectatorClientReconnectTest : OsuTestScene
    {
        [Test]
        public void TestWakeFromSleepDisconnectedBuffersAndFlushesFrames()
        {
            MockSpectatorClient client = null!;
            AddStep("add client", () => Add(client = new MockSpectatorClient { Connected = { Value = false } }));

            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap { BeatmapInfo = { OnlineID = 1234, Ruleset = ruleset.RulesetInfo } };
            var scoreProcessor = new ScoreProcessor(ruleset);
            scoreProcessor.ApplyBeatmap(beatmap);
            var healthProcessor = new DrainingHealthProcessor(0);
            var score = new Score
            {
                ScoreInfo =
                {
                    BeatmapInfo = beatmap.BeatmapInfo,
                    Ruleset = ruleset.RulesetInfo,
                }
            };
            var gameplayState = new GameplayState(beatmap, ruleset, score: score, scoreProcessor: scoreProcessor, healthProcessor: healthProcessor);

            AddStep("begin play while disconnected", () =>
            {
                client.BeginPlaying(777, gameplayState, score);

                for (int i = 0; i < 45; i++)
                    client.HandleFrame(new OsuReplayFrame(i * 16, new Vector2(100 + i, 100)));
            });

            AddAssert("reconnect was requested and no bundles dropped", () => client.ReconnectCalls == 1 && client.SentBundles.Count == 0);

            AddStep("simulate hub reconnected", () => client.Connected.Value = true);
            AddUntilStep("session begun and buffered bundle flushed", () => client.BeginCalls == 1 && client.SentBundles.Count >= 1);

            AddStep("push final frames and end play", () =>
            {
                client.HandleFrame(new OsuReplayFrame(900, new Vector2(200, 200)));
                client.EndPlaying(777, gameplayState);
            });

            AddUntilStep("all frames flushed before end session", () => client.EndCalls == 1 && client.TotalFramesSent >= 2);
        }

        private partial class MockSpectatorClient : SpectatorClient
        {
            public readonly BindableBool Connected = new BindableBool(true);
            public override IBindable<bool> IsConnected => Connected;

            public int ReconnectCalls { get; private set; }
            public int BeginCalls { get; private set; }
            public int EndCalls { get; private set; }
            public readonly List<FrameDataBundle> SentBundles = new List<FrameDataBundle>();
            public int TotalFramesSent { get; private set; }

            protected override Task<bool> BeginPlayingInternal(long? scoreToken, SpectatorState state)
            {
                if (!Connected.Value)
                    return Task.FromResult(false);

                BeginCalls++;
                return Task.FromResult(true);
            }

            protected override Task SendFramesInternal(long? scoreToken, FrameDataBundle bundle)
            {
                if (!Connected.Value)
                    return Task.FromException(new InvalidOperationException("Not connected"));

                SentBundles.Add(bundle);
                TotalFramesSent += bundle.Frames.Count;
                return Task.CompletedTask;
            }

            protected override Task EndPlayingInternal(long? scoreToken, SpectatedUserState finalState)
            {
                EndCalls++;
                return Task.CompletedTask;
            }

            protected override Task WatchUserInternal(int userId) => Task.CompletedTask;
            protected override Task StopWatchingUserInternal(int userId) => Task.CompletedTask;
            protected override Task DisconnectInternal() => Task.CompletedTask;

            public override Task Reconnect()
            {
                ReconnectCalls++;
                return Task.CompletedTask;
            }
        }
    }
}
