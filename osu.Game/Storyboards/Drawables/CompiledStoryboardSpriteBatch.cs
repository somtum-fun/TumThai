// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;
using static osu.Game.Storyboards.Drawables.StoryboardTimeline;

namespace osu.Game.Storyboards.Drawables
{
    /// <summary>
    /// Renders a contiguous painter-order run of compiled storyboard sprites and animations through a single <see cref="Drawable"/> and <see cref="DrawNode"/>.
    /// </summary>
    internal sealed partial class CompiledStoryboardSpriteBatch : Drawable
    {
        private IReadOnlyList<StoryboardSprite>? sourceSprites;

        private StoryboardTimeline timeline = null!;
        private CompiledStoryboardDrawState drawState = null!;
        private ResolvedTextureEntry[] resolvedTextures = null!;
        private IShader textureShader = null!;

        private double lastInvalidatedTime = double.NaN;
        private RectangleF currentMaskingBounds;
        private bool hasMaskingBounds;
        private volatile bool texturesDirty;
        private ISkinSource? skin;

        [Resolved]
        private TextureStore textureStore { get; set; } = null!;

        public override bool RemoveWhenNotAlive => false;

        public CompiledStoryboardSpriteBatch(IReadOnlyList<StoryboardSprite> sprites)
        {
            sourceSprites = sprites;
            RelativeSizeAxes = Axes.Both;
            AlwaysPresent = true;
        }

        [BackgroundDependencyLoader]
        private void load(ShaderManager shaders, Storyboard storyboard, ISkinSource skin, CancellationToken? cancellationToken)
        {
            textureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
            timeline = StoryboardTimeline.Compile(sourceSprites!, cancellationToken);
            sourceSprites = null;

            drawState = new CompiledStoryboardDrawState(timeline);

            if (storyboard.UseSkinSprites)
            {
                this.skin = skin;
                skin.SourceChanged += onSkinSourceChanged;
            }

            try
            {
                resolvedTextures = resolveTextures();
            }
            catch
            {
                unsubscribeFromSkin();
                throw;
            }
        }

        // A source change can arrive during background load. Only the update thread replaces the
        // loaded table, so each draw node can keep its snapshot until the next ApplyState.
        private void onSkinSourceChanged() => texturesDirty = true;

        private void unsubscribeFromSkin()
        {
            if (skin == null)
                return;

            skin.SourceChanged -= onSkinSourceChanged;
            skin = null;
        }

        private ResolvedTextureEntry[] resolveTextures()
        {
            var descriptors = timeline.Textures;
            var entries = new ResolvedTextureEntry[descriptors.Length];

            for (int i = 0; i < descriptors.Length; i++)
            {
                ref readonly TextureDescriptor desc = ref descriptors[i];

                if (!desc.IsAnimation)
                {
                    Texture? tex = skin?.GetTexture(desc.Path, WrapMode.ClampToEdge, WrapMode.ClampToEdge)
                                   ?? textureStore.Get(desc.Path, WrapMode.ClampToEdge, WrapMode.ClampToEdge);

                    entries[i] = new ResolvedTextureEntry(tex);
                }
                else
                {
                    Texture?[]? frames = null;

                    if (skin != null)
                    {
                        var skinTextures = skin.GetTextures(Path.ChangeExtension(desc.Path, null), default, default, true, string.Empty, null, out _);
                        if (skinTextures.Length > 0)
                            frames = skinTextures;
                    }

                    if (frames == null)
                    {
                        frames = new Texture?[desc.FrameCount];
                        for (int f = 0; f < desc.FrameCount; f++)
                            frames[f] = textureStore.Get(desc.Path.Replace(".", $"{f}."));
                    }

                    var resolvedFrames = new ResolvedTexture[frames.Length];
                    for (int f = 0; f < frames.Length; f++)
                        resolvedFrames[f] = new ResolvedTexture(frames[f]);

                    entries[i] = new ResolvedTextureEntry(resolvedFrames, desc.WithFrameCount(resolvedFrames.Length));
                }
            }

            return entries;
        }

        protected override bool ComputeIsMaskedAway(RectangleF maskingBounds)
        {
            // Storyboard sprites frequently sit outside the 640x480 ElementContainer (e.g. widescreen 16:9).
            // Capture the inherited masking bounds for per-sprite culling instead of discarding the entire batch.
            if (!hasMaskingBounds || currentMaskingBounds != maskingBounds)
            {
                currentMaskingBounds = maskingBounds;
                hasMaskingBounds = true;
                Invalidate(Invalidation.DrawNode);
            }

            return false;
        }

        protected override void Update()
        {
            base.Update();

            double now = Time.Current;
            if (texturesDirty)
            {
                texturesDirty = false;
                resolvedTextures = resolveTextures();
            }
            else if (now == lastInvalidatedTime)
                return;

            lastInvalidatedTime = now;
            Invalidate(Invalidation.DrawNode);
        }

        protected override DrawNode CreateDrawNode() => new CompiledStoryboardDrawNode(this);

        protected override void Dispose(bool isDisposing)
        {
            unsubscribeFromSkin();
            base.Dispose(isDisposing);
        }

        internal static ColourInfo ApplyParentGradient(ColourInfo parentColour, in Quad screenQuad, in Matrix3 screenToParent, Vector2 parentSize, Color4 colour)
        {
            // Match Drawable's gradient interpolation in normalised parent space, including flips and rotation.
            Quad local = screenQuad * screenToParent;
            parentColour.ApplyChild(ColourInfo.SingleColour(colour), new Quad(
                Vector2.Divide(local.TopLeft, parentSize),
                Vector2.Divide(local.TopRight, parentSize),
                Vector2.Divide(local.BottomLeft, parentSize),
                Vector2.Divide(local.BottomRight, parentSize)));
            return parentColour;
        }

        private readonly struct ResolvedTexture
        {
            public readonly Texture? Texture;
            public readonly float DisplayWidth;
            public readonly float DisplayHeight;

            public ResolvedTexture(Texture? texture)
            {
                Texture = texture;
                DisplayWidth = texture?.DisplayWidth ?? 0;
                DisplayHeight = texture?.DisplayHeight ?? 0;
            }
        }

        private readonly struct ResolvedTextureEntry
        {
            public readonly ResolvedTexture Single;
            public readonly ResolvedTexture[]? Frames;
            public readonly TextureDescriptor Animation;

            public ResolvedTextureEntry(Texture? texture)
            {
                Single = new ResolvedTexture(texture);
                Frames = null;
            }

            public ResolvedTextureEntry(ResolvedTexture[] frames, TextureDescriptor animation)
            {
                Single = default;
                Frames = frames;
                Animation = animation;
            }
        }

        private readonly struct QuadRun
        {
            public readonly Texture Texture;
            public readonly int BlendingIndex;
            public readonly int Start;
            public readonly int Count;

            public QuadRun(Texture texture, int blendingIndex, int start, int count)
            {
                Texture = texture;
                BlendingIndex = blendingIndex;
                Start = start;
                Count = count;
            }
        }

        private sealed class QuadRunSlice
        {
            public readonly TexturedQuad2D[] Quads;
            public readonly QuadRun[] Runs;
            public int RunCount;

            public QuadRunSlice(int capacity)
            {
                Quads = new TexturedQuad2D[capacity];
                Runs = new QuadRun[capacity];
            }
        }

        /// <summary>
        /// Persistent, zero-allocation background workers for evaluating large compiled storyboard batches in parallel.
        /// Uses a cache-line-padded generation counter with adaptive spinning: stays warm during high-FPS bursts and parks cleanly when idle.
        /// </summary>
        private static class WorkerPool
        {
            // Total concurrent workers including the calling draw thread.
            public static readonly int MaxWorkers = Environment.ProcessorCount <= 2
                ? 1
                : Math.Clamp(Environment.ProcessorCount / 2, 2, 6);

            private static readonly long burst_gap_threshold_ticks = Stopwatch.Frequency / 500; // 2.0 ms
            private static readonly long burst_spin_ticks = (Stopwatch.Frequency * 3) / 2000;   // 1.5 ms
            private static readonly long idle_spin_ticks = Stopwatch.Frequency / 20000;         // 0.05 ms

            private static readonly object dispatch_lock = new object();
            private static readonly object park_lock = new object();
            private static Exception? workerException;

            private static PaddedLong jobGeneration;
            private static PaddedInt remainingWorkers;
            private static PaddedInt parkedWorkers;

            private static CompiledStoryboardDrawState? currentTarget;

            static WorkerPool()
            {
                int bgCount = MaxWorkers - 1;
                for (int i = 0; i < bgCount; i++)
                {
                    int workerIndex = i + 1;
                    var thread = new Thread(workerLoop)
                    {
                        IsBackground = true,
                        Name = $"StoryboardWorker-{workerIndex}",
                    };
                    thread.UnsafeStart(workerIndex);
                }
            }

            public static void Run(CompiledStoryboardDrawState state)
            {
                lock (dispatch_lock)
                {
                    if (currentTarget != null)
                        throw new InvalidOperationException("Storyboard worker dispatch cannot be nested.");

                    // Every generation uses all workers. No worker can miss a job or observe the
                    // next target until its slice is complete and it has decremented the counter.
                    currentTarget = state;
                    remainingWorkers.Value = MaxWorkers - 1;
                    Volatile.Write(ref jobGeneration.Value, jobGeneration.Value + 1);

                    // Pair with the parkedWorkers increment before the generation read in workerLoop.
                    Interlocked.MemoryBarrier();
                    if (Volatile.Read(ref parkedWorkers.Value) > 0)
                    {
                        lock (park_lock)
                            Monitor.PulseAll(park_lock);
                    }

                    Exception? failure;
                    try
                    {
                        state.EvaluateSliceToRuns(0);
                    }
                    finally
                    {
                        int spins = 0;
                        while (Volatile.Read(ref remainingWorkers.Value) != 0)
                        {
                            if (spins++ < 16000)
                                Thread.SpinWait(4);
                            else
                                Thread.Yield();
                        }

                        currentTarget = null;
                        failure = workerException;
                        workerException = null;
                    }

                    if (failure != null)
                        ExceptionDispatchInfo.Throw(failure);
                }
            }

            private static void workerLoop(object? arg)
            {
                int workerIndex = (int)arg!;
                long lastGen = 0;
                long lastWorkDoneTs = 0;
                bool inBurst = false;

                while (true)
                {
                    long gen = Volatile.Read(ref jobGeneration.Value);
                    if (gen == lastGen)
                    {
                        long spinBudget = inBurst ? burst_spin_ticks : idle_spin_ticks;
                        long spinStart = Stopwatch.GetTimestamp();
                        int iter = 0;

                        while ((gen = Volatile.Read(ref jobGeneration.Value)) == lastGen)
                        {
                            Thread.SpinWait(4);
                            if ((++iter & 63) == 0 && Stopwatch.GetTimestamp() - spinStart >= spinBudget)
                                break;
                        }

                        if (gen == lastGen)
                        {
                            inBurst = false;

                            lock (park_lock)
                            {
                                Interlocked.Increment(ref parkedWorkers.Value);
                                try
                                {
                                    while ((gen = Volatile.Read(ref jobGeneration.Value)) == lastGen)
                                        Monitor.Wait(park_lock);
                                }
                                finally
                                {
                                    Interlocked.Decrement(ref parkedWorkers.Value);
                                }
                            }
                        }
                    }

                    lastGen = gen;

                    long now = Stopwatch.GetTimestamp();
                    inBurst = lastWorkDoneTs != 0 && now - lastWorkDoneTs <= burst_gap_threshold_ticks;

                    try
                    {
                        currentTarget!.EvaluateSliceToRuns(workerIndex);
                    }
                    catch (Exception ex)
                    {
                        Interlocked.CompareExchange(ref workerException, ex, null);
                    }
                    finally
                    {
                        Interlocked.Decrement(ref remainingWorkers.Value);
                        lastWorkDoneTs = Stopwatch.GetTimestamp();
                    }
                }
            }

            [StructLayout(LayoutKind.Explicit, Size = 128)]
            private struct PaddedLong
            {
                [FieldOffset(64)]
                public long Value;
            }

            [StructLayout(LayoutKind.Explicit, Size = 128)]
            private struct PaddedInt
            {
                [FieldOffset(64)]
                public int Value;
            }
        }

        /// <summary>
        /// Mutable scratch buffers and alive-set tracking owned exclusively by the draw thread and shared across the 3 triple-buffered draw nodes.
        /// Pre-sized once at load time from <see cref="StoryboardTimeline.PeakActiveCount"/> to eliminate mid-playback resizes and GC stalls.
        /// </summary>
        private sealed class CompiledStoryboardDrawState
        {
            public const int PARALLEL_THRESHOLD = 1024;

            private readonly StoryboardTimeline timeline;
            private readonly ulong[] aliveBits;
            private int eventCursor;
            private bool hasCursorTime;

            private readonly int[] activeIndices;
            private int activeCount;

            private readonly QuadRunSlice[] slices;
            private readonly int[] sliceStarts;
            private readonly int[] sliceEnds;

            private readonly Color4[] tintedPalette;
            private Color4 cachedParentRgb;
            private bool hasCachedParentRgb;

            // Current frame evaluation parameters read by worker threads during WorkerPool.Run.
            private double evalTime;
            private Matrix3 evalMatrix;
            private bool evalAxisAligned;
            private Color4 evalParentSrgb;
            private Color4 evalParentLinearRgb;
            private float evalParentAlpha;
            private bool evalParentIsWhite;
            private RectangleF evalMaskBounds;
            private bool evalUseMaskBounds;
            private ResolvedTextureEntry[] evalTextures = null!;

            public CompiledStoryboardDrawState(StoryboardTimeline timeline)
            {
                this.timeline = timeline;
                int wordCount = (timeline.Elements.Length + 63) >> 6;
                aliveBits = new ulong[wordCount];

                int peak = timeline.PeakActiveCount;
                activeIndices = peak > 0 ? new int[peak] : Array.Empty<int>();
                tintedPalette = new Color4[timeline.ConstantSrgbColours.Length];

                if (peak == 0)
                {
                    slices = Array.Empty<QuadRunSlice>();
                    sliceStarts = Array.Empty<int>();
                    sliceEnds = Array.Empty<int>();
                    return;
                }

                // The first access to WorkerPool starts its threads, so this happens during background load rather than on the first heavy draw frame.
                int workerCount = peak >= PARALLEL_THRESHOLD ? WorkerPool.MaxWorkers : 1;
                slices = new QuadRunSlice[workerCount];
                sliceStarts = new int[workerCount];
                sliceEnds = new int[workerCount];

                int perWorkerCap = (peak + workerCount - 1) / workerCount;
                int slice0Cap = workerCount > 1 ? Math.Max(perWorkerCap, Math.Min(peak, PARALLEL_THRESHOLD)) : peak;
                slices[0] = new QuadRunSlice(slice0Cap);
                for (int w = 1; w < workerCount; w++)
                    slices[w] = new QuadRunSlice(perWorkerCap);
            }

            public void Draw(
                IRenderer renderer,
                IShader shader,
                double time,
                in DrawInfo parentDrawInfo,
                Vector2 parentSize,
                in ColourInfo parentColour,
                in BlendingParameters parentBlending,
                in RectangleF maskingBounds,
                bool useMaskBounds,
                ResolvedTextureEntry[] textureTable)
            {
                if (timeline.Elements.Length == 0 || (useMaskBounds && (maskingBounds.Width <= 0 || maskingBounds.Height <= 0)))
                    return;

                updateAliveSet(time);
                if (activeCount == 0)
                    return;

                bool hasSingleParentColour = parentColour.TryExtractSingleColour(out SRGBColour singleParent);
                Color4 parentSrgb = hasSingleParentColour ? singleParent.SRGB : Color4.White;

                bool parentIsWhite = parentSrgb.R == 1f && parentSrgb.G == 1f && parentSrgb.B == 1f;
                Color4 parentLinearRgb = parentIsWhite ? Color4.White : parentSrgb.ToLinear();
                ensureTintedPalette(parentSrgb, parentLinearRgb, parentIsWhite);

                evalTime = time;
                evalMatrix = parentDrawInfo.Matrix;
                evalAxisAligned = evalMatrix.M12 == 0f && evalMatrix.M21 == 0f;
                evalParentSrgb = parentSrgb;
                evalParentLinearRgb = parentLinearRgb;
                evalParentAlpha = parentSrgb.A;
                evalParentIsWhite = parentIsWhite;
                evalMaskBounds = maskingBounds;
                evalUseMaskBounds = useMaskBounds;
                evalTextures = textureTable;

                int sliceCount = activeCount >= PARALLEL_THRESHOLD ? slices.Length : 1;
                if (hasSingleParentColour)
                {
                    if (sliceCount == 1)
                    {
                        sliceStarts[0] = 0;
                        sliceEnds[0] = activeCount;
                        EvaluateSliceToRuns(0);
                    }
                    else
                    {
                        int chunk = (activeCount + sliceCount - 1) / sliceCount;
                        for (int w = 0; w < sliceCount; w++)
                        {
                            int s = w * chunk;
                            sliceStarts[w] = s;
                            sliceEnds[w] = Math.Min(s + chunk, activeCount);
                        }

                        WorkerPool.Run(this);
                    }
                }

                shader.Bind();
                try
                {
                    if (hasSingleParentColour)
                        submitSliceRuns(renderer, sliceCount, in parentBlending);
                    else
                        evaluateAndSubmitGradient(renderer, in parentColour, in parentBlending, in parentDrawInfo.MatrixInverse, parentSize);
                }
                finally
                {
                    renderer.SetBlend(parentBlending);
                    shader.Unbind();
                }
            }

            private void ensureTintedPalette(Color4 parentSrgb, Color4 parentLinearRgb, bool parentIsWhite)
            {
                Color4 key = new Color4(parentSrgb.R, parentSrgb.G, parentSrgb.B, 1f);
                if (hasCachedParentRgb && key == cachedParentRgb)
                    return;

                cachedParentRgb = key;
                hasCachedParentRgb = true;

                Color4[] srgb = timeline.ConstantSrgbColours;
                Color4[] linear = timeline.ConstantLinearColours;

                for (int i = 0; i < srgb.Length; i++)
                    tintedPalette[i] = StoryboardTimelineEvaluator.Tint(srgb[i], linear[i], parentSrgb, parentLinearRgb, parentIsWhite);
            }

            private void updateAliveSet(double time)
            {
                LifetimeEvent[] events = timeline.LifetimeEvents;
                int eventLen = events.Length;

                if (!hasCursorTime)
                {
                    rebuildAliveSet(time);
                    hasCursorTime = true;
                    extractActiveIndices();
                    return;
                }

                // Fast path for steady sequential playback: no lifetime boundary crossed since previous frame.
                if ((eventCursor == eventLen || events[eventCursor].Time > time)
                    && (eventCursor == 0 || events[eventCursor - 1].Time <= time))
                {
                    return;
                }

                int targetCursor = findUpperBound(events, time);
                if (targetCursor == eventCursor)
                    return;

                int delta = Math.Abs(targetCursor - eventCursor);

                if (delta > timeline.Elements.Length / 2)
                {
                    rebuildAliveSet(time, targetCursor);
                }
                else if (targetCursor > eventCursor)
                {
                    for (int i = eventCursor; i < targetCursor; i++)
                    {
                        ref readonly LifetimeEvent ev = ref events[i];
                        int idx = ev.ElementIndex;
                        if (!ev.IsExit)
                            aliveBits[idx >> 6] |= 1UL << (idx & 63);
                        else
                            aliveBits[idx >> 6] &= ~(1UL << (idx & 63));
                    }

                    eventCursor = targetCursor;
                }
                else
                {
                    for (int i = eventCursor - 1; i >= targetCursor; i--)
                    {
                        ref readonly LifetimeEvent ev = ref events[i];
                        int idx = ev.ElementIndex;
                        if (!ev.IsExit)
                            aliveBits[idx >> 6] &= ~(1UL << (idx & 63));
                        else
                            aliveBits[idx >> 6] |= 1UL << (idx & 63);
                    }

                    eventCursor = targetCursor;
                }

                extractActiveIndices();
            }

            private void rebuildAliveSet(double time, int precomputedCursor = -1)
            {
                Array.Clear(aliveBits);
                CompiledElement[] elems = timeline.Elements;

                for (int i = 0; i < elems.Length; i++)
                {
                    if (elems[i].RenderStartTime <= time && time < elems[i].RenderEndTime)
                        aliveBits[i >> 6] |= 1UL << (i & 63);
                }

                eventCursor = precomputedCursor >= 0 ? precomputedCursor : findUpperBound(timeline.LifetimeEvents, time);
            }

            private static int findUpperBound(LifetimeEvent[] events, double time)
            {
                int lo = 0;
                int hi = events.Length;

                while (lo < hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (events[mid].Time <= time)
                        lo = mid + 1;
                    else
                        hi = mid;
                }

                return lo;
            }

            private void extractActiveIndices()
            {
                int dst = 0;
                int[] indices = activeIndices;

                for (int w = 0; w < aliveBits.Length; w++)
                {
                    ulong word = aliveBits[w];
                    int baseIdx = w << 6;

                    while (word != 0)
                    {
                        int bit = System.Numerics.BitOperations.TrailingZeroCount(word);
                        indices[dst++] = baseIdx + bit;
                        word &= word - 1;
                    }
                }

                activeCount = dst;
            }

            internal void EvaluateSliceToRuns(int workerIndex)
            {
                int start = sliceStarts[workerIndex];
                int end = sliceEnds[workerIndex];
                QuadRunSlice slice = slices[workerIndex];

                if (start >= end)
                {
                    slice.RunCount = 0;
                    return;
                }

                CompiledElement[] elems = timeline.Elements;
                int[] indices = activeIndices;
                Color4[] palette = tintedPalette;
                ResolvedTextureEntry[] textures = evalTextures;
                TexturedQuad2D[] outQuads = slice.Quads;
                QuadRun[] outRuns = slice.Runs;

                double time = evalTime;
                Matrix3 m = evalMatrix;
                bool axisAligned = evalAxisAligned;
                Color4 parentSrgb = evalParentSrgb;
                Color4 parentLinearRgb = evalParentLinearRgb;
                float parentAlpha = evalParentAlpha;
                bool parentIsWhite = evalParentIsWhite;

                bool useMaskBounds = evalUseMaskBounds;
                float maskLeft = evalMaskBounds.Left - Precision.FLOAT_EPSILON;
                float maskRight = evalMaskBounds.Right + Precision.FLOAT_EPSILON;
                float maskTop = evalMaskBounds.Top - Precision.FLOAT_EPSILON;
                float maskBottom = evalMaskBounds.Bottom + Precision.FLOAT_EPSILON;

                int quadCount = 0;
                int runCount = 0;
                Texture? runTexture = null;
                int runBlendIdx = -1;
                int runStart = 0;

                for (int i = start; i < end; i++)
                {
                    ref readonly CompiledElement elem = ref elems[indices[i]];
                    Texture? tex = evaluateQuad(
                        in elem, time, in m, axisAligned,
                        useMaskBounds, maskLeft, maskRight, maskTop, maskBottom,
                        palette, parentSrgb, parentLinearRgb, parentAlpha, parentIsWhite,
                        textures, ref outQuads[quadCount]);

                    if (tex == null)
                        continue;

                    int blendIdx = evaluateBlendingIndex(in elem, time);

                    if (runTexture != null && (!ReferenceEquals(tex, runTexture) || blendIdx != runBlendIdx))
                    {
                        outRuns[runCount++] = new QuadRun(runTexture, runBlendIdx, runStart, quadCount - runStart);
                        runStart = quadCount;
                    }

                    runTexture = tex;
                    runBlendIdx = blendIdx;
                    quadCount++;
                }

                if (runTexture != null && quadCount > runStart)
                    outRuns[runCount++] = new QuadRun(runTexture, runBlendIdx, runStart, quadCount - runStart);

                slice.RunCount = runCount;
            }

            private void submitSliceRuns(IRenderer renderer, int sliceCount, in BlendingParameters parentBlending)
            {
                BlendingParameters[] blendPalette = timeline.BlendingPalette;
                BlendingParameters activeBlending = parentBlending;

                for (int w = 0; w < sliceCount; w++)
                {
                    QuadRunSlice slice = slices[w];
                    int runCount = slice.RunCount;
                    if (runCount == 0)
                        continue;

                    QuadRun[] runs = slice.Runs;
                    TexturedQuad2D[] quads = slice.Quads;

                    for (int r = 0; r < runCount; r++)
                    {
                        ref readonly QuadRun run = ref runs[r];
                        if (!run.Texture.Available)
                            continue;

                        BlendingParameters resolvedBlend = blendPalette[run.BlendingIndex];
                        resolvedBlend.CopyFromParent(parentBlending);

                        if (activeBlending != resolvedBlend)
                        {
                            renderer.SetBlend(resolvedBlend);
                            activeBlending = resolvedBlend;
                        }

                        renderer.DrawTexturedQuads(run.Texture, quads.AsSpan(run.Start, run.Count));
                    }
                }
            }

            private void evaluateAndSubmitGradient(IRenderer renderer, in ColourInfo parentColour, in BlendingParameters parentBlending, in Matrix3 screenToParent, Vector2 parentSize)
            {
                CompiledElement[] elems = timeline.Elements;
                int[] indices = activeIndices;
                int count = activeCount;
                Color4[] palette = tintedPalette;
                BlendingParameters[] blendPalette = timeline.BlendingPalette;
                ResolvedTextureEntry[] textures = evalTextures;

                double time = evalTime;
                Matrix3 m = evalMatrix;
                bool axisAligned = evalAxisAligned;
                bool useMaskBounds = evalUseMaskBounds;
                float maskLeft = evalMaskBounds.Left - Precision.FLOAT_EPSILON;
                float maskRight = evalMaskBounds.Right + Precision.FLOAT_EPSILON;
                float maskTop = evalMaskBounds.Top - Precision.FLOAT_EPSILON;
                float maskBottom = evalMaskBounds.Bottom + Precision.FLOAT_EPSILON;

                BlendingParameters activeBlending = parentBlending;
                TexturedQuad2D quad = default;

                for (int i = 0; i < count; i++)
                {
                    ref readonly CompiledElement elem = ref elems[indices[i]];
                    Texture? tex = evaluateQuad(
                        in elem, time, in m, axisAligned,
                        useMaskBounds, maskLeft, maskRight, maskTop, maskBottom,
                        palette, Color4.White, Color4.White, 1f, parentIsWhite: true,
                        textures, ref quad);

                    if (tex?.Available != true)
                        continue;

                    BlendingParameters resolvedBlend = blendPalette[evaluateBlendingIndex(in elem, time)];
                    resolvedBlend.CopyFromParent(parentBlending);

                    if (activeBlending != resolvedBlend)
                    {
                        renderer.SetBlend(resolvedBlend);
                        activeBlending = resolvedBlend;
                    }

                    var screenQuad = new Quad(quad.TopLeft, quad.TopRight, quad.BottomLeft, quad.BottomRight);
                    ColourInfo combined = ApplyParentGradient(parentColour, in screenQuad, in screenToParent, parentSize, quad.Colour);
                    renderer.DrawQuad(tex, screenQuad, combined);
                }
            }

            /// <summary>
            /// Evaluates the screen-space quad and colour of an element at <paramref name="time"/>.
            /// </summary>
            /// <returns>The texture to draw <paramref name="quad"/> with, or <c>null</c> if the element is not present or is masked away.</returns>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private Texture? evaluateQuad(
                in CompiledElement elem,
                double time,
                in Matrix3 m,
                bool axisAligned,
                bool useMaskBounds,
                float maskLeft,
                float maskRight,
                float maskTop,
                float maskBottom,
                Color4[] palette,
                Color4 parentSrgb,
                Color4 parentLinearRgb,
                float parentAlpha,
                bool parentIsWhite,
                ResolvedTextureEntry[] textures,
                ref TexturedQuad2D quad)
            {
                TrackMask mask = elem.AnimatedTracks;

                // 1. Alpha and scale first, to skip hidden elements before evaluating geometry.
                float alpha = EffectiveAlpha((mask & TrackMask.Alpha) != 0
                    ? StoryboardTimelineEvaluator.EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.Alpha), elem.ConstAlpha, time)
                    : elem.ConstAlpha);

                if (alpha <= VISIBILITY_CUTOFF)
                    return null;

                float scale = (mask & TrackMask.Scale) != 0
                    ? StoryboardTimelineEvaluator.EvaluateScale(timeline, elem.GetTrackIndex(TrackMask.Scale), elem.ConstScale, time)
                    : elem.ConstScale;

                if (scale == 0f)
                    return null;

                Vector2 vectorScale = (mask & TrackMask.VectorScale) != 0
                    ? StoryboardTimelineEvaluator.EvaluateVector2(timeline, elem.GetTrackIndex(TrackMask.VectorScale), elem.ConstVectorScale, time)
                    : elem.ConstVectorScale;

                // Drawable.IsPresent checks the combined draw scale, which can underflow to zero.
                float scaleX = scale * vectorScale.X;
                float scaleY = scale * vectorScale.Y;

                if (scaleX == 0f || scaleY == 0f)
                    return null;

                // 2. Position.
                float x = (mask & TrackMask.X) != 0
                    ? StoryboardTimelineEvaluator.EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.X), elem.ConstX, time)
                    : elem.ConstX;

                float y = (mask & TrackMask.Y) != 0
                    ? StoryboardTimelineEvaluator.EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.Y), elem.ConstY, time)
                    : elem.ConstY;

                if (float.IsNaN(x) || float.IsNaN(y))
                    return null;

                // 3. Texture and display size.
                ref readonly ResolvedTextureEntry texEntry = ref textures[elem.TextureDescriptorIndex];
                ResolvedTexture resolvedTex;

                if ((elem.Flags & ElementFlags.IsAnimation) == 0)
                    resolvedTex = texEntry.Single;
                else
                {
                    ResolvedTexture[]? frames = texEntry.Frames;
                    if (frames == null || frames.Length == 0)
                        return null;

                    resolvedTex = frames[StoryboardTimelineEvaluator.ComputeAnimationFrameIndex(in elem, in texEntry.Animation, time)];
                }

                Texture? tex = resolvedTex.Texture;
                float w = resolvedTex.DisplayWidth;
                float h = resolvedTex.DisplayHeight;

                if (tex == null || w == 0f || h == 0f)
                    return null;

                // 4. Flip, origin adjustment, rotation, and screen-space quad corners.
                bool flipH = (mask & TrackMask.FlipH) != 0
                    ? StoryboardTimelineEvaluator.EvaluateStep(timeline, elem.GetTrackIndex(TrackMask.FlipH), (elem.Flags & ElementFlags.ConstFlipH) != 0 ? 1 : 0, time) != 0
                    : (elem.Flags & ElementFlags.ConstFlipH) != 0;

                bool flipV = (mask & TrackMask.FlipV) != 0
                    ? StoryboardTimelineEvaluator.EvaluateStep(timeline, elem.GetTrackIndex(TrackMask.FlipV), (elem.Flags & ElementFlags.ConstFlipV) != 0 ? 1 : 0, time) != 0
                    : (elem.Flags & ElementFlags.ConstFlipV) != 0;

                float drawScaleX = flipH ? -scaleX : scaleX;
                float drawScaleY = flipV ? -scaleY : scaleY;

                // Match DrawInfo.ApplyTransform epsilon clamp for tiny non-zero scales.
                if (MathF.Abs(drawScaleX) < Precision.FLOAT_EPSILON)
                    drawScaleX = (drawScaleX < 0f ? -1f : 1f) * Precision.FLOAT_EPSILON;
                if (MathF.Abs(drawScaleY) < Precision.FLOAT_EPSILON)
                    drawScaleY = (drawScaleY < 0f ? -1f : 1f) * Precision.FLOAT_EPSILON;

                float ox = (elem.BaseOrigin & Anchor.x1) != 0 ? 0.5f : (elem.BaseOrigin & Anchor.x2) != 0 ? 1f : 0f;
                float oy = (elem.BaseOrigin & Anchor.y1) != 0 ? 0.5f : (elem.BaseOrigin & Anchor.y2) != 0 ? 1f : 0f;

                if ((flipH ^ (vectorScale.X < 0f)) && (elem.BaseOrigin & (Anchor.x0 | Anchor.x2)) != 0)
                    ox = 1f - ox;
                if ((flipV ^ (vectorScale.Y < 0f)) && (elem.BaseOrigin & (Anchor.y0 | Anchor.y2)) != 0)
                    oy = 1f - oy;

                float rotation = (mask & TrackMask.Rotation) != 0
                    ? StoryboardTimelineEvaluator.EvaluateFloat(timeline, elem.GetTrackIndex(TrackMask.Rotation), elem.ConstRotation, time)
                    : elem.ConstRotation;

                Vector2 tl, tr, br, bl;

                if (rotation == 0f && axisAligned)
                {
                    float axX = m.M11 * drawScaleX * w;
                    float ayY = m.M22 * drawScaleY * h;
                    float x0 = m.M31 + m.M11 * x - axX * ox;
                    float y0 = m.M32 + m.M22 * y - ayY * oy;
                    float x1 = x0 + axX;
                    float y1 = y0 + ayY;

                    if (useMaskBounds)
                    {
                        float minX = x0 < x1 ? x0 : x1;
                        float maxX = x0 < x1 ? x1 : x0;
                        float minY = y0 < y1 ? y0 : y1;
                        float maxY = y0 < y1 ? y1 : y0;

                        if (maxX < maskLeft || minX > maskRight || maxY < maskTop || minY > maskBottom)
                            return null;
                    }

                    tl = new Vector2(x0, y0);
                    tr = new Vector2(x1, y0);
                    br = new Vector2(x1, y1);
                    bl = new Vector2(x0, y1);
                }
                else
                {
                    float r0x = m.M11;
                    float r0y = m.M12;
                    float r1x = m.M21;
                    float r1y = m.M22;
                    float tx = m.M31 + r0x * x + r1x * y;
                    float ty = m.M32 + r0y * x + r1y * y;

                    if (rotation != 0f)
                    {
                        (float sin, float cos) = MathF.SinCos(float.DegreesToRadians(rotation));
                        float nr0x = r0x * cos + r1x * sin;
                        float nr0y = r0y * cos + r1y * sin;
                        float nr1x = r1x * cos - r0x * sin;
                        float nr1y = r1y * cos - r0y * sin;
                        r0x = nr0x;
                        r0y = nr0y;
                        r1x = nr1x;
                        r1y = nr1y;
                    }

                    float axX = r0x * drawScaleX * w;
                    float axY = r0y * drawScaleX * w;
                    float ayX = r1x * drawScaleY * h;
                    float ayY = r1y * drawScaleY * h;

                    float tlX = tx - axX * ox - ayX * oy;
                    float tlY = ty - axY * ox - ayY * oy;

                    tl = new Vector2(tlX, tlY);
                    tr = new Vector2(tlX + axX, tlY + axY);
                    bl = new Vector2(tlX + ayX, tlY + ayY);
                    br = new Vector2(tlX + axX + ayX, tlY + axY + ayY);

                    if (useMaskBounds)
                    {
                        float minX = MathF.Min(MathF.Min(tl.X, tr.X), MathF.Min(bl.X, br.X));
                        float maxX = MathF.Max(MathF.Max(tl.X, tr.X), MathF.Max(bl.X, br.X));
                        float minY = MathF.Min(MathF.Min(tl.Y, tr.Y), MathF.Min(bl.Y, br.Y));
                        float maxY = MathF.Max(MathF.Max(tl.Y, tr.Y), MathF.Max(bl.Y, br.Y));

                        if (maxX < maskLeft || minX > maskRight || maxY < maskTop || minY > maskBottom)
                            return null;
                    }
                }

                // 5. Colour. The palette holds the constant colours already tinted by the parent.
                Color4 colour = (mask & TrackMask.Colour) != 0
                    ? StoryboardTimelineEvaluator.EvaluateColour(
                        timeline, elem.GetTrackIndex(TrackMask.Colour), palette[elem.ConstColourIndex], parentSrgb, parentLinearRgb, parentIsWhite, time)
                    : palette[elem.ConstColourIndex];

                colour.A *= parentAlpha * alpha;

                quad = new TexturedQuad2D(tl, tr, br, bl, colour);
                return tex;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private int evaluateBlendingIndex(in CompiledElement elem, double time)
                => (elem.AnimatedTracks & TrackMask.Blending) != 0
                    ? StoryboardTimelineEvaluator.EvaluateStep(timeline, elem.GetTrackIndex(TrackMask.Blending), elem.ConstBlendingIndex, time)
                    : elem.ConstBlendingIndex;
        }

        private sealed class CompiledStoryboardDrawNode : DrawNode
        {
            private new CompiledStoryboardSpriteBatch Source => (CompiledStoryboardSpriteBatch)base.Source;

            private CompiledStoryboardDrawState drawState = null!;
            private IShader textureShader = null!;
            private ResolvedTextureEntry[] textureTable = null!;
            private double currentTime;
            private Vector2 parentSize;
            private RectangleF maskingBounds;
            private bool hasMaskingBounds;

            public CompiledStoryboardDrawNode(CompiledStoryboardSpriteBatch source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();

                drawState = Source.drawState;
                textureShader = Source.textureShader;
                textureTable = Source.resolvedTextures;
                currentTime = Source.Time.Current;
                parentSize = Source.DrawSize;
                maskingBounds = Source.currentMaskingBounds;
                hasMaskingBounds = Source.hasMaskingBounds;
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                DrawInfo drawInfo = DrawInfo;
                DrawColourInfo drawColourInfo = DrawColourInfo;

                drawState.Draw(
                    renderer,
                    textureShader,
                    currentTime,
                    in drawInfo,
                    parentSize,
                    in drawColourInfo.Colour,
                    in drawColourInfo.Blending,
                    in maskingBounds,
                    hasMaskingBounds,
                    textureTable);
            }
        }
    }
}
