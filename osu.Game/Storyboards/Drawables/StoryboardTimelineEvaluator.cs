// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime.CompilerServices;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osuTK;
using osuTK.Graphics;
using static osu.Game.Storyboards.Drawables.StoryboardTimeline;

namespace osu.Game.Storyboards.Drawables
{
    /// <summary>
    /// Pure, allocation-free evaluator for <see cref="StoryboardTimeline"/> elements at arbitrary timestamps.
    /// </summary>
    internal static class StoryboardTimelineEvaluator
    {
        internal readonly struct EvaluatedState
        {
            public readonly float X;
            public readonly float Y;
            public readonly float Scale;
            public readonly Vector2 VectorScale;
            public readonly float Rotation;
            public readonly float Alpha;
            public readonly Color4 ColourSrgb;
            public readonly BlendingParameters Blending;
            public readonly bool FlipH;
            public readonly bool FlipV;
            public readonly int AnimationFrameIndex;
            public readonly bool IsPresent;

            public EvaluatedState(
                float x, float y, float scale, Vector2 vectorScale, float rotation, float alpha,
                Color4 colourSrgb, BlendingParameters blending, bool flipH, bool flipV,
                int animationFrameIndex, bool isPresent)
            {
                X = x;
                Y = y;
                Scale = scale;
                VectorScale = vectorScale;
                Rotation = rotation;
                Alpha = alpha;
                ColourSrgb = colourSrgb;
                Blending = blending;
                FlipH = flipH;
                FlipV = flipV;
                AnimationFrameIndex = animationFrameIndex;
                IsPresent = isPresent;
            }
        }

        /// <summary>
        /// Evaluates all properties of an element at <paramref name="time"/> (used for testing and parity verification).
        /// </summary>
        public static EvaluatedState EvaluateFull(StoryboardTimeline timeline, int elementIndex, double time, TextureDescriptor? animationOverride = null)
        {
            ref readonly CompiledElement elem = ref timeline.Elements[elementIndex];
            TrackMask mask = elem.AnimatedTracks;

            float alpha = EffectiveAlpha((mask & TrackMask.Alpha) != 0
                ? EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.Alpha), elem.ConstAlpha, time)
                : elem.ConstAlpha);

            float x = (mask & TrackMask.X) != 0
                ? EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.X), elem.ConstX, time)
                : elem.ConstX;

            float y = (mask & TrackMask.Y) != 0
                ? EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.Y), elem.ConstY, time)
                : elem.ConstY;

            float scale = (mask & TrackMask.Scale) != 0
                ? EvaluateScale(timeline, elem.GetTrackIndex(TrackMask.Scale), elem.ConstScale, time)
                : elem.ConstScale;

            Vector2 vectorScale = (mask & TrackMask.VectorScale) != 0
                ? EvaluateVector2(timeline, elem.GetTrackIndex(TrackMask.VectorScale), elem.ConstVectorScale, time)
                : elem.ConstVectorScale;

            float rotation = (mask & TrackMask.Rotation) != 0
                ? EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.Rotation), elem.ConstRotation, time)
                : elem.ConstRotation;

            Color4 colourSrgb = timeline.ConstantSrgbColours[elem.ConstColourIndex];
            if ((mask & TrackMask.Colour) != 0)
                colourSrgb = EvaluateColour(timeline, elem.GetTrackIndex(TrackMask.Colour), colourSrgb, Color4.White, Color4.White, true, time);

            int blendingIndex = (mask & TrackMask.Blending) != 0
                ? EvaluateStep(timeline, elem.GetTrackIndex(TrackMask.Blending), elem.ConstBlendingIndex, time)
                : elem.ConstBlendingIndex;

            bool flipH = (mask & TrackMask.FlipH) != 0
                ? EvaluateStep(timeline, elem.GetTrackIndex(TrackMask.FlipH), (elem.Flags & ElementFlags.ConstFlipH) != 0 ? 1 : 0, time) != 0
                : (elem.Flags & ElementFlags.ConstFlipH) != 0;

            bool flipV = (mask & TrackMask.FlipV) != 0
                ? EvaluateStep(timeline, elem.GetTrackIndex(TrackMask.FlipV), (elem.Flags & ElementFlags.ConstFlipV) != 0 ? 1 : 0, time) != 0
                : (elem.Flags & ElementFlags.ConstFlipV) != 0;

            int frameIndex = 0;
            if ((elem.Flags & ElementFlags.IsAnimation) != 0)
            {
                var animation = animationOverride ?? timeline.Textures[elem.TextureDescriptorIndex];
                frameIndex = ComputeAnimationFrameIndex(in elem, in animation, time);
            }

            bool isPresent = time >= elem.RenderStartTime
                             && time < elem.RenderEndTime
                             && alpha > VISIBILITY_CUTOFF
                             && scale * vectorScale.X != 0f
                             && scale * vectorScale.Y != 0f
                             && !float.IsNaN(x)
                             && !float.IsNaN(y);

            return new EvaluatedState(
                x, y, scale, vectorScale, rotation, alpha,
                colourSrgb, timeline.BlendingPalette[blendingIndex],
                flipH, flipV, frameIndex, isPresent);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ComputeAnimationFrameIndex(in CompiledElement elem, in TextureDescriptor animation, double animationTime)
        {
            int frameCount = animation.FrameCount;
            if (frameCount <= 1 || animation.FrameDelay <= 0)
                return 0;

            double[]? frameEnds = animation.FrameEnds;
            double duration = frameEnds == null ? frameCount * animation.FrameDelay : frameEnds[^1];
            double elapsed = animationTime - elem.EarliestTransformTime;

            if ((elem.Flags & ElementFlags.LoopForever) != 0)
                elapsed %= duration;

            if (!(elapsed > 0))
                return 0;

            if (elapsed >= duration)
                return frameCount - 1;

            int index = Math.Min((int)(elapsed / animation.FrameDelay), frameCount - 1);
            if (frameEnds != null)
            {
                // Correct rounding at fractional frame boundaries using the accumulated display times.
                while (index > 0 && elapsed < frameEnds[index - 1])
                    index--;
                while (elapsed >= frameEnds[index])
                    index++;
            }

            return index;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int computeLoopIteration(double time, in LoopSpan loop)
        {
            double delta = time - loop.FirstSegmentStartTime;
            double approx = delta * loop.InvPeriod;
            int maxIter = loop.TotalIterations - 1;
            // The reciprocal can round up even just before the last iteration.
            int iter = approx >= maxIter ? maxIter : (int)approx;
            if (iter < maxIter && time >= loop.FirstSegmentStartTime + (iter + 1) * loop.Period)
                iter++;
            else if (iter > 0 && time < loop.FirstSegmentStartTime + iter * loop.Period)
                iter--;

            return iter;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateFloat(StoryboardTimeline timeline, int trackIndex, float initialValue, double time)
        {
            FloatSegment[] segments = timeline.FloatSegments;
            if (!tryFindActiveSegment(segments, timeline.LoopSpans, in timeline.Tracks[trackIndex], time, out int index, out double localTime))
                return initialValue;

            ref readonly FloatSegment s = ref segments[index];

            if (localTime >= s.EndTime)
                return s.EndValue;

            if (localTime <= s.StartTime || s.StartValue == s.EndValue)
                return s.StartValue;

            double progress = (localTime - s.StartTime) * s.InvDuration;
            double eased = s.Easing == Easing.None ? progress : Interpolation.ApplyEasing(s.Easing, progress);
            return (float)(s.StartValue + eased * ((double)s.EndValue - s.StartValue));
        }

        /// <summary>
        /// Evaluates a uniform scale track. <see cref="Drawable.Scale"/> transforms interpolate a <see cref="Vector2"/> in single precision,
        /// so an eased scale reaches exactly zero, and hides the sprite, earlier than a double precision evaluation would.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateScale(StoryboardTimeline timeline, int trackIndex, float initialValue, double time)
        {
            FloatSegment[] segments = timeline.FloatSegments;
            if (!tryFindActiveSegment(segments, timeline.LoopSpans, in timeline.Tracks[trackIndex], time, out int index, out double localTime))
                return initialValue;

            ref readonly FloatSegment s = ref segments[index];

            if (localTime >= s.EndTime)
                return s.EndValue;

            // Match Interpolation.ValueAt for Vector2.
            float current = (float)(localTime - s.StartTime);
            float duration = (float)(s.EndTime - s.StartTime);

            if (current == 0 || duration == 0)
                return s.StartValue;

            float t = (float)(s.Easing == Easing.None ? current / duration : Interpolation.ApplyEasing(s.Easing, current / duration));
            return s.StartValue + t * (s.EndValue - s.StartValue);
        }

        public static Vector2 EvaluateVector2(StoryboardTimeline timeline, int trackIndex, Vector2 initialValue, double time)
        {
            Vector2Segment[] segments = timeline.Vector2Segments;
            if (!tryFindActiveSegment(segments, timeline.LoopSpans, in timeline.Tracks[trackIndex], time, out int index, out double localTime))
                return initialValue;

            ref readonly Vector2Segment s = ref segments[index];

            if (localTime >= s.EndTime)
                return s.EndValue;

            if (localTime <= s.StartTime || s.StartValue == s.EndValue)
                return s.StartValue;

            return Interpolation.ValueAt(localTime, s.StartValue, s.EndValue, s.StartTime, s.EndTime, s.Easing);
        }

        /// <summary>
        /// Evaluates an animated colour track tinted by a single parent colour.
        /// Returns <paramref name="initialColour"/>, which the caller has already tinted, before the first colour command.
        /// </summary>
        public static Color4 EvaluateColour(
            StoryboardTimeline timeline, int trackIndex, Color4 initialColour,
            Color4 parentSrgb, Color4 parentLinearRgb, bool parentIsWhite, double time)
        {
            ColourSegment[] segments = timeline.ColourSegments;
            if (!tryFindActiveSegment(segments, timeline.LoopSpans, in timeline.Tracks[trackIndex], time, out int index, out double localTime))
                return initialColour;

            ref readonly ColourSegment s = ref segments[index];

            if (localTime >= s.EndTime)
                return Tint(s.EndSrgb, s.EndLinear, parentSrgb, parentLinearRgb, parentIsWhite);

            if (localTime <= s.StartTime || s.StartSrgb == s.EndSrgb)
                return Tint(s.StartSrgb, s.StartLinear, parentSrgb, parentLinearRgb, parentIsWhite);

            // Interpolation.ValueAt blends sRGB colours in linear space.
            double progress = (localTime - s.StartTime) * s.InvDuration;
            float t = Math.Clamp((float)(s.Easing == Easing.None ? progress : Interpolation.ApplyEasing(s.Easing, progress)), 0f, 1f);
            var linear = new Color4(
                s.StartLinear.R + t * (s.EndLinear.R - s.StartLinear.R),
                s.StartLinear.G + t * (s.EndLinear.G - s.StartLinear.G),
                s.StartLinear.B + t * (s.EndLinear.B - s.StartLinear.B),
                s.StartLinear.A + t * (s.EndLinear.A - s.StartLinear.A));

            return parentIsWhite ? linear.ToSRGB() : multiplyLinear(linear, parentLinearRgb);
        }

        /// <summary>
        /// Multiplies a colour by the RGB of a single parent colour like <see cref="osu.Framework.Graphics.Colour.SRGBColour"/> multiplication.
        /// The caller applies the parent alpha.
        /// </summary>
        public static Color4 Tint(Color4 srgb, Color4 linear, Color4 parentSrgb, Color4 parentLinearRgb, bool parentIsWhite)
        {
            if (parentIsWhite)
                return srgb;

            if (srgb.R == 1f && srgb.G == 1f && srgb.B == 1f)
                return new Color4(parentSrgb.R, parentSrgb.G, parentSrgb.B, srgb.A);

            return multiplyLinear(linear, parentLinearRgb);
        }

        private static Color4 multiplyLinear(Color4 linear, Color4 parentLinearRgb)
            => new Color4(linear.R * parentLinearRgb.R, linear.G * parentLinearRgb.G, linear.B * parentLinearRgb.B, linear.A).ToSRGB();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int EvaluateStep(StoryboardTimeline timeline, int trackIndex, int initialValue, double time)
        {
            StepSegment[] segments = timeline.StepSegments;
            return tryFindActiveSegment(segments, timeline.LoopSpans, in timeline.Tracks[trackIndex], time, out int index, out _)
                ? segments[index].Value
                : initialValue;
        }

        /// <summary>
        /// Finds the segment whose transform is applied last at <paramref name="time"/>: the latest-starting plain or looped segment,
        /// with ties going to the later command like <see cref="osu.Framework.Graphics.Transforms.Transform"/> ID order.
        /// <paramref name="localTime"/> is <paramref name="time"/> shifted back into the winning segment's first loop iteration.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool tryFindActiveSegment<TSegment>(TSegment[] segments, LoopSpan[] loops, in TrackHeader track, double time, out int index, out double localTime)
            where TSegment : struct, ISegment
        {
            index = findLastAtOrBefore(segments, track.PlainStart, track.PlainCount, time);
            localTime = time;

            if (track.LoopCount == 0)
                return index >= 0;

            double bestStart = double.NegativeInfinity;
            int bestOrder = int.MinValue;

            if (index >= 0)
            {
                bestStart = segments[index].StartTime;
                bestOrder = segments[index].Order;
            }

            int loopEnd = track.LoopStart + track.LoopCount;

            for (int l = track.LoopStart; l < loopEnd; l++)
            {
                ref readonly LoopSpan loop = ref loops[l];
                if (time < loop.FirstSegmentStartTime)
                    continue;

                double shift = computeLoopIteration(time, in loop) * loop.Period;
                int candidate = findLastAtOrBefore(segments, loop.FirstSegmentIndex, loop.SegmentCount, time - shift);
                if (candidate < 0)
                    continue;

                double start = segments[candidate].StartTime + shift;
                int order = segments[candidate].Order;

                if (start > bestStart || (start == bestStart && order > bestOrder))
                {
                    index = candidate;
                    bestStart = start;
                    bestOrder = order;
                    localTime = time - shift;
                }
            }

            return index >= 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int findLastAtOrBefore<TSegment>(TSegment[] segments, int start, int count, double time)
            where TSegment : struct, ISegment
        {
            int end = start + count;

            // Most tracks are short enough that a forward scan beats a binary search.
            if (count <= 8)
            {
                int found = -1;
                for (int i = start; i < end && segments[i].StartTime <= time; i++)
                    found = i;

                return found;
            }

            int lo = start;
            int hi = end - 1;
            int result = -1;

            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);

                if (segments[mid].StartTime <= time)
                {
                    result = mid;
                    lo = mid + 1;
                }
                else
                    hi = mid - 1;
            }

            return result;
        }
    }
}
