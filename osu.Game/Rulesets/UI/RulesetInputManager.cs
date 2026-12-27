// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Input.StateChanges;
using osu.Framework.Input.StateChanges.Events;
using osu.Framework.Input.States;
using osu.Game.Beatmaps;
using osu.Game.Screens.Play;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Input.Handlers;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Play.HUD.ClicksPerSecond;
using osuTK;
using static osu.Game.Input.Handlers.ReplayInputHandler;

namespace osu.Game.Rulesets.UI
{
    public abstract partial class RulesetInputManager<T> : PassThroughInputManager, ICanAttachHUDPieces, IHasReplayHandler, IHasRecordingHandler, IFrameStableInputQueue
        where T : struct
    {
        protected override bool AllowRightClickFromLongTouch => false;

        public readonly KeyBindingContainer<T> KeyBindingContainer;

        [Resolved]
        private ScoreProcessor? scoreProcessor { get; set; }

        private readonly bool isLegacyRuleset;
        private bool? usesDirectTouchReplay;

        /// <summary>
        /// TumThai: custom rulesets that disable <see cref="InputManager.MapMouseToLatestTouch"/> without installing a custom
        /// <see cref="TouchEventManager"/> (such as Sentakki) read <see cref="TouchState"/> directly for hit detection, so replays
        /// must record and emit <see cref="TouchInput"/> directly.
        /// </summary>
        internal bool UsesDirectTouchReplay =>
            usesDirectTouchReplay ??= !isLegacyRuleset
                                      && !MapMouseToLatestTouch
                                      && GetButtonEventManagerFor(TouchSource.Touch1).GetType() == typeof(TouchEventManager);

        [Resolved]
        private FrameStabilityContainer? frameStabilityContainer { get; set; }

        [Resolved]
        private GameplayClockContainer? gameplayClockContainer { get; set; }

        private record struct PendingParentInput(IInput Input, long WallTimestamp, bool IsDiscrete)
        {
            public bool IsResolved;
            public double ResolvedTime;
        }

        private readonly List<PendingParentInput> pendingParentInputs = new List<PendingParentInput>();
        private int pendingParentInputHead;

        protected override bool HasPendingParentInputs => pendingParentInputHead < pendingParentInputs.Count;

        public override bool UseParentInput
        {
            get => base.UseParentInput;
            set
            {
                if (base.UseParentInput == value)
                    return;

                if (!value)
                    discardPendingParentInputs();

                base.UseParentInput = value;
            }
        }

        private ReplayRecorder? recorder;

        public ReplayRecorder? Recorder
        {
            get => recorder;
            set
            {
                if (value == recorder)
                    return;

                if (value != null && recorder != null)
                    throw new InvalidOperationException("Cannot attach more than one recorder");

                recorder?.Expire();
                recorder = value;

                if (recorder != null)
                {
                    recorder.RecordDirectTouch = UsesDirectTouchReplay;
                    KeyBindingContainer.Add(recorder);
                }
            }
        }

        protected override InputState CreateInitialState() => new RulesetInputManagerInputState<T>(base.CreateInitialState());

        protected override Container<Drawable> Content => content;

        private readonly Container content;

        protected RulesetInputManager(RulesetInfo ruleset, int variant, SimultaneousBindingMode unique)
        {
            isLegacyRuleset = ruleset.IsLegacyRuleset();

            InternalChild = KeyBindingContainer =
                CreateKeyBindingContainer(ruleset, variant, unique)
                    .WithChild(content = new Container { RelativeSizeAxes = Axes.Both });
        }

        [BackgroundDependencyLoader(true)]
        private void load(OsuConfigManager config)
        {
            mouseDisabled = config.GetBindable<bool>(OsuSetting.MouseDisableButtons);
            tapsDisabled = config.GetBindable<bool>(OsuSetting.TouchDisableGameplayTaps);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            frameStabilityContainer?.RegisterInputQueue(this);

            if (gameplayClockContainer != null)
                gameplayClockContainer.OnSeek += discardPendingParentInputs;
        }

        #region Action mapping (for replays)

        public override void HandleInputStateChange(InputStateChangeEvent inputStateChange)
        {
            switch (inputStateChange)
            {
                case ReplayStateChangeEvent<T> stateChangeEvent:
                    foreach (var action in stateChangeEvent.ReleasedActions)
                        KeyBindingContainer.TriggerReleased(action);

                    foreach (var action in stateChangeEvent.PressedActions)
                        KeyBindingContainer.TriggerPressed(action);
                    break;

                case ReplayStatisticsFrameEvent statisticsStateChangeEvent:
                    scoreProcessor?.ResetFromReplayFrame(statisticsStateChangeEvent.Frame);
                    break;

                default:
                    base.HandleInputStateChange(inputStateChange);

                    if (inputStateChange is TouchStateChangeEvent touchChange && recorder?.RecordDirectTouch == true)
                        recorder.RecordFrame(touchChange.IsActive != null);

                    break;
            }
        }

        #endregion

        #region IHasReplayHandler

        private ReplayInputHandler? replayInputHandler;

        public ReplayInputHandler? ReplayInputHandler
        {
            get => replayInputHandler;
            set
            {
                if (replayInputHandler == value)
                    return;

                if (replayInputHandler != null)
                    RemoveHandler(replayInputHandler);

                discardPendingParentInputs();

                // ensures that all replay keys are released, that the last replay state is correctly cleared,
                // and that all user-pressed keys are released, so that the replay handler may trigger them itself
                // setting `UseParentInput` will only sync releases (https://github.com/ppy/osu-framework/blob/17d65f476d51cc5f2aaea818534f8fbac47e5fe6/osu.Framework/Input/PassThroughInputManager.cs#L179-L182)
                new ReplayStateReset().Apply(CurrentState, this);

                replayInputHandler = value;
                UseParentInput = replayInputHandler == null;

                if (replayInputHandler != null)
                    AddHandler(replayInputHandler);
            }
        }

        #endregion

        #region Setting application (disables etc.)

        private Bindable<bool> mouseDisabled = null!;
        private Bindable<bool> tapsDisabled = null!;

        private bool shouldQueueParentInputs =>
            FrameStabilityContainer.UseTimestampedInput
            && frameStabilityContainer?.TimestampClockMapper != null
            && frameStabilityContainer.FrameStablePlayback
            && UseParentInput
            && replayInputHandler == null
            && !frameStabilityContainer.IsPaused.Value
            && frameStabilityContainer.IsLoaded
            && frameStabilityContainer.IsAlive;

        protected override void ApplyParentInput(IInput input, UIEvent sourceEvent)
        {
            if (!shouldQueueParentInputs)
            {
                if (HasPendingParentInputs)
                {
                    if (frameStabilityContainer?.IsPaused.Value == true || !UseParentInput || replayInputHandler != null)
                        discardPendingParentInputs();
                    else
                        flushPendingParentInputs();
                }

                base.ApplyParentInput(input, sourceEvent);
                return;
            }

            // The parent may repeat its last move for high-frequency listeners.
            if (input is MousePositionAbsoluteInput move && HasPendingParentInputs
                && pendingParentInputs[^1].Input is MousePositionAbsoluteInput previous && move.Position == previous.Position)
                return;

            pendingParentInputs.Add(new PendingParentInput(input, sourceEvent.Timestamp, isDiscreteInput(sourceEvent)));
        }

        private static bool isDiscreteInput(UIEvent sourceEvent) =>
            sourceEvent is KeyDownEvent or KeyUpEvent
                or MouseDownEvent or MouseUpEvent
                or TouchDownEvent or TouchUpEvent
                or JoystickPressEvent or JoystickReleaseEvent
                or MidiDownEvent or MidiUpEvent
                or TabletPenButtonPressEvent or TabletPenButtonReleaseEvent
                or TabletAuxiliaryButtonPressEvent or TabletAuxiliaryButtonReleaseEvent;

        private void discardPendingParentInputs()
        {
            pendingParentInputs.Clear();
            pendingParentInputHead = 0;
        }

        private void dispatchInputsUpTo(double time)
        {
            while (HasPendingParentInputs)
            {
                var entry = pendingParentInputs[pendingParentInputHead];

                if (entry.ResolvedTime > time)
                    break;

                // Applying input can synchronously pause gameplay, seek, or switch to a replay.
                pendingParentInputHead++;
                if (!HasPendingParentInputs)
                    discardPendingParentInputs();

                ApplyInput(entry.Input, entry.WallTimestamp);
            }
        }

        private void flushPendingParentInputs() => dispatchInputsUpTo(double.PositiveInfinity);

        bool IFrameStableInputQueue.HasPendingInputs => HasPendingParentInputs;

        void IFrameStableInputQueue.ResolvePendingTimestamps(ITimestampClockMapper clockMapper, double currentClockTime, ref double frameTarget, double rawTarget)
        {
            // A busy frame may have consumed only part of the queue before reaching the catch-up budget.
            if (pendingParentInputHead > 0)
            {
                pendingParentInputs.RemoveRange(0, pendingParentInputHead);
                pendingParentInputHead = 0;
            }

            double minTime = currentClockTime;

            for (int i = 0; i < pendingParentInputs.Count; i++)
            {
                var entry = pendingParentInputs[i];

                if (!entry.IsResolved)
                {
                    double mapped = entry.WallTimestamp > 0 && clockMapper.TryMapWallTimeToBeatmapTime(entry.WallTimestamp, out double mappedTime)
                        ? Math.Min(mappedTime, rawTarget)
                        : frameTarget;

                    // Never rewind to a rounded press or release. If rounding puts it past the audio clock,
                    // keep it queued until the next frame reaches that millisecond.
                    entry.ResolvedTime = entry.IsDiscrete
                        ? Math.Max(Math.Ceiling(minTime), Math.Round(mapped))
                        : Math.Max(minTime, mapped);
                    entry.IsResolved = true;
                    pendingParentInputs[i] = entry;
                }

                if (entry.IsDiscrete)
                    minTime = entry.ResolvedTime;

                frameTarget = Math.Max(frameTarget, Math.Min(rawTarget, entry.ResolvedTime));
            }

            // Keep movement ahead of a following press that rounded down to the same millisecond.
            for (int i = pendingParentInputs.Count - 2; i >= 0; i--)
            {
                var entry = pendingParentInputs[i];

                if (entry.ResolvedTime > pendingParentInputs[i + 1].ResolvedTime)
                {
                    entry.ResolvedTime = pendingParentInputs[i + 1].ResolvedTime;
                    pendingParentInputs[i] = entry;
                }
            }
        }

        bool IFrameStableInputQueue.TryPeekNextDiscreteInputTime(out double time)
        {
            for (int i = pendingParentInputHead; i < pendingParentInputs.Count; i++)
            {
                if (pendingParentInputs[i].IsDiscrete)
                {
                    time = pendingParentInputs[i].ResolvedTime;
                    return true;
                }
            }

            time = 0;
            return false;
        }

        void IFrameStableInputQueue.DispatchInputsUpTo(double time) => dispatchInputsUpTo(time);

        void IFrameStableInputQueue.FlushPendingInputs() => flushPendingParentInputs();

        void IFrameStableInputQueue.DiscardPendingInputs() => discardPendingParentInputs();

        protected override bool Handle(UIEvent e)
        {
            if (FrameStabilityContainer.AdvanceClockBeforeInput
                && !shouldQueueParentInputs
                && UseParentInput
                && replayInputHandler == null
                && e is KeyDownEvent or KeyUpEvent or MouseDownEvent or MouseUpEvent or TouchDownEvent or TouchUpEvent)
            {
                frameStabilityContainer?.UpdateClockForInput();
            }

            switch (e)
            {
                case MouseDownEvent:
                    if (mouseDisabled.Value)
                        return true; // importantly, block upwards propagation so global bindings also don't fire.

                    break;

                case MouseUpEvent mouseUp:
                    // A queued press may not have reached CurrentState yet. ButtonInput ignores unpaired releases.
                    if (!HasPendingParentInputs && !CurrentState.Mouse.IsPressed(mouseUp.Button))
                        return false;

                    break;
            }

            return base.Handle(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            discardPendingParentInputs();
            frameStabilityContainer?.UnregisterInputQueue(this);

            if (gameplayClockContainer != null)
                gameplayClockContainer.OnSeek -= discardPendingParentInputs;

            base.Dispose(isDisposing);
        }

        protected override bool HandleMouseTouchStateChange(TouchStateChangeEvent e)
        {
            if (tapsDisabled.Value)
            {
                // Only propagate positional data when taps are disabled.
                e = new TouchStateChangeEvent(e.State, e.Input, e.Touch, false, e.LastPosition);
            }

            return base.HandleMouseTouchStateChange(e);
        }

        #endregion

        #region Key Counter Attachment

        public void Attach(InputCountController inputCountController)
        {
            var triggers = KeyBindingContainer.DefaultKeyBindings
                                              .Select(b => b.GetAction<T>())
                                              .Distinct()
                                              .Select(action => new KeyCounterActionTrigger<T>(action))
                                              .ToArray();

            KeyBindingContainer.AddRange(triggers);
            inputCountController.AddRange(triggers);
        }

        #endregion

        #region Keys per second Counter Attachment

        public void Attach(ClicksPerSecondController controller) => KeyBindingContainer.Add(new ActionListener(controller));

        private partial class ActionListener : Component, IKeyBindingHandler<T>
        {
            private readonly ClicksPerSecondController controller;

            public ActionListener(ClicksPerSecondController controller)
            {
                this.controller = controller;
            }

            public bool OnPressed(KeyBindingPressEvent<T> e)
            {
                controller.AddInputTimestamp();
                return false;
            }

            public void OnReleased(KeyBindingReleaseEvent<T> e)
            {
            }
        }

        #endregion

        protected virtual KeyBindingContainer<T> CreateKeyBindingContainer(RulesetInfo ruleset, int variant, SimultaneousBindingMode unique)
            => new RulesetKeyBindingContainer(ruleset, variant, unique);

        public partial class RulesetKeyBindingContainer : DatabasedKeyBindingContainer<T>
        {
            protected override bool HandleRepeats => false;

            public RulesetKeyBindingContainer(RulesetInfo ruleset, int variant, SimultaneousBindingMode unique)
                : base(ruleset, variant, unique)
            {
            }

            protected override void ReloadMappings(IQueryable<RealmKeyBinding> realmKeyBindings)
            {
                base.ReloadMappings(realmKeyBindings);

                KeyBindings = KeyBindings.Where(static b => RealmKeyBindingStore.CheckValidForGameplay(b.KeyCombination)).ToList();
                RealmKeyBindingStore.ClearDuplicateBindings(KeyBindings);
            }
        }

        private class ReplayStateReset : IInput
        {
            public void Apply(InputState state, IInputStateChangeHandler handler)
            {
                if (!(state is RulesetInputManagerInputState<T> inputState))
                    throw new InvalidOperationException($"{nameof(ReplayState<>)} should only be applied to a {nameof(RulesetInputManagerInputState<>)}");

                new MouseButtonInput([], state.Mouse.Buttons).Apply(state, handler);
                new KeyboardKeyInput([], state.Keyboard.Keys).Apply(state, handler);
                new TouchInput(Enum.GetValues<TouchSource>().Select(s => new Touch(s, Vector2.Zero)), false).Apply(state, handler);
                new JoystickButtonInput([], state.Joystick.Buttons).Apply(state, handler);
                new MidiKeyInput(new MidiState(), state.Midi).Apply(state, handler);
                new TabletPenButtonInput([], state.Tablet.PenButtons).Apply(state, handler);
                new TabletAuxiliaryButtonInput([], state.Tablet.AuxiliaryButtons).Apply(state, handler);

                handler.HandleInputStateChange(new ReplayStateChangeEvent<T>(state, this, inputState.LastReplayState?.PressedActions.ToArray() ?? [], []));
                inputState.LastReplayState = null;
            }
        }
    }

    public class RulesetInputManagerInputState<T> : InputState
        where T : struct
    {
        public ReplayState<T>? LastReplayState;

        public RulesetInputManagerInputState(InputState state)
            : base(state)
        {
        }
    }
}
