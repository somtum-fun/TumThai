// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osuTK;

namespace osu.Game.Storyboards.Drawables
{
    public partial class DrawableStoryboardLayer : CompositeDrawable
    {
        public StoryboardLayer Layer { get; }
        public bool Enabled;

        internal bool UseCompiledRendering
        {
            get => ElementContainer.UseCompiledRendering;
            set => ElementContainer.UseCompiledRendering = value;
        }

        public override bool IsPresent => Enabled && base.IsPresent;

        protected LayerElementContainer ElementContainer { get; }

        public DrawableStoryboardLayer(StoryboardLayer layer)
        {
            Layer = layer;
            RelativeSizeAxes = Axes.Both;
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            Enabled = layer.VisibleWhenPassing;
            Masking = layer.Masking;

            InternalChild = ElementContainer = new LayerElementContainer(layer);
        }

        public partial class LayerElementContainer : LifetimeManagementContainer
        {
            private readonly StoryboardLayer storyboardLayer;

            internal bool UseCompiledRendering;

            public IEnumerable<Drawable> Elements => InternalChildren;

            public LayerElementContainer(StoryboardLayer layer)
            {
                storyboardLayer = layer;

                Size = new Vector2(640, 480);

                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
            }

            [BackgroundDependencyLoader]
            private void load(CancellationToken? cancellationToken)
            {
                List<StoryboardSprite>? currentRun = null;

                foreach (var element in storyboardLayer.Elements)
                {
                    cancellationToken?.ThrowIfCancellationRequested();

                    if (!element.IsDrawable)
                        continue;

                    if (UseCompiledRendering && StoryboardTimeline.CanCompile(element))
                    {
                        currentRun ??= new List<StoryboardSprite>();
                        currentRun.Add((StoryboardSprite)element);
                    }
                    else
                    {
                        if (currentRun != null)
                        {
                            AddInternal(new CompiledStoryboardSpriteBatch(currentRun));
                            currentRun = null;
                        }

                        AddInternal(element.CreateDrawable());
                    }
                }

                if (currentRun != null)
                    AddInternal(new CompiledStoryboardSpriteBatch(currentRun));
            }
        }
    }
}
