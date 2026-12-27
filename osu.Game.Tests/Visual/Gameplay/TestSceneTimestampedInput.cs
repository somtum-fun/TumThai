// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Input.StateChanges;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Input.Handlers;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Gameplay
{
    [HeadlessTest]
    public partial class TestSceneTimestampedInput : OsuManualInputManagerTestScene
    {
        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private bool originalFrameworkFlag;
        private bool originalContainerFlag;
        private bool originalCoalesce;

        // Test steps run after [TearDown], so restoring there would leave the flags set.
        [OneTimeSetUp]
        public void SetUpFlags()
        {
            originalFrameworkFlag = Framework.Input.InputManager.UseTimestampedInput;
            originalContainerFlag = FrameStabilityContainer.UseTimestampedInput;
            originalCoalesce = Framework.Input.InputManager.CoalesceMouseMotion;
        }

        [OneTimeTearDown]
        public void TearDownFlags()
        {
            Framework.Input.InputManager.UseTimestampedInput = originalFrameworkFlag;
            FrameStabilityContainer.UseTimestampedInput = originalContainerFlag;
            Framework.Input.InputManager.CoalesceMouseMotion = originalCoalesce;
        }

        [Test]
        public void TestAudioPollingResumesDuringBreaks()
        {
            AddStep("check audio settings across gameplay transitions", () =>
            {
                var playing = new Bindable<LocalUserPlayingState>();
                using (new PerformanceExperimentBinding(config, playing))
                {
                    config.SetValue(OsuSetting.PauseAudioDevicePolling, true);
                    Assert.That(AudioManager.PauseDevicePolling, Is.False);
                    playing.Value = LocalUserPlayingState.Playing;
                    Assert.That(AudioManager.PauseDevicePolling, Is.True);
                    playing.Value = LocalUserPlayingState.Break;
                    Assert.That(AudioManager.PauseDevicePolling, Is.False);
                    playing.Value = LocalUserPlayingState.Playing;
                    config.SetValue(OsuSetting.PauseAudioDevicePolling, false);
                    Assert.That(AudioManager.PauseDevicePolling, Is.False);
                    config.SetValue(OsuSetting.ThrottleAudioAnalysis, true);
                    Assert.That(BassAmplitudeProcessor.ThrottleUpdates, Is.True);
                    config.SetValue(OsuSetting.ThrottleAudioAnalysis, false);
                    Assert.That(BassAmplitudeProcessor.ThrottleUpdates, Is.False);
                }

                playing.Value = LocalUserPlayingState.NotPlaying;
                Assert.That(AudioManager.PauseDevicePolling, Is.False);
            });
        }

        [Test]
        public void TestStallAndFrameRateIndependentPressTiming()
        {
            ManualClock manualClock = null!;
            LinearClockMapper mapper = null!;
            FrameStabilityContainer stability = null!;
            RecordingReceiver receiver = null!;
            long baseTicks = 0;

            void setup(double startBeatmapTime, double rate)
            {
                Framework.Input.InputManager.UseTimestampedInput = true;
                FrameStabilityContainer.UseTimestampedInput = true;
                Framework.Input.InputManager.CoalesceMouseMotion = false;

                baseTicks = Stopwatch.GetTimestamp();
                manualClock = new ManualClock { CurrentTime = startBeatmapTime, Rate = rate, IsRunning = true };
                mapper = new LinearClockMapper(baseTicks, startBeatmapTime, rate);

                var rulesetInput = new TestRulesetInputManager
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = receiver = new RecordingReceiver { RelativeSizeAxes = Axes.Both },
                };

                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Clock = new FramedClock(manualClock),
                    Child = stability = new FrameStabilityContainer
                    {
                        TimestampClockMapper = mapper,
                        Child = rulesetInput,
                    },
                };
            }

            double stallHitTime = 0;
            double highFpsHitTime = 0;

            AddStep("setup stall scenario", () => setup(1000, 1.0));
            AddStep("simulate 120ms stall with press at 1053.4ms", () =>
            {
                receiver.Events.Clear();
                long pressTicks = mapper.WallTicksForBeatmapTime(1053.4);
                InputManager.Input(new KeyboardKeyInput(Key.Z, true), pressTicks);
                manualClock.CurrentTime = 1120;
            });

            AddUntilStep("wait for stall catch-up and press", () => receiver.Events.Exists(e => e.Kind == "KeyDown:Z"));
            AddStep("record stall hit time", () => stallHitTime = receiver.Events.Find(e => e.Kind == "KeyDown:Z").BeatmapTime);

            AddAssert("stall press snapped to 1053ms grid", () => stallHitTime, () => Is.EqualTo(1053).Within(0.001));

            AddStep("release key and setup high-fps scenario", () =>
            {
                InputManager.ReleaseKey(Key.Z);
                setup(1000, 1.0);
            });

            AddStep("advance clock before press", () => manualClock.CurrentTime = 1048);

            AddStep("press at 1053.4ms and advance to 1056ms", () =>
            {
                receiver.Events.Clear();
                long pressTicks = mapper.WallTicksForBeatmapTime(1053.4);
                InputManager.Input(new KeyboardKeyInput(Key.Z, true), pressTicks);
                manualClock.CurrentTime = 1056;
            });

            AddUntilStep("wait for high-fps press", () => receiver.Events.Exists(e => e.Kind == "KeyDown:Z"));
            AddStep("record high-fps hit time and release key", () =>
            {
                highFpsHitTime = receiver.Events.Find(e => e.Kind == "KeyDown:Z").BeatmapTime;
                InputManager.ReleaseKey(Key.Z);
            });

            AddAssert("low-fps stall and high-fps timing match exactly", () => highFpsHitTime, () => Is.EqualTo(stallHitTime));

            AddStep("advance past a whole millisecond", () => manualClock.CurrentTime = 1060.2);
            AddUntilStep("clock reached fractional time", () => stability.CurrentTime == 1060.2);
            AddStep("send a short key tap across frames", () =>
            {
                InputManager.Input(new KeyboardKeyInput(Key.X, true), mapper.WallTicksForBeatmapTime(1060.3));
                InputManager.Input(new KeyboardKeyInput(Key.X, false), mapper.WallTicksForBeatmapTime(1060.8));
                manualClock.CurrentTime = 1060.9;
            });
            AddAssert("no fractional judgement", () => !receiver.Events.Exists(e => e.Kind == "KeyDown:X"));
            AddStep("advance to next millisecond", () => manualClock.CurrentTime = 1061);
            AddUntilStep("both events reached the same integer time", () =>
                receiver.Events.Exists(e => e.Kind == "KeyDown:X" && e.BeatmapTime == 1061)
                && receiver.Events.Exists(e => e.Kind == "KeyUp:X" && e.BeatmapTime == 1061));

            AddStep("advance to a fractional time", () => manualClock.CurrentTime = 1070.2);
            AddUntilStep("clock reached fractional time", () => stability.CurrentTime == 1070.2);
            AddStep("queue a press for the next millisecond", () =>
            {
                InputManager.Input(new KeyboardKeyInput(Key.C, true), mapper.WallTicksForBeatmapTime(1070.6));
                manualClock.CurrentTime = 1070.9;
            });
            AddAssert("press still queued", () => !receiver.Events.Exists(e => e.Kind == "KeyDown:C"));
            AddStep("step the reference clock backwards", () => manualClock.CurrentTime = 1068);
            AddUntilStep("press survives the backwards step", () => receiver.Events.Exists(e => e.Kind == "KeyDown:C"));
            AddStep("release key", () => InputManager.ReleaseKey(Key.C));
        }

        [Test]
        public void TestMouseAndTouchReleaseTiming()
        {
            ManualClock manualClock = null!;
            LinearClockMapper mapper = null!;
            RecordingReceiver receiver = null!;

            AddStep("setup", () =>
            {
                Framework.Input.InputManager.UseTimestampedInput = true;
                FrameStabilityContainer.UseTimestampedInput = true;
                Framework.Input.InputManager.CoalesceMouseMotion = false;

                long baseTicks = Stopwatch.GetTimestamp();
                manualClock = new ManualClock { CurrentTime = 1000, Rate = 1.0, IsRunning = true };
                mapper = new LinearClockMapper(baseTicks, 1000, 1.0);

                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Clock = new FramedClock(manualClock),
                    Child = new FrameStabilityContainer
                    {
                        TimestampClockMapper = mapper,
                        Child = new TestRulesetInputManager
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = receiver = new RecordingReceiver { RelativeSizeAxes = Axes.Both },
                        },
                    },
                };
            });

            AddStep("move cursor into receiver", () => InputManager.MoveMouseTo(receiver));

            AddStep("enqueue same-frame mouse down and up", () =>
            {
                receiver.Events.Clear();
                InputManager.Input(new MouseButtonInput(MouseButton.Left, true), mapper.WallTicksForBeatmapTime(1020));
                InputManager.Input(new MouseButtonInput(MouseButton.Left, false), mapper.WallTicksForBeatmapTime(1028));
                manualClock.CurrentTime = 1040;
            });

            AddUntilStep("both mouse down and mouse up delivered", () =>
                receiver.Events.Exists(e => e.Kind == "MouseDown:Left") && receiver.Events.Exists(e => e.Kind == "MouseUp:Left"));

            AddAssert("mouse down at 1020ms", () => receiver.Events.Find(e => e.Kind == "MouseDown:Left").BeatmapTime, () => Is.EqualTo(1020).Within(0.001));
            AddAssert("mouse up at 1028ms", () => receiver.Events.Find(e => e.Kind == "MouseUp:Left").BeatmapTime, () => Is.EqualTo(1028).Within(0.001));

            AddStep("begin touch", () =>
            {
                var touch = new Touch(TouchSource.Touch1, receiver.ToScreenSpace(new Vector2(10, 10)));
                InputManager.Input(new TouchInput(touch, true), mapper.WallTicksForBeatmapTime(1045));
                manualClock.CurrentTime = 1045;
            });
            AddUntilStep("touch held", () => receiver.Events.Contains(("TouchDown", 1045)));

            AddStep("release touch at a different position", () =>
            {
                var touch = new Touch(TouchSource.Touch1, receiver.ToScreenSpace(new Vector2(20, 20)));
                InputManager.Input(new TouchInput(touch, false), mapper.WallTicksForBeatmapTime(1050.8));
                manualClock.CurrentTime = 1050.9;
            });
            AddAssert("final motion did not release the touch early", () => !receiver.Events.Exists(e => e.Kind == "TouchUp"));
            AddStep("reach the rounded release time", () => manualClock.CurrentTime = 1051);
            AddUntilStep("touch released at 1051ms", () => receiver.Events.Contains(("TouchUp", 1051)));
        }

        [Test]
        public void TestMovePressMoveReleaseOrdering()
        {
            ManualClock manualClock = null!;
            LinearClockMapper mapper = null!;
            RecordingReceiver receiver = null!;

            AddStep("setup", () =>
            {
                Framework.Input.InputManager.UseTimestampedInput = true;
                FrameStabilityContainer.UseTimestampedInput = true;
                Framework.Input.InputManager.CoalesceMouseMotion = false;

                long baseTicks = Stopwatch.GetTimestamp();
                manualClock = new ManualClock { CurrentTime = 1000, Rate = 1.0, IsRunning = true };
                mapper = new LinearClockMapper(baseTicks, 1000, 1.0);

                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Clock = new FramedClock(manualClock),
                    Child = new FrameStabilityContainer
                    {
                        TimestampClockMapper = mapper,
                        Child = new TestRulesetInputManager
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = receiver = new RecordingReceiver { RelativeSizeAxes = Axes.Both },
                        },
                    },
                };
            });

            AddStep("enqueue move-press-move-release in one frame", () =>
            {
                receiver.Events.Clear();
                Vector2 p1 = receiver.ToScreenSpace(new Vector2(10, 10));
                Vector2 p2 = receiver.ToScreenSpace(new Vector2(80, 80));
                InputManager.Input(new MousePositionAbsoluteInput { Position = p1 }, mapper.WallTicksForBeatmapTime(1010));
                InputManager.Input(new KeyboardKeyInput(Key.X, true), mapper.WallTicksForBeatmapTime(1010));
                InputManager.Input(new MousePositionAbsoluteInput { Position = p2 }, mapper.WallTicksForBeatmapTime(1030));
                InputManager.Input(new KeyboardKeyInput(Key.X, false), mapper.WallTicksForBeatmapTime(1030));
                manualClock.CurrentTime = 1040;
            });

            AddUntilStep("wait for release", () => receiver.Events.Exists(e => e.Kind == "KeyUp:X"));

            AddAssert("move precedes press and second move precedes release", () =>
            {
                Vector2 p1 = receiver.ToScreenSpace(new Vector2(10, 10));
                Vector2 p2 = receiver.ToScreenSpace(new Vector2(80, 80));
                int iMove1 = receiver.Events.FindIndex(e => e.Kind == $"Move:({(int)p1.X},{(int)p1.Y})");
                int iDown = receiver.Events.FindIndex(e => e.Kind == "KeyDown:X");
                int iMove2 = receiver.Events.FindIndex(e => e.Kind == $"Move:({(int)p2.X},{(int)p2.Y})");
                int iUp = receiver.Events.FindIndex(e => e.Kind == "KeyUp:X");
                return iMove1 >= 0 && iMove1 < iDown && iDown < iMove2 && iMove2 < iUp;
            });

            AddAssert("press at 1010ms and release at 1030ms", () =>
                Math.Abs(receiver.Events.Find(e => e.Kind == "KeyDown:X").BeatmapTime - 1010) < 0.001
                && Math.Abs(receiver.Events.Find(e => e.Kind == "KeyUp:X").BeatmapTime - 1030) < 0.001);
        }

        [Test]
        public void TestFramedBeatmapClockMapperRatesAndDiscontinuities()
        {
            TestAdjustableClock source = null!;
            FramedBeatmapClock beatmapClock = null!;

            AddStep("setup beatmap clock", () =>
            {
                source = new TestAdjustableClock { CurrentTime = 1000, Rate = 1.0, IsRunning = true };
                Child = beatmapClock = new FramedBeatmapClock(applyOffsets: false, requireDecoupling: false, source: source);
                beatmapClock.Start();
            });

            AddAssert("maps current timestamp close to 1000ms", () =>
            {
                bool ok = beatmapClock.TryMapWallTimeToBeatmapTime(Stopwatch.GetTimestamp(), out double mapped);
                return ok && mapped >= 995 && mapped <= 1250;
            });

            AddStep("switch to 1.5x rate at 2000ms", () =>
            {
                beatmapClock.Rate = 1.5;
                beatmapClock.Seek(2000);
            });

            AddAssert("extrapolation clamped to 200ms at 1.5x rate", () =>
            {
                long farFuture = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 2.0);
                bool ok = beatmapClock.TryMapWallTimeToBeatmapTime(farFuture, out double mapped);
                // 200ms * 1.5 = 300ms max extrapolation above 2000 -> ~2300ms.
                return ok && mapped >= 2295 && mapped <= 2400;
            });

            AddStep("switch to 0.75x rate at 3000ms", () =>
            {
                beatmapClock.Rate = 0.75;
                beatmapClock.Seek(3000);
            });

            AddAssert("extrapolation at 0.75x rate scales by rate", () =>
            {
                long farFuture = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 2.0);
                bool ok = beatmapClock.TryMapWallTimeToBeatmapTime(farFuture, out double mapped);
                // 200ms * 0.75 = 150ms max extrapolation above 3000 -> ~3150ms.
                return ok && mapped >= 3145 && mapped <= 3250;
            });

            // The boundary is evicted once the anchor buffer fills, so change the clock and query it within a single step.
            AddAssert("discontinuity boundary clamps timestamps before seek", () =>
            {
                long beforeSeek = Stopwatch.GetTimestamp() - (long)(Stopwatch.Frequency * 0.1);
                beatmapClock.Seek(5000);

                bool ok = beatmapClock.TryMapWallTimeToBeatmapTime(beforeSeek, out double mapped);
                return ok && mapped >= 4995 && mapped <= 5050;
            });

            AddAssert("mapping does not interpolate across a source rewind without a seek", () =>
            {
                long beforeRewind = Stopwatch.GetTimestamp() - Stopwatch.Frequency;
                source.CurrentTime = 4850;
                beatmapClock.ProcessFrameForInput();

                return beatmapClock.TryMapWallTimeToBeatmapTime(beforeRewind, out double mapped) && mapped >= 4850 && mapped < 4900;
            });

            AddStep("stop source directly", () => source.Stop());
            AddAssert("source stop clears anchors", () => !beatmapClock.TryMapWallTimeToBeatmapTime(Stopwatch.GetTimestamp(), out _));

            AddStep("restart beatmap clock", () => beatmapClock.Start());
            AddStep("stop beatmap clock", () => beatmapClock.Stop());
            AddAssert("Stop clears anchors", () => !beatmapClock.TryMapWallTimeToBeatmapTime(Stopwatch.GetTimestamp(), out _));
        }

        [Test]
        public void TestLiveSettingsToggleAndReplayUnaffected()
        {
            ManualClock manualClock = null!;
            LinearClockMapper mapper = null!;
            FrameStabilityContainer stability = null!;
            TestRulesetInputManager rulesetInput = null!;
            RecordingReceiver receiver = null!;
            PerformanceExperimentBinding binding = null!;
            Bindable<LocalUserPlayingState> playingState = null!;

            AddStep("setup binding and playfield", () =>
            {
                playingState = new Bindable<LocalUserPlayingState>(LocalUserPlayingState.Playing);
                binding = new PerformanceExperimentBinding(config, playingState);

                config.SetValue(OsuSetting.PerformanceExperimentTimestampedInput, true);

                long baseTicks = Stopwatch.GetTimestamp();
                manualClock = new ManualClock { CurrentTime = 1000, Rate = 1.0, IsRunning = true };
                mapper = new LinearClockMapper(baseTicks, 1000, 1.0);

                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Clock = new FramedClock(manualClock),
                    Child = stability = new FrameStabilityContainer
                    {
                        TimestampClockMapper = mapper,
                        Child = rulesetInput = new TestRulesetInputManager
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = receiver = new RecordingReceiver { RelativeSizeAxes = Axes.Both },
                        },
                    },
                };
            });

            AddAssert("both static flags enabled via config", () =>
                Framework.Input.InputManager.UseTimestampedInput && FrameStabilityContainer.UseTimestampedInput);

            AddStep("press just before the next millisecond", () =>
            {
                InputManager.Input(new KeyboardKeyInput(Key.A, true), mapper.WallTicksForBeatmapTime(1010.8));
                manualClock.CurrentTime = 1010.9;
            });

            AddUntilStep("press awaits the next millisecond", () => ((IFrameStableInputQueue)rulesetInput).HasPendingInputs);
            AddAssert("press has not fired early", () => !rulesetInput.CurrentState.Keyboard.Keys.IsPressed(Key.A));
            AddStep("toggle off with the press queued", () => config.SetValue(OsuSetting.PerformanceExperimentTimestampedInput, false));

            AddAssert("both static flags disabled via config", () =>
                !Framework.Input.InputManager.UseTimestampedInput && !FrameStabilityContainer.UseTimestampedInput);

            AddUntilStep("pending press flushed on toggle off", () => rulesetInput.CurrentState.Keyboard.Keys.IsPressed(Key.A));

            AddStep("release key while disabled", () =>
            {
                InputManager.ReleaseKey(Key.A);
                manualClock.CurrentTime = 1030;
            });

            AddAssert("no stuck key after release", () => !rulesetInput.CurrentState.Keyboard.Keys.IsPressed(Key.A));

            AddStep("re-enable setting and attach replay handler", () =>
            {
                config.SetValue(OsuSetting.PerformanceExperimentTimestampedInput, true);
                var replay = new TestReplayInputHandler();
                stability.ReplayInputHandler = replay;
                rulesetInput.ReplayInputHandler = replay;
                manualClock.CurrentTime = 1050;
            });

            AddUntilStep("replay advances stability clock cleanly", () => stability.CurrentTime >= 1050);
            AddAssert("replay path invoked SetFrameFromTime", () => ((TestReplayInputHandler)stability.ReplayInputHandler!).CallCount > 0);
        }

        private sealed class LinearClockMapper : ITimestampClockMapper
        {
            private readonly long baseTicks;
            private readonly double baseBeatmapTime;
            private readonly double rate;

            public LinearClockMapper(long baseTicks, double baseBeatmapTime, double rate)
            {
                this.baseTicks = baseTicks;
                this.baseBeatmapTime = baseBeatmapTime;
                this.rate = rate;
            }

            public long WallTicksForBeatmapTime(double beatmapTime)
            {
                double dtMs = (beatmapTime - baseBeatmapTime) / rate;
                return baseTicks + (long)Math.Round(dtMs * Stopwatch.Frequency / 1000.0);
            }

            public bool TryMapWallTimeToBeatmapTime(long wallTicks, out double beatmapTime)
            {
                double dtMs = (wallTicks - baseTicks) * 1000.0 / Stopwatch.Frequency;
                beatmapTime = baseBeatmapTime + dtMs * rate;
                return true;
            }

            public void MarkClockDiscontinuity()
            {
            }
        }

        private enum TestAction
        {
            Action1
        }

        private partial class TestRulesetInputManager : RulesetInputManager<TestAction>
        {
            public TestRulesetInputManager()
                : base(new RulesetInfo { OnlineID = 0 }, 0, SimultaneousBindingMode.Unique)
            {
            }

            protected override KeyBindingContainer<TestAction> CreateKeyBindingContainer(RulesetInfo ruleset, int variant, SimultaneousBindingMode unique)
                => new TestKeyBindingContainer(unique);
        }

        private partial class TestKeyBindingContainer : KeyBindingContainer<TestAction>
        {
            public TestKeyBindingContainer(SimultaneousBindingMode simultaneousMode)
                : base(simultaneousMode)
            {
            }

            public override IEnumerable<IKeyBinding> DefaultKeyBindings => Array.Empty<IKeyBinding>();
        }

        private partial class RecordingReceiver : Box
        {
            public readonly List<(string Kind, double BeatmapTime)> Events = new List<(string, double)>();

            protected override bool OnMouseMove(MouseMoveEvent e)
            {
                Events.Add(($"Move:({(int)e.ScreenSpaceMousePosition.X},{(int)e.ScreenSpaceMousePosition.Y})", Time.Current));
                return base.OnMouseMove(e);
            }

            protected override bool OnTouchDown(TouchDownEvent e)
            {
                Events.Add(("TouchDown", Time.Current));
                return true;
            }

            protected override void OnTouchUp(TouchUpEvent e) => Events.Add(("TouchUp", Time.Current));

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                Events.Add(($"MouseDown:{e.Button}", Time.Current));
                return true;
            }

            protected override void OnMouseUp(MouseUpEvent e)
            {
                Events.Add(($"MouseUp:{e.Button}", Time.Current));
                base.OnMouseUp(e);
            }

            protected override bool OnKeyDown(KeyDownEvent e)
            {
                Events.Add(($"KeyDown:{e.Key}", Time.Current));
                return true;
            }

            protected override void OnKeyUp(KeyUpEvent e)
            {
                Events.Add(($"KeyUp:{e.Key}", Time.Current));
                base.OnKeyUp(e);
            }
        }

        private sealed class TestAdjustableClock : ManualClock, IAdjustableClock
        {
            public void Reset()
            {
                CurrentTime = 0;
                IsRunning = false;
            }

            public void Start() => IsRunning = true;

            public void Stop() => IsRunning = false;

            public bool Seek(double position)
            {
                CurrentTime = position;
                return true;
            }

            public void ResetSpeedAdjustments() => Rate = 1;
        }

        private sealed class TestReplayInputHandler : ReplayInputHandler
        {
            public override bool IsActive => true;

            public int CallCount { get; private set; }

            public override double? SetFrameFromTime(double time)
            {
                CallCount++;
                return time;
            }
        }
    }
}
