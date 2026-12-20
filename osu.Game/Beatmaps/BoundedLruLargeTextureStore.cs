// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
// Optimisation concept credited to Morasooma (https://github.com/morasooma/mosu) / GooGuTeam.

using System.Collections.Generic;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// A <see cref="LargeTextureStore"/> that retains a bounded LRU window of recently accessed textures
    /// so pooled Song Select carousel panels do not repeatedly re-decode and re-upload backgrounds when scrolling back and forth.
    /// </summary>
    internal sealed class BoundedLruLargeTextureStore : LargeTextureStore
    {
        public const int DEFAULT_RETENTION_CAPACITY = 32;

        private readonly int retentionCapacity;
        private readonly object lruLock = new object();
        private readonly Dictionary<string, LinkedListNode<RetainedItem>> index = new Dictionary<string, LinkedListNode<RetainedItem>>();
        private readonly LinkedList<RetainedItem> lru = new LinkedList<RetainedItem>();
        private bool disposed;

        internal int RetainedCount
        {
            get
            {
                lock (lruLock)
                    return index.Count;
            }
        }

        public BoundedLruLargeTextureStore(IRenderer renderer, IResourceStore<TextureUpload>? store = null, int retentionCapacity = DEFAULT_RETENTION_CAPACITY)
            : base(renderer, store)
        {
            this.retentionCapacity = retentionCapacity;
        }

        protected override bool TryGetCached(string lookupKey, out Texture texture)
        {
            bool hit = base.TryGetCached(lookupKey, out texture);

            if (hit)
                touchOrRetain(lookupKey);

            return hit;
        }

        protected override Texture CacheAndReturnTexture(string lookupKey, Texture texture)
        {
            Texture cached = base.CacheAndReturnTexture(lookupKey, texture);

            if (cached != null)
                touchOrRetain(lookupKey);

            return cached!;
        }

        private void touchOrRetain(string lookupKey)
        {
            if (retentionCapacity <= 0)
                return;

            lock (lruLock)
            {
                if (disposed)
                    return;

                if (index.TryGetValue(lookupKey, out var node))
                {
                    lru.Remove(node);
                    lru.AddFirst(node);
                    return;
                }
            }

            // Acquire an independent reference-counted handle outside lruLock so lock acquisition order never nests with LargeTextureStore.
            if (!base.TryGetCached(lookupKey, out Texture retainedHandle) || retainedHandle == null)
                return;

            Texture? evictedHandle = null;

            lock (lruLock)
            {
                if (disposed)
                {
                    evictedHandle = retainedHandle;
                }
                else if (index.TryGetValue(lookupKey, out var racedNode))
                {
                    lru.Remove(racedNode);
                    lru.AddFirst(racedNode);
                    evictedHandle = retainedHandle;
                }
                else
                {
                    var added = lru.AddFirst(new RetainedItem(lookupKey, retainedHandle));
                    index.Add(lookupKey, added);

                    if (index.Count > retentionCapacity)
                    {
                        var tail = lru.Last!;
                        lru.RemoveLast();
                        index.Remove(tail.Value.Key);
                        evictedHandle = tail.Value.Handle;
                    }
                }
            }

            evictedHandle?.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            List<Texture>? toRelease = null;

            lock (lruLock)
            {
                if (!disposed)
                {
                    disposed = true;
                    toRelease = new List<Texture>(lru.Count);

                    foreach (var item in lru)
                        toRelease.Add(item.Handle);

                    lru.Clear();
                    index.Clear();
                }
            }

            if (toRelease != null)
            {
                foreach (var handle in toRelease)
                    handle.Dispose();
            }

            base.Dispose(disposing);
        }

        private readonly record struct RetainedItem(string Key, Texture Handle);
    }
}
