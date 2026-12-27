// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Game.Storyboards.Commands;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Storyboards.Drawables
{
    /// <summary>
    /// Immutable compiled timeline for a contiguous painter-order run of <see cref="StoryboardSprite"/> and <see cref="StoryboardAnimation"/> elements.
    /// </summary>
    internal sealed class StoryboardTimeline
    {
        public const float VISIBILITY_CUTOFF = 0.0001f;

        public readonly CompiledElement[] Elements;
        public readonly TrackHeader[] Tracks;
        public readonly FloatSegment[] FloatSegments;
        public readonly Vector2Segment[] Vector2Segments;
        public readonly ColourSegment[] ColourSegments;
        public readonly StepSegment[] StepSegments;
        public readonly LoopSpan[] LoopSpans;
        public readonly TextureDescriptor[] Textures;
        public readonly Color4[] ConstantSrgbColours;
        public readonly Color4[] ConstantLinearColours;
        public readonly BlendingParameters[] BlendingPalette;
        public readonly LifetimeEvent[] LifetimeEvents;
        public readonly int PeakActiveCount;

        private StoryboardTimeline(
            CompiledElement[] elements,
            TrackHeader[] tracks,
            FloatSegment[] floatSegments,
            Vector2Segment[] vector2Segments,
            ColourSegment[] colourSegments,
            StepSegment[] stepSegments,
            LoopSpan[] loopSpans,
            TextureDescriptor[] textures,
            Color4[] constantSrgbColours,
            Color4[] constantLinearColours,
            BlendingParameters[] blendingPalette,
            LifetimeEvent[] lifetimeEvents,
            int peakActiveCount)
        {
            Elements = elements;
            Tracks = tracks;
            FloatSegments = floatSegments;
            Vector2Segments = vector2Segments;
            ColourSegments = colourSegments;
            StepSegments = stepSegments;
            LoopSpans = loopSpans;
            Textures = textures;
            ConstantSrgbColours = constantSrgbColours;
            ConstantLinearColours = constantLinearColours;
            BlendingPalette = blendingPalette;
            LifetimeEvents = lifetimeEvents;
            PeakActiveCount = peakActiveCount;
        }

        [Flags]
        internal enum ElementFlags : ushort
        {
            None = 0,
            IsAnimation = 1 << 0,
            LoopForever = 1 << 1,
            ConstFlipH = 1 << 2,
            ConstFlipV = 1 << 3,
        }

        [Flags]
        internal enum TrackMask : ushort
        {
            None = 0,
            Alpha = 1 << 0,
            X = 1 << 1,
            Y = 1 << 2,
            Scale = 1 << 3,
            VectorScale = 1 << 4,
            Rotation = 1 << 5,
            Colour = 1 << 6,
            Blending = 1 << 7,
            FlipH = 1 << 8,
            FlipV = 1 << 9,
        }

        internal readonly struct CompiledElement
        {
            public readonly double RenderStartTime;
            public readonly double RenderEndTime;
            public readonly double EarliestTransformTime;
            public readonly int TextureDescriptorIndex;
            public readonly int FirstTrackIndex;
            public readonly int ConstColourIndex;
            public readonly int ConstBlendingIndex;
            public readonly float ConstX;
            public readonly float ConstY;
            public readonly float ConstScale;
            public readonly float ConstRotation;
            public readonly float ConstAlpha;
            public readonly Vector2 ConstVectorScale;
            public readonly Anchor BaseOrigin;
            public readonly TrackMask AnimatedTracks;
            public readonly ElementFlags Flags;

            public CompiledElement(
                double renderStartTime,
                double renderEndTime,
                double earliestTransformTime,
                int textureDescriptorIndex,
                int firstTrackIndex,
                int constColourIndex,
                int constBlendingIndex,
                float constX,
                float constY,
                float constScale,
                float constRotation,
                float constAlpha,
                Vector2 constVectorScale,
                Anchor baseOrigin,
                TrackMask animatedTracks,
                ElementFlags flags)
            {
                RenderStartTime = renderStartTime;
                RenderEndTime = renderEndTime;
                EarliestTransformTime = earliestTransformTime;
                TextureDescriptorIndex = textureDescriptorIndex;
                FirstTrackIndex = firstTrackIndex;
                ConstColourIndex = constColourIndex;
                ConstBlendingIndex = constBlendingIndex;
                ConstX = constX;
                ConstY = constY;
                ConstScale = constScale;
                ConstRotation = constRotation;
                ConstAlpha = constAlpha;
                ConstVectorScale = constVectorScale;
                BaseOrigin = baseOrigin;
                AnimatedTracks = animatedTracks;
                Flags = flags;
            }

            public int GetTrackIndex(TrackMask trackBit)
            {
                uint maskBelow = (uint)AnimatedTracks & ((uint)trackBit - 1u);
                return FirstTrackIndex + System.Numerics.BitOperations.PopCount(maskBelow);
            }
        }

        internal readonly struct TrackHeader
        {
            public readonly int PlainStart;
            public readonly int PlainCount;
            public readonly int LoopStart;
            public readonly int LoopCount;

            public TrackHeader(int plainStart, int plainCount, int loopStart, int loopCount)
            {
                PlainStart = plainStart;
                PlainCount = plainCount;
                LoopStart = loopStart;
                LoopCount = loopCount;
            }
        }

        /// <summary>
        /// A segment of a track, ordered by <see cref="StartTime"/> and then by <see cref="Order"/> like the transforms it replaces.
        /// </summary>
        internal interface ISegment
        {
            double StartTime { get; }

            /// <summary>
            /// The position of the source command in transform application order. Higher values win ties at equal start times.
            /// </summary>
            int Order { get; }
        }

        internal readonly struct FloatSegment : ISegment
        {
            public double StartTime { get; }
            public double EndTime { get; }
            public double InvDuration { get; }
            public float StartValue { get; }
            public float EndValue { get; }
            public Easing Easing { get; }
            public int Order { get; }

            public FloatSegment(StoryboardCommand<float> command, int order)
            {
                StartTime = command.StartTime;
                EndTime = command.EndTime;
                InvDuration = EndTime > StartTime ? 1.0 / (EndTime - StartTime) : 0.0;
                StartValue = command.StartValue;
                EndValue = command.EndValue;
                Easing = command.Easing;
                Order = order;
            }
        }

        internal readonly struct Vector2Segment : ISegment
        {
            public double StartTime { get; }
            public double EndTime { get; }
            public Vector2 StartValue { get; }
            public Vector2 EndValue { get; }
            public Easing Easing { get; }
            public int Order { get; }

            public Vector2Segment(StoryboardCommand<Vector2> command, int order)
            {
                StartTime = command.StartTime;
                EndTime = command.EndTime;
                StartValue = command.StartValue;
                EndValue = command.EndValue;
                Easing = command.Easing;
                Order = order;
            }
        }

        internal readonly struct ColourSegment : ISegment
        {
            public double StartTime { get; }
            public double EndTime { get; }
            public double InvDuration { get; }
            public Color4 StartSrgb { get; }
            public Color4 EndSrgb { get; }
            public Color4 StartLinear { get; }
            public Color4 EndLinear { get; }
            public Easing Easing { get; }
            public int Order { get; }

            public ColourSegment(StoryboardCommand<Color4> command, int order)
            {
                StartTime = command.StartTime;
                EndTime = command.EndTime;
                InvDuration = EndTime > StartTime ? 1.0 / (EndTime - StartTime) : 0.0;
                StartSrgb = command.StartValue;
                EndSrgb = command.EndValue;
                StartLinear = StartSrgb.ToLinear();
                EndLinear = EndSrgb.ToLinear();
                Easing = command.Easing;
                Order = order;
            }
        }

        /// <summary>
        /// An instantaneous parameter change which holds <see cref="Value"/> from <see cref="StartTime"/> until the next step.
        /// </summary>
        internal readonly struct StepSegment : ISegment
        {
            public double StartTime { get; }
            public int Value { get; }
            public int Order { get; }

            public StepSegment(double startTime, int value, int order)
            {
                StartTime = startTime;
                Value = value;
                Order = order;
            }
        }

        internal readonly struct LoopSpan
        {
            public readonly double FirstSegmentStartTime;
            public readonly double Period;
            public readonly double InvPeriod;
            public readonly int TotalIterations;
            public readonly int FirstSegmentIndex;
            public readonly int SegmentCount;

            public LoopSpan(double firstSegmentStartTime, double period, int totalIterations, int firstSegmentIndex, int segmentCount)
            {
                FirstSegmentStartTime = firstSegmentStartTime;
                Period = period;
                InvPeriod = period > 0 ? 1.0 / period : 0.0;
                TotalIterations = totalIterations;
                FirstSegmentIndex = firstSegmentIndex;
                SegmentCount = segmentCount;
            }
        }

        internal readonly struct TextureDescriptor
        {
            public readonly string Path;
            public readonly int FrameCount;
            public readonly double FrameDelay;
            public readonly double[]? FrameEnds;

            public bool IsAnimation => FrameCount > 0;

            public TextureDescriptor(string path, int frameCount, double frameDelay)
            {
                Path = path;
                FrameCount = frameCount;
                FrameDelay = frameDelay;

                // Animation<T>.AddFrame accumulates durations. Multiplying a fractional delay by
                // the frame index can put an exact frame boundary on the wrong side of a seek.
                if (frameCount > 1 && frameDelay != Math.Truncate(frameDelay))
                {
                    FrameEnds = new double[frameCount];
                    double end = 0;
                    for (int i = 0; i < frameCount; i++)
                        FrameEnds[i] = end += frameDelay;
                }
            }

            public TextureDescriptor WithFrameCount(int count)
                => count == FrameCount ? this : new TextureDescriptor(Path, count, FrameDelay);
        }

        internal readonly struct LifetimeEvent : IComparable<LifetimeEvent>
        {
            public readonly double Time;
            public readonly int ElementIndex;
            public readonly bool IsExit;

            public LifetimeEvent(double time, int elementIndex, bool isExit)
            {
                Time = time;
                ElementIndex = elementIndex;
                IsExit = isExit;
            }

            public int CompareTo(LifetimeEvent other)
            {
                int cmp = Time.CompareTo(other.Time);
                if (cmp != 0)
                    return cmp;

                // Lifetimes are half-open. Release expired slots before counting new sprites at the same time.
                cmp = other.IsExit.CompareTo(IsExit);
                if (cmp != 0)
                    return cmp;

                return ElementIndex.CompareTo(other.ElementIndex);
            }
        }

        /// <summary>
        /// Checks whether <paramref name="element"/> can be compiled into a <see cref="StoryboardTimeline"/> with exact semantic parity.
        /// Elements with triggers, custom subclasses, videos, samples, or ambiguous overlapping loops fall back to standard drawables.
        /// </summary>
        public static bool CanCompile(IStoryboardElement element)
        {
            if (!element.IsDrawable)
                return false;

            Type type = element.GetType();
            if (type != typeof(StoryboardSprite) && type != typeof(StoryboardAnimation))
                return false;

            var sprite = (StoryboardSprite)element;
            if (sprite.TriggerGroups.Count > 0 || !Validation.IsFinite(sprite.InitialPosition))
                return false;

            if (sprite is StoryboardAnimation animation &&
                (animation.FrameCount <= 0 || animation.FrameDelay <= 0 || !double.IsFinite(animation.FrameDelay * animation.FrameCount)))
                return false;

            foreach (var group in sprite.LoopingGroups)
            {
                if (group.TotalIterations <= 0 || (group.HasCommands && !double.IsFinite(group.StartTime + group.Duration * group.TotalIterations)))
                    return false;
            }

            var commands = sprite.Commands;
            var loops = sprite.LoopingGroups;

            return canCompileProperty(commands.X, loops, static g => g.X, float.IsFinite)
                   && canCompileProperty(commands.Y, loops, static g => g.Y, float.IsFinite)
                   && canCompileProperty(commands.Scale, loops, static g => g.Scale, float.IsFinite)
                   && canCompileProperty(commands.VectorScale, loops, static g => g.VectorScale, Validation.IsFinite)
                   && canCompileProperty(commands.Rotation, loops, static g => g.Rotation, float.IsFinite)
                   && canCompileProperty(commands.Colour, loops, static g => g.Colour, isFiniteColour)
                   && canCompileProperty(commands.Alpha, loops, static g => g.Alpha, float.IsFinite)
                   && canCompileProperty(commands.BlendingParameters, loops, static g => g.BlendingParameters, isStep: true)
                   && canCompileProperty(commands.FlipH, loops, static g => g.FlipH, isStep: true)
                   && canCompileProperty(commands.FlipV, loops, static g => g.FlipV, isStep: true);
        }

        /// <summary>
        /// Wraps alpha values above 1 like <see cref="DrawableStoryboardSprite"/>, which reproduces the flicker effect of osu!stable.
        /// </summary>
        internal static float EffectiveAlpha(float alpha) => alpha > 1f ? alpha % 1f : alpha;

        /// <summary>
        /// Whether the commands of <paramref name="group"/> are scheduled as looping transforms rather than played once.
        /// </summary>
        private static bool isRepeating(StoryboardLoopingGroup group) => group.Duration > 0 && group.TotalIterations > 1;

        private static bool isFiniteColour(Color4 colour)
            => float.IsFinite(colour.R) && float.IsFinite(colour.G) && float.IsFinite(colour.B) && float.IsFinite(colour.A);

        private static bool validCommands<T>(IReadOnlyList<StoryboardCommand<T>> commands, Func<T, bool>? validValue, bool rejectOverlap)
        {
            double previousEnd = double.NegativeInfinity;

            for (int i = 0; i < commands.Count; i++)
            {
                var command = commands[i];
                if (!double.IsFinite(command.StartTime) || !double.IsFinite(command.EndTime) || !double.IsFinite(command.Duration))
                    return false;

                if (validValue != null && (!validValue(command.StartValue) || !validValue(command.EndValue)))
                    return false;

                if (rejectOverlap && command.StartTime < previousEnd)
                    return false;

                previousEnd = command.EndTime;
            }

            return true;
        }

        private static bool canCompileProperty<T>(
            IReadOnlyList<StoryboardCommand<T>> plainCommands,
            List<StoryboardLoopingGroup> loopingGroups,
            Func<StoryboardCommandGroup, IReadOnlyList<StoryboardCommand<T>>> selector,
            Func<T, bool>? validValue = null,
            bool isStep = false)
        {
            // Overlapping parameter commands can abort a transform sequence at load time.
            if (!validCommands(plainCommands, validValue, isStep))
                return false;

            if (loopingGroups.Count == 0)
                return true;

            // The compiler treats the commands of one-shot and zero-duration loops as plain commands.
            // Drawables loaded after a one-shot loop's zero-duration transform instead defer it by one period, which is deliberately not reproduced.
            List<StoryboardCommand<T>>? oneShotCommands = null;

            foreach (var group in loopingGroups)
            {
                var commands = selector(group);
                if (commands.Count == 0)
                    continue;

                // A later command can interrupt a looping transform before it schedules its next iteration.
                bool repeats = isRepeating(group);
                if (!validCommands(commands, validValue, isStep || repeats))
                    return false;

                if (!repeats)
                {
                    oneShotCommands ??= new List<StoryboardCommand<T>>();
                    oneShotCommands.AddRange(commands);
                }
            }

            if (oneShotCommands != null && isStep)
            {
                var combined = new List<StoryboardCommand<T>>(plainCommands);
                combined.AddRange(oneShotCommands);

                // Sort like the per-property command lists (by start, then end time) so the overlap check is deterministic.
                combined.Sort();
                if (!validCommands(combined, null, true))
                    return false;
            }

            int activeLoopCount = 0;
            double firstLoopStart = 0;
            double firstLoopEnd = 0;

            foreach (var group in loopingGroups)
            {
                if (!isRepeating(group))
                    continue;

                var commands = selector(group);
                if (commands.Count == 0)
                    continue;

                double loopStart = commands[0].StartTime;
                double loopEnd = group.StartTime + group.Duration * group.TotalIterations;

                // The previous iteration's last transform wins ties with the next iteration's first transform.
                double lastTransformStart = isStep ? commands[^1].EndTime : commands[^1].StartTime;
                if (lastTransformStart >= loopStart + group.Duration)
                    return false;

                // Plain commands sort before loop commands at equal start times, but one-shot loop commands may sort after them.
                if (interruptsLoop(plainCommands, loopStart, loopEnd, isStep, false)
                    || (oneShotCommands != null && interruptsLoop(oneShotCommands, loopStart, loopEnd, isStep, true)))
                    return false;

                if (activeLoopCount == 0)
                {
                    firstLoopStart = loopStart;
                    firstLoopEnd = loopEnd;
                }
                else if (activeLoopCount >= 2 || (loopStart < firstLoopEnd && firstLoopStart < loopEnd))
                    return false;

                activeLoopCount++;
            }

            return true;
        }

        /// <summary>
        /// Whether any of <paramref name="commands"/> starts a transform while a looping transform may still be running,
        /// which would stop the looping transform from scheduling its next iteration.
        /// </summary>
        private static bool interruptsLoop<T>(IReadOnlyList<StoryboardCommand<T>> commands, double loopStart, double loopEnd, bool isStep, bool appliedAfterLoopStart)
        {
            for (int i = 0; i < commands.Count; i++)
            {
                var command = commands[i];
                bool startsInLoop = command.StartTime > loopStart || (appliedAfterLoopStart && command.StartTime == loopStart);
                if (startsInLoop && command.StartTime < loopEnd)
                    return true;

                if (isStep && command.StartTime <= loopStart && command.EndTime > loopStart)
                    return true;
            }

            return false;
        }

        public static StoryboardTimeline Compile(IReadOnlyList<StoryboardSprite> sprites, CancellationToken? cancellationToken = null)
        {
            var elements = new List<CompiledElement>(sprites.Count);
            var tracks = new List<TrackHeader>(sprites.Count * 3);
            var floatSegments = new List<FloatSegment>(sprites.Count * 4);
            var vector2Segments = new List<Vector2Segment>();
            var colourSegments = new List<ColourSegment>();
            var stepSegments = new List<StepSegment>();
            var loopSpans = new List<LoopSpan>();

            var textures = new List<TextureDescriptor>();
            var textureLookup = new Dictionary<(string Path, int FrameCount, double FrameDelay), int>();

            var constantSrgbColours = new List<Color4> { Color4.White };
            var constantLinearColours = new List<Color4> { Color4.White };
            var colourLookup = new Dictionary<Color4, int> { [Color4.White] = 0 };

            var blendingPalette = new List<BlendingParameters> { BlendingParameters.Inherit, BlendingParameters.Additive };
            var blendingLookup = new Dictionary<BlendingParameters, int>
            {
                [BlendingParameters.Inherit] = 0,
                [BlendingParameters.Additive] = 1,
            };

            var lifetimeEvents = new List<LifetimeEvent>(sprites.Count * 2);

            // Reusable scratch buffers to avoid per-sprite allocations during compilation.
            var floatCmdBuf = new List<TaggedCommand<float>>(16);
            var vec2CmdBuf = new List<TaggedCommand<Vector2>>(8);
            var colourCmdBuf = new List<TaggedCommand<Color4>>(8);
            var blendCmdBuf = new List<TaggedCommand<BlendingParameters>>(8);
            var boolCmdBuf = new List<TaggedCommand<bool>>(8);
            var stepScratch = new List<StepSegment>(16);

            Func<BlendingParameters, int> blendMapper = blending => getOrAddBlending(blending, blendingPalette, blendingLookup);

            for (int s = 0; s < sprites.Count; s++)
            {
                if ((s & 255) == 0)
                    cancellationToken?.ThrowIfCancellationRequested();

                var sprite = sprites[s];
                double renderStart = sprite.StartTime;
                double renderEnd = sprite.EndTimeForDisplay;

                if (!double.IsFinite(renderStart) || !double.IsFinite(renderEnd) || renderStart >= renderEnd)
                    continue;

                int savedFloatSegs = floatSegments.Count;
                int savedVec2Segs = vector2Segments.Count;
                int savedLoops = loopSpans.Count;

                int firstTrackIndex = tracks.Count;
                TrackMask animatedMask = TrackMask.None;

                // Track order matches TrackMask bit order so PopCount indexing is O(1):
                // Alpha, X, Y, Scale, VectorScale, Rotation, Colour, Blending, FlipH, FlipV

                // A track without loops keeps the end value of its last-starting segment after that segment ends,
                // so sprites which end up hidden can be retired early.

                // 1. Alpha
                float constAlpha = compileProperty(
                    sprite.Commands.Alpha, sprite.LoopingGroups, static g => g.Alpha, 1f, floatSegment,
                    floatCmdBuf, floatSegments, loopSpans, out TrackHeader alphaTrack, out bool alphaAnimated);

                if (!alphaAnimated)
                {
                    if (EffectiveAlpha(constAlpha) <= VISIBILITY_CUTOFF)
                        continue;
                }
                else if (alphaTrack.LoopCount == 0)
                {
                    FloatSegment last = floatSegments[alphaTrack.PlainStart + alphaTrack.PlainCount - 1];
                    if (EffectiveAlpha(last.EndValue) <= VISIBILITY_CUTOFF)
                        renderEnd = Math.Min(renderEnd, last.EndTime);

                    if (renderStart >= renderEnd)
                    {
                        rollbackCompiledSegments(savedFloatSegs, savedVec2Segs, savedLoops, floatSegments, vector2Segments, loopSpans);
                        continue;
                    }
                }

                // 2. X
                float constX = compileProperty(
                    sprite.Commands.X, sprite.LoopingGroups, static g => g.X, sprite.InitialPosition.X, floatSegment,
                    floatCmdBuf, floatSegments, loopSpans, out TrackHeader xTrack, out bool xAnimated);

                // 3. Y
                float constY = compileProperty(
                    sprite.Commands.Y, sprite.LoopingGroups, static g => g.Y, sprite.InitialPosition.Y, floatSegment,
                    floatCmdBuf, floatSegments, loopSpans, out TrackHeader yTrack, out bool yAnimated);

                // 4. Scale
                float constScale = compileProperty(
                    sprite.Commands.Scale, sprite.LoopingGroups, static g => g.Scale, 1f, floatSegment,
                    floatCmdBuf, floatSegments, loopSpans, out TrackHeader scaleTrack, out bool scaleAnimated);

                if (!scaleAnimated)
                {
                    if (constScale == 0f)
                    {
                        rollbackCompiledSegments(savedFloatSegs, savedVec2Segs, savedLoops, floatSegments, vector2Segments, loopSpans);
                        continue;
                    }
                }
                else if (scaleTrack.LoopCount == 0)
                {
                    FloatSegment last = floatSegments[scaleTrack.PlainStart + scaleTrack.PlainCount - 1];
                    if (last.EndValue == 0f)
                        renderEnd = Math.Min(renderEnd, last.EndTime);
                }

                // 5. VectorScale
                Vector2 constVectorScale = compileProperty(
                    sprite.Commands.VectorScale, sprite.LoopingGroups, static g => g.VectorScale, Vector2.One, vector2Segment,
                    vec2CmdBuf, vector2Segments, loopSpans, out TrackHeader vectorScaleTrack, out bool vectorScaleAnimated);

                if (!vectorScaleAnimated)
                {
                    if (constVectorScale.X == 0f || constVectorScale.Y == 0f)
                    {
                        rollbackCompiledSegments(savedFloatSegs, savedVec2Segs, savedLoops, floatSegments, vector2Segments, loopSpans);
                        continue;
                    }
                }
                else if (vectorScaleTrack.LoopCount == 0)
                {
                    Vector2Segment last = vector2Segments[vectorScaleTrack.PlainStart + vectorScaleTrack.PlainCount - 1];
                    if (last.EndValue.X == 0f || last.EndValue.Y == 0f)
                        renderEnd = Math.Min(renderEnd, last.EndTime);
                }

                if (renderStart >= renderEnd)
                {
                    rollbackCompiledSegments(savedFloatSegs, savedVec2Segs, savedLoops, floatSegments, vector2Segments, loopSpans);
                    continue;
                }

                // 6. Rotation
                float constRotation = compileProperty(
                    sprite.Commands.Rotation, sprite.LoopingGroups, static g => g.Rotation, 0f, floatSegment,
                    floatCmdBuf, floatSegments, loopSpans, out TrackHeader rotationTrack, out bool rotationAnimated);

                // 7. Colour
                Color4 constColour = compileProperty(
                    sprite.Commands.Colour, sprite.LoopingGroups, static g => g.Colour, Color4.White, colourSegment,
                    colourCmdBuf, colourSegments, loopSpans, out TrackHeader colourTrack, out bool colourAnimated);

                int constColourIndex = getOrAddColour(constColour, constantSrgbColours, constantLinearColours, colourLookup);

                // 8. Blending
                int constBlendingIndex = compileStepProperty(
                    sprite.Commands.BlendingParameters, sprite.LoopingGroups, static g => g.BlendingParameters,
                    defaultValue: 0,
                    valueMapper: blendMapper,
                    blendCmdBuf, stepScratch, stepSegments, loopSpans,
                    out TrackHeader blendingTrack, out bool blendingAnimated);

                // 9. FlipH
                int constFlipH = compileStepProperty(
                    sprite.Commands.FlipH, sprite.LoopingGroups, static g => g.FlipH,
                    defaultValue: 0,
                    valueMapper: static b => b ? 1 : 0,
                    boolCmdBuf, stepScratch, stepSegments, loopSpans,
                    out TrackHeader flipHTrack, out bool flipHAnimated);

                // 10. FlipV
                int constFlipV = compileStepProperty(
                    sprite.Commands.FlipV, sprite.LoopingGroups, static g => g.FlipV,
                    defaultValue: 0,
                    valueMapper: static b => b ? 1 : 0,
                    boolCmdBuf, stepScratch, stepSegments, loopSpans,
                    out TrackHeader flipVTrack, out bool flipVAnimated);

                // Append animated TrackHeaders in exact TrackMask bit order.
                if (alphaAnimated) { animatedMask |= TrackMask.Alpha; tracks.Add(alphaTrack); }
                if (xAnimated) { animatedMask |= TrackMask.X; tracks.Add(xTrack); }
                if (yAnimated) { animatedMask |= TrackMask.Y; tracks.Add(yTrack); }
                if (scaleAnimated) { animatedMask |= TrackMask.Scale; tracks.Add(scaleTrack); }
                if (vectorScaleAnimated) { animatedMask |= TrackMask.VectorScale; tracks.Add(vectorScaleTrack); }
                if (rotationAnimated) { animatedMask |= TrackMask.Rotation; tracks.Add(rotationTrack); }
                if (colourAnimated) { animatedMask |= TrackMask.Colour; tracks.Add(colourTrack); }
                if (blendingAnimated) { animatedMask |= TrackMask.Blending; tracks.Add(blendingTrack); }
                if (flipHAnimated) { animatedMask |= TrackMask.FlipH; tracks.Add(flipHTrack); }
                if (flipVAnimated) { animatedMask |= TrackMask.FlipV; tracks.Add(flipVTrack); }

                ElementFlags flags = ElementFlags.None;
                if (constFlipH != 0) flags |= ElementFlags.ConstFlipH;
                if (constFlipV != 0) flags |= ElementFlags.ConstFlipV;

                double earliestTransformTime = 0;
                int textureIndex;

                if (sprite is StoryboardAnimation anim)
                {
                    flags |= ElementFlags.IsAnimation;
                    if (anim.LoopType == AnimationLoopType.LoopForever)
                        flags |= ElementFlags.LoopForever;

                    earliestTransformTime = anim.EarliestTransformTime;
                    textureIndex = getOrAddTexture(anim.Path, anim.FrameCount, anim.FrameDelay, textures, textureLookup);
                }
                else
                {
                    textureIndex = getOrAddTexture(sprite.Path, 0, 0, textures, textureLookup);
                }

                int elementIndex = elements.Count;
                elements.Add(new CompiledElement(
                    renderStart,
                    renderEnd,
                    earliestTransformTime,
                    textureIndex,
                    firstTrackIndex,
                    constColourIndex,
                    constBlendingIndex,
                    constX,
                    constY,
                    constScale,
                    constRotation,
                    constAlpha,
                    constVectorScale,
                    sprite.Origin,
                    animatedMask,
                    flags));

                lifetimeEvents.Add(new LifetimeEvent(renderStart, elementIndex, isExit: false));
                lifetimeEvents.Add(new LifetimeEvent(renderEnd, elementIndex, isExit: true));
            }

            var eventsArray = lifetimeEvents.ToArray();
            Array.Sort(eventsArray);

            int curActive = 0;
            int peakActive = 0;
            foreach (var lifetimeEvent in eventsArray)
            {
                curActive += lifetimeEvent.IsExit ? -1 : 1;
                peakActive = Math.Max(peakActive, curActive);
            }

            return new StoryboardTimeline(
                elements.ToArray(),
                tracks.ToArray(),
                floatSegments.ToArray(),
                vector2Segments.ToArray(),
                colourSegments.ToArray(),
                stepSegments.ToArray(),
                loopSpans.ToArray(),
                textures.ToArray(),
                constantSrgbColours.ToArray(),
                constantLinearColours.ToArray(),
                blendingPalette.ToArray(),
                eventsArray,
                peakActive);
        }

        private readonly struct TaggedCommand<T>
        {
            public readonly StoryboardCommand<T> Command;
            public readonly StoryboardLoopingGroup? LoopGroup;
            public readonly int SourceIndex;

            public TaggedCommand(StoryboardCommand<T> command, StoryboardLoopingGroup? loopGroup, int sourceIndex)
            {
                Command = command;
                LoopGroup = loopGroup;
                SourceIndex = sourceIndex;
            }
        }

        private static void collectAndStableSort<T>(
            IReadOnlyList<StoryboardCommand<T>> plainCommands,
            List<StoryboardLoopingGroup> loopingGroups,
            Func<StoryboardCommandGroup, IReadOnlyList<StoryboardCommand<T>>> selector,
            List<TaggedCommand<T>> buffer)
        {
            buffer.Clear();

            for (int i = 0; i < plainCommands.Count; i++)
                buffer.Add(new TaggedCommand<T>(plainCommands[i], null, buffer.Count));

            for (int g = 0; g < loopingGroups.Count; g++)
            {
                var group = loopingGroups[g];
                var loopCmds = selector(group);
                var loopGroup = isRepeating(group) ? group : null;

                for (int i = 0; i < loopCmds.Count; i++)
                    buffer.Add(new TaggedCommand<T>(loopCmds[i], loopGroup, buffer.Count));
            }

            if (buffer.Count > 1)
            {
                buffer.Sort(static (a, b) =>
                {
                    int cmp = a.Command.StartTime.CompareTo(b.Command.StartTime);
                    return cmp != 0 ? cmp : a.SourceIndex.CompareTo(b.SourceIndex);
                });
            }
        }

        private static FloatSegment floatSegment(StoryboardCommand<float> command, int order) => new FloatSegment(command, order);

        private static Vector2Segment vector2Segment(StoryboardCommand<Vector2> command, int order) => new Vector2Segment(command, order);

        private static ColourSegment colourSegment(StoryboardCommand<Color4> command, int order) => new ColourSegment(command, order);

        /// <summary>
        /// Compiles an interpolated property into plain and looping segments.
        /// </summary>
        /// <returns>The value before the first command, or the constant value if the property never changes.</returns>
        private static T compileProperty<T, TSegment>(
            IReadOnlyList<StoryboardCommand<T>> plainCommands,
            List<StoryboardLoopingGroup> loopingGroups,
            Func<StoryboardCommandGroup, IReadOnlyList<StoryboardCommand<T>>> selector,
            T defaultValue,
            Func<StoryboardCommand<T>, int, TSegment> createSegment,
            List<TaggedCommand<T>> cmdBuf,
            List<TSegment> segmentOut,
            List<LoopSpan> loopOut,
            out TrackHeader track,
            out bool isAnimated)
            where T : IEquatable<T>
            where TSegment : struct, ISegment
        {
            collectAndStableSort(plainCommands, loopingGroups, selector, cmdBuf);

            track = default;
            isAnimated = false;

            if (cmdBuf.Count == 0)
                return defaultValue;

            // ApplyInitialValue uses the earliest command, which also holds the value when rewinding before it.
            T initialValue = cmdBuf[0].Command.StartValue;

            bool isConstant = true;

            foreach (var tagged in cmdBuf)
            {
                if (!tagged.Command.StartValue.Equals(initialValue) || !tagged.Command.EndValue.Equals(initialValue))
                {
                    isConstant = false;
                    break;
                }
            }

            if (isConstant)
                return initialValue;

            int plainStart = segmentOut.Count;

            for (int i = 0; i < cmdBuf.Count; i++)
            {
                if (cmdBuf[i].LoopGroup == null)
                    segmentOut.Add(createSegment(cmdBuf[i].Command, i));
            }

            int plainCount = segmentOut.Count - plainStart;
            int loopStart = loopOut.Count;

            if (plainCount < cmdBuf.Count)
            {
                foreach (var group in loopingGroups)
                {
                    if (!isRepeating(group))
                        continue;

                    int firstSegment = segmentOut.Count;

                    for (int i = 0; i < cmdBuf.Count; i++)
                    {
                        if (ReferenceEquals(cmdBuf[i].LoopGroup, group))
                            segmentOut.Add(createSegment(cmdBuf[i].Command, i));
                    }

                    if (segmentOut.Count > firstSegment)
                        loopOut.Add(new LoopSpan(segmentOut[firstSegment].StartTime, group.Duration, group.TotalIterations, firstSegment, segmentOut.Count - firstSegment));
                }
            }

            track = new TrackHeader(plainStart, plainCount, loopStart, loopOut.Count - loopStart);
            isAnimated = true;
            return initialValue;
        }

        private static int compileStepProperty<T>(
            IReadOnlyList<StoryboardCommand<T>> plainCommands,
            List<StoryboardLoopingGroup> loopingGroups,
            Func<StoryboardCommandGroup, IReadOnlyList<StoryboardCommand<T>>> selector,
            int defaultValue,
            Func<T, int> valueMapper,
            List<TaggedCommand<T>> cmdBuf,
            List<StepSegment> stepScratch,
            List<StepSegment> segmentOut,
            List<LoopSpan> loopOut,
            out TrackHeader track,
            out bool isAnimated)
        {
            collectAndStableSort(plainCommands, loopingGroups, selector, cmdBuf);

            if (cmdBuf.Count == 0)
            {
                track = default;
                isAnimated = false;
                return defaultValue;
            }

            var firstCmd = cmdBuf[0].Command;
            // Parameter commands only set initial value when StartTime == EndTime (permanent effect).
            int initialValue = firstCmd.StartTime == firstCmd.EndTime ? valueMapper(firstCmd.StartValue) : defaultValue;

            // Check if all commands hold the exact same value as initialValue.
            bool allConstant = true;
            for (int i = 0; i < cmdBuf.Count; i++)
            {
                var c = cmdBuf[i].Command;
                if (valueMapper(c.StartValue) != initialValue || valueMapper(c.EndValue) != initialValue)
                {
                    allConstant = false;
                    break;
                }
            }

            if (allConstant)
            {
                track = default;
                isAnimated = false;
                return initialValue;
            }

            collectSteps(cmdBuf, null, valueMapper, stepScratch);

            int plainStart = segmentOut.Count;
            int plainCount = stepScratch.Count;
            segmentOut.AddRange(stepScratch);

            int loopStart = loopOut.Count;

            foreach (var group in loopingGroups)
            {
                if (!isRepeating(group))
                    continue;

                collectSteps(cmdBuf, group, valueMapper, stepScratch);

                if (stepScratch.Count == 0)
                    continue;

                loopOut.Add(new LoopSpan(stepScratch[0].StartTime, group.Duration, group.TotalIterations, segmentOut.Count, stepScratch.Count));
                segmentOut.AddRange(stepScratch);
            }

            track = new TrackHeader(plainStart, plainCount, loopStart, loopOut.Count - loopStart);
            isAnimated = true;
            return initialValue;
        }

        /// <summary>
        /// Fills <paramref name="steps"/> from the commands belonging to <paramref name="loopGroup"/>, or the plain commands if <c>null</c>.
        /// </summary>
        private static void collectSteps<T>(List<TaggedCommand<T>> commands, StoryboardLoopingGroup? loopGroup, Func<T, int> valueMapper, List<StepSegment> steps)
        {
            steps.Clear();

            for (int i = 0; i < commands.Count; i++)
            {
                if (commands[i].LoopGroup != loopGroup)
                    continue;

                var command = commands[i].Command;
                addPrunedStep(steps, command.StartTime, valueMapper(command.StartValue), i * 2);
                addPrunedStep(steps, command.EndTime, valueMapper(command.EndValue), i * 2 + 1);
            }
        }

        /// <summary>
        /// Adds a step, dropping earlier-added steps which start later, as <see cref="osu.Framework.Graphics.Transforms.Transformable"/> does with transforms.
        /// </summary>
        private static void addPrunedStep(List<StepSegment> list, double time, int value, int order)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].StartTime > time)
                    list.RemoveAt(i);
                else
                    break;
            }

            list.Add(new StepSegment(time, value, order));
        }

        private static void rollbackCompiledSegments(
            int savedFloatSegs,
            int savedVec2Segs,
            int savedLoops,
            List<FloatSegment> floatSegs,
            List<Vector2Segment> vec2Segs,
            List<LoopSpan> loops)
        {
            if (floatSegs.Count > savedFloatSegs)
                floatSegs.RemoveRange(savedFloatSegs, floatSegs.Count - savedFloatSegs);
            if (vec2Segs.Count > savedVec2Segs)
                vec2Segs.RemoveRange(savedVec2Segs, vec2Segs.Count - savedVec2Segs);
            if (loops.Count > savedLoops)
                loops.RemoveRange(savedLoops, loops.Count - savedLoops);
        }

        private static int getOrAddTexture(
            string path, int frameCount, double frameDelay,
            List<TextureDescriptor> textures,
            Dictionary<(string Path, int FrameCount, double FrameDelay), int> lookup)
        {
            var key = (path, frameCount, frameDelay);
            if (!lookup.TryGetValue(key, out int index))
            {
                index = textures.Count;
                textures.Add(new TextureDescriptor(path, frameCount, frameDelay));
                lookup[key] = index;
            }

            return index;
        }

        private static int getOrAddColour(
            Color4 srgb,
            List<Color4> srgbList,
            List<Color4> linearList,
            Dictionary<Color4, int> lookup)
        {
            if (!lookup.TryGetValue(srgb, out int index))
            {
                index = srgbList.Count;
                srgbList.Add(srgb);
                linearList.Add(srgb.ToLinear());
                lookup[srgb] = index;
            }

            return index;
        }

        private static int getOrAddBlending(
            BlendingParameters blending,
            List<BlendingParameters> palette,
            Dictionary<BlendingParameters, int> lookup)
        {
            if (!lookup.TryGetValue(blending, out int index))
            {
                index = palette.Count;
                palette.Add(blending);
                lookup[blending] = index;
            }

            return index;
        }
    }
}
