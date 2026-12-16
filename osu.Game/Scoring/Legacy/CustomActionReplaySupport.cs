// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using osu.Framework.Input;
using osu.Game.Replays;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Rulesets.UI;
using osuTK;

namespace osu.Game.Scoring.Legacy
{
    /// <summary>
    /// TumThai: fallback replay recording and .osr serialization for custom rulesets that implement
    /// <see cref="FramedReplayInputHandler{TFrame}"/> with an <c>Actions</c> list (such as <c>keybosu!</c>)
    /// without providing their own <see cref="ReplayRecorder"/> or <see cref="IConvertibleReplayFrame"/>.
    /// </summary>
    internal static class CustomActionReplaySupport
    {
        public static ReplayRecorder? TryCreateFallbackRecorder(Ruleset ruleset, PassThroughInputManager? inputManager, Score score)
        {
            if (inputManager == null)
                return null;

            Type? actionType = findRulesetInputActionType(inputManager.GetType());
            if (actionType == null || !actionType.IsValueType)
                return null;

            if (!tryResolveFrameContract(ruleset.GetType().Assembly, actionType, out Type? frameType, out FieldInfo? actionsField))
                return null;

            Type recorderType = typeof(FallbackActionReplayRecorder<,>).MakeGenericType(actionType, frameType!);
            return (ReplayRecorder?)Activator.CreateInstance(recorderType, score, actionsField!);
        }

        public static bool CanEncodeFrames(IReadOnlyList<ReplayFrame> frames)
        {
            if (frames.Count == 0)
                return false;

            Type? frameType = null;
            FieldInfo? actionsField = null;

            foreach (var f in frames)
            {
                if (f is LegacyReplayFrame or IConvertibleReplayFrame)
                    return false;

                if (frameType == null)
                {
                    frameType = f.GetType();
                    actionsField = findActionsField(frameType);
                    if (actionsField == null)
                        return false;
                }
                else if (f.GetType() != frameType)
                {
                    return false;
                }
            }

            return actionsField != null;
        }

        public static string? EncodeFrames(IReadOnlyList<ReplayFrame> frames, double timingOffset)
        {
            if (!CanEncodeFrames(frames))
                return null;

            FieldInfo actionsField = findActionsField(frames[0].GetType())!;
            var sb = new StringBuilder();
            int lastTime = 0;

            for (int i = 0; i < frames.Count; i++)
            {
                if (i > 0)
                    sb.Append(';');

                var frame = frames[i];
                int time = (int)Math.Round(frame.Time + timingOffset);

                var actions = actionsField.GetValue(frame) as IList;
                int count = actions?.Count ?? 0;

                if (i > 0)
                {
                    int prevCount = (actionsField.GetValue(frames[i - 1]) as IList)?.Count ?? 0;
                    if (time <= lastTime && count == 0 && prevCount > 0)
                        time = lastTime + 1;
                    else if (time < lastTime)
                        time = lastTime;
                }

                sb.Append(FormattableString.Invariant($"{time - lastTime}:"));
                lastTime = time;

                if (actions != null)
                {
                    for (int j = 0; j < count; j++)
                    {
                        if (j > 0)
                            sb.Append(',');

                        int actionVal = Convert.ToInt32(actions[j], CultureInfo.InvariantCulture);
                        sb.Append(actionVal.ToString(CultureInfo.InvariantCulture));
                    }
                }
            }

            return sb.ToString();
        }

        public static List<ReplayFrame>? DecodeFrames(Ruleset ruleset, string encoded, long beatmapOffset)
        {
            if (string.IsNullOrEmpty(encoded))
                return null;

            if (!tryResolveAnyActionFrameContract(ruleset.GetType(), out Type? frameType, out Type? actionType, out FieldInfo? actionsField))
                return null;

            var result = new List<ReplayFrame>();
            long lastTime = beatmapOffset;
            string[] entries = encoded.Split(';');

            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                int colon = entry.IndexOf(':');
                if (colon <= 0)
                    continue;

                if (!int.TryParse(entry.AsSpan(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out int diff))
                    continue;

                lastTime += diff;

                ReplayFrame? frame = createFrameInstance(frameType!);
                if (frame == null)
                    return null;

                frame.Time = lastTime;

                if (actionsField!.GetValue(frame) is not IList list)
                {
                    list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(actionType!))!;
                    actionsField.SetValue(frame, list);
                }

                ReadOnlySpan<char> payload = entry.AsSpan(colon + 1);

                if (!payload.IsEmpty)
                {
                    string[] parts = payload.ToString().Split(',');

                    for (int j = 0; j < parts.Length; j++)
                    {
                        if (int.TryParse(parts[j], NumberStyles.Integer, CultureInfo.InvariantCulture, out int raw))
                            list.Add(Enum.ToObject(actionType!, raw));
                    }
                }

                result.Add(frame);
            }

            return result;
        }

        internal static ReplayFrame? CreateFrameInstance(Type frameType) => createFrameInstance(frameType);

        private static ReplayFrame? createFrameInstance(Type frameType)
        {
            var parameterless = frameType.GetConstructor(Type.EmptyTypes);
            if (parameterless != null)
                return (ReplayFrame)parameterless.Invoke(null);

            foreach (var ctor in frameType.GetConstructors())
            {
                var parameters = ctor.GetParameters();
                if (parameters.All(p => p.HasDefaultValue || !p.ParameterType.IsValueType || Nullable.GetUnderlyingType(p.ParameterType) != null))
                {
                    object?[] args = parameters.Select(p => p.HasDefaultValue && p.DefaultValue != DBNull.Value ? p.DefaultValue : null).ToArray();
                    return (ReplayFrame)ctor.Invoke(args);
                }
            }

            return null;
        }

        private static Type? findRulesetInputActionType(Type? type)
        {
            while (type != null && type != typeof(object))
            {
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(RulesetInputManager<>))
                    return type.GetGenericArguments()[0];

                type = type.BaseType;
            }

            return null;
        }

        private static bool tryResolveFrameContract(Assembly assembly, Type actionType, out Type? frameType, out FieldInfo? actionsField)
        {
            frameType = null;
            actionsField = null;
            Type expectedListType = typeof(List<>).MakeGenericType(actionType);

            foreach (var t in safeGetTypes(assembly))
            {
                if (t == null || t.IsAbstract || !t.IsSubclassOf(typeof(ReplayFrame)))
                    continue;

                var field = t.GetFields(BindingFlags.Instance | BindingFlags.Public).FirstOrDefault(f => f.FieldType == expectedListType);
                if (field != null && createFrameInstance(t) != null)
                {
                    frameType = t;
                    actionsField = field;
                    return true;
                }
            }

            return false;
        }

        private static bool tryResolveAnyActionFrameContract(Type rulesetType, out Type? frameType, out Type? actionType, out FieldInfo? actionsField)
        {
            frameType = null;
            actionType = null;
            actionsField = null;

            var allTypes = safeGetTypes(rulesetType.Assembly).Where(t => t != null).Cast<Type>().ToList();

            // Prefer the exact TFrame used by the ruleset's FramedReplayInputHandler<TFrame> (e.g. KeyboardFramedReplayInputHandler : FramedReplayInputHandler<KeyboardReplayFrame>).
            foreach (var handlerType in allTypes)
            {
                Type? baseType = handlerType.BaseType;
                while (baseType != null && baseType != typeof(object))
                {
                    if (baseType.IsGenericType && baseType.GetGenericTypeDefinition() == typeof(FramedReplayInputHandler<>))
                    {
                        Type candidateFrame = baseType.GetGenericArguments()[0];
                        if (!candidateFrame.IsAbstract && !typeof(IConvertibleReplayFrame).IsAssignableFrom(candidateFrame))
                        {
                            var field = findActionsField(candidateFrame);
                            if (field != null && createFrameInstance(candidateFrame) != null)
                            {
                                frameType = candidateFrame;
                                actionsField = field;
                                actionType = field.FieldType.GetGenericArguments()[0];
                                return true;
                            }
                        }
                    }

                    baseType = baseType.BaseType;
                }
            }

            // Fallback: non-convertible ReplayFrame with List<TEnum> Actions (preferring sibling nested types in unit tests).
            var candidates = allTypes.Where(t => !t.IsAbstract
                                                 && t.IsSubclassOf(typeof(ReplayFrame))
                                                 && !typeof(IConvertibleReplayFrame).IsAssignableFrom(t))
                                     .OrderByDescending(t => rulesetType.DeclaringType != null && t.DeclaringType == rulesetType.DeclaringType);

            foreach (var t in candidates)
            {
                var field = findActionsField(t);
                if (field != null && createFrameInstance(t) != null)
                {
                    frameType = t;
                    actionsField = field;
                    actionType = field.FieldType.GetGenericArguments()[0];
                    return true;
                }
            }

            return false;
        }

        private static FieldInfo? findActionsField(Type frameType)
        {
            return frameType.GetFields(BindingFlags.Instance | BindingFlags.Public)
                            .FirstOrDefault(f => f.FieldType.IsGenericType
                                                 && f.FieldType.GetGenericTypeDefinition() == typeof(List<>)
                                                 && f.FieldType.GetGenericArguments()[0].IsEnum);
        }

        private static IEnumerable<Type?> safeGetTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types;
            }
        }
    }

    internal partial class FallbackActionReplayRecorder<TAction, TFrame> : ReplayRecorder<TAction>
        where TAction : struct
        where TFrame : ReplayFrame
    {
        private readonly FieldInfo actionsField;

        public FallbackActionReplayRecorder(Score target, FieldInfo actionsField)
            : base(target)
        {
            this.actionsField = actionsField;
        }

        protected override ReplayFrame HandleFrame(Vector2 mousePosition, List<TAction> actions, ReplayFrame previousFrame)
        {
            var frame = CustomActionReplaySupport.CreateFrameInstance(typeof(TFrame))!;
            frame.Time = Time.Current;

            if (actionsField.GetValue(frame) is List<TAction> list)
            {
                list.Clear();
                list.AddRange(actions);
            }
            else
            {
                actionsField.SetValue(frame, new List<TAction>(actions));
            }

            return frame;
        }
    }
}
