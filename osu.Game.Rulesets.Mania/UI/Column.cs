// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Platform;
using osu.Game.Extensions;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.Configuration;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Mania.Skinning;
using osu.Game.Rulesets.Mania.Skinning.Legacy;
using osu.Game.Rulesets.Mania.UI.Components;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Mania.UI
{
    [Cached]
    public partial class Column : ScrollingPlayfield, IKeyBindingHandler<ManiaAction>
    {
        public const float COLUMN_WIDTH = 80;
        public const float SPECIAL_COLUMN_WIDTH = 70;

        /// <summary>
        /// The index of this column as part of the whole playfield.
        /// </summary>
        public readonly int Index;

        public readonly Bindable<ManiaAction> Action = new Bindable<ManiaAction>();

        public readonly ColumnHitObjectArea HitObjectArea;

        internal readonly Container BackgroundContainer = new Container { RelativeSizeAxes = Axes.Both };

        internal readonly Container TopLevelContainer = new Container { RelativeSizeAxes = Axes.Both };

        private DrawablePool<PoolableHitExplosion> hitExplosionPool = null!;
        private readonly OrderedHitPolicy hitPolicy;
        public Container UnderlayElements => HitObjectArea.UnderlayElements;

        private GameplaySampleTriggerSource sampleTriggerSource = null!;

        /// <summary>
        /// Whether this is a special (ie. scratch) column.
        /// </summary>
        public readonly bool IsSpecial;

        public readonly Bindable<Color4> AccentColour = new Bindable<Color4>(Color4.Black);

        private IBindable<bool> touchOverlay = null!;

        private float leftColumnSpacing;
        private float rightColumnSpacing;

        private readonly Lock legacyHoldLightLock = new Lock();
        private readonly HashSet<object> activeLegacyHoldLightOwners = new HashSet<object>();
        private HitTargetInsetContainer? legacyHoldLightContainer;
        private Drawable? legacyHoldLight;
        private bool legacyHoldLightLoaded;
        private int legacyHoldLightGeneration;

        public Column(int index, bool isSpecial)
        {
            Index = index;
            IsSpecial = isSpecial;

            RelativeSizeAxes = Axes.Y;
            Width = COLUMN_WIDTH;

            hitPolicy = new OrderedHitPolicy(HitObjectContainer);
            HitObjectArea = new ColumnHitObjectArea
            {
                RelativeSizeAxes = Axes.Both,
                Child = HitObjectContainer,
            };
        }

        [Resolved]
        private ISkinSource skin { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(GameHost host, ManiaRulesetConfigManager? rulesetConfig)
        {
            SkinnableDrawable keyArea;

            skin.SourceChanged += onSourceChanged;
            onSourceChanged();

            InternalChildren = new Drawable[]
            {
                hitExplosionPool = new DrawablePool<PoolableHitExplosion>(5),
                sampleTriggerSource = new GameplaySampleTriggerSource(HitObjectContainer),
                HitObjectArea,
                keyArea = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.KeyArea), _ => new DefaultKeyArea())
                {
                    RelativeSizeAxes = Axes.Both,
                },
                // For input purposes, the background is added at the highest depth, but is then proxied back below all other elements externally
                // (see `Stage.columnBackgrounds`).
                BackgroundContainer,
                TopLevelContainer
            };

            var background = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.ColumnBackground), _ => new DefaultColumnBackground())
            {
                RelativeSizeAxes = Axes.Both,
            };

            background.ApplyGameWideClock(host);
            keyArea.ApplyGameWideClock(host);

            BackgroundContainer.Add(background);
            TopLevelContainer.Add(HitObjectArea.Explosions.CreateProxy());

            RegisterPool<Note, DrawableNote>(10, 50);
            RegisterPool<HoldNote, DrawableHoldNote>(10, 50);
            RegisterPool<HeadNote, DrawableHoldNoteHead>(10, 50);
            RegisterPool<TailNote, DrawableHoldNoteTail>(10, 50);
            RegisterPool<HoldNoteBody, DrawableHoldNoteBody>(10, 50);

            if (rulesetConfig != null)
                touchOverlay = rulesetConfig.GetBindable<bool>(ManiaRulesetSetting.TouchOverlay);

            Direction.BindValueChanged(onScrollingDirectionChanged);
        }

        private void onScrollingDirectionChanged(ValueChangedEvent<ScrollingDirection> dir)
        {
            Drawable? light;

            lock (legacyHoldLightLock)
                light = legacyHoldLight;

            if (light != null)
                light.Anchor = dir.NewValue == ScrollingDirection.Up ? Anchor.TopCentre : Anchor.BottomCentre;
        }

        internal void ReleaseLegacyHoldLightFromDispose(object owner)
        {
            if (IsDisposed)
                return;

            Scheduler.Add(() => SetLegacyHoldLight(owner, false));
        }

        internal void SetLegacyHoldLight(object owner, bool active)
        {
            if (IsDisposed)
                return;

            if (active)
            {
                if (!activeLegacyHoldLightOwners.Add(owner) || activeLegacyHoldLightOwners.Count > 1)
                    return;

                // Reloads after a skin change, if no body piece has done so yet.
                LoadLegacyHoldLight();

                HitTargetInsetContainer? container;
                Drawable? light;

                lock (legacyHoldLightLock)
                {
                    container = legacyHoldLightContainer;
                    light = legacyHoldLight;
                }

                if (container == null)
                    return;

                if (light != null)
                    light.Anchor = Direction.Value == ScrollingDirection.Up ? Anchor.TopCentre : Anchor.BottomCentre;

                // Clear any pending fade out and removal.
                container.ClearTransforms();

                if (container.Parent == null)
                    TopLevelContainer.Add(container);

                // The light must be seeked only after being loaded, otherwise a nullref occurs (https://github.com/ppy/osu-framework/issues/3847).
                if (light is TextureAnimation lightAnimation && lightAnimation.IsLoaded)
                    lightAnimation.GotoFrame(0);

                container.FadeIn(80);
            }
            else
            {
                HitTargetInsetContainer? container;

                lock (legacyHoldLightLock)
                    container = legacyHoldLightContainer;

                if (!activeLegacyHoldLightOwners.Remove(owner) || activeLegacyHoldLightOwners.Count > 0 || container == null)
                    return;

                container.FadeOut(120)
                         .OnComplete(d => TopLevelContainer.Remove(d, false));
            }
        }

        /// <summary>
        /// Creates the hold light shared by this column's legacy hold notes, without adding it to the hierarchy.
        /// Safe to call from background load threads.
        /// </summary>
        internal void LoadLegacyHoldLight()
        {
            int generation;

            lock (legacyHoldLightLock)
            {
                if (legacyHoldLightLoaded || IsDisposed)
                    return;

                generation = legacyHoldLightGeneration;
            }

            string lightImage = skin.GetManiaSkinConfig<string>(LegacyManiaSkinConfigurationLookups.HoldNoteLightImage, Index)?.Value
                                ?? "lightingL";

            float lightScale = skin.GetManiaSkinConfig<float>(LegacyManiaSkinConfigurationLookups.HoldNoteLightScale, Index)?.Value
                               ?? 1;

            // Create a temporary animation to retrieve the number of frames, in an effort to calculate the intended frame length.
            using var tmp = skin.GetAnimation(lightImage, true, false);
            double frameLength = 0;

            if (tmp is IFramedAnimation tmpAnimation && tmpAnimation.FrameCount > 0)
                frameLength = Math.Max(1000 / 60.0, 170.0 / tmpAnimation.FrameCount);

            var light = skin.GetAnimation(lightImage, true, true, frameLength: frameLength)?.With(d =>
            {
                d.Origin = Anchor.Centre;
                d.Anchor = Direction.Value == ScrollingDirection.Up ? Anchor.TopCentre : Anchor.BottomCentre;
                d.Blending = BlendingParameters.Additive;
                d.Scale = new Vector2(lightScale);
            });

            HitTargetInsetContainer? container = light != null
                ? new HitTargetInsetContainer
                {
                    Alpha = 0,
                    Child = light
                }
                : null;

            bool keep = false;

            lock (legacyHoldLightLock)
            {
                if (!IsDisposed && !legacyHoldLightLoaded && generation == legacyHoldLightGeneration)
                {
                    legacyHoldLight = light;
                    legacyHoldLightContainer = container;
                    legacyHoldLightLoaded = true;
                    keep = true;
                }
            }

            if (!keep)
                container?.Dispose();
        }

        private void resetLegacyHoldLight()
        {
            HitTargetInsetContainer? container;

            lock (legacyHoldLightLock)
            {
                legacyHoldLightGeneration++;
                container = legacyHoldLightContainer;
                legacyHoldLightContainer = null;
                legacyHoldLight = null;
                legacyHoldLightLoaded = false;
            }

            if (container != null)
            {
                if (container.Parent != null)
                    TopLevelContainer.Remove(container, true);
                else
                    container.Dispose();
            }

            activeLegacyHoldLightOwners.Clear();
        }

        private void onSourceChanged()
        {
            resetLegacyHoldLight();

            AccentColour.Value = skin.GetManiaSkinConfig<Color4>(LegacyManiaSkinConfigurationLookups.ColumnBackgroundColour, Index)?.Value ?? Color4.Black;

            leftColumnSpacing = skin.GetConfig<ManiaSkinConfigurationLookup, float>(
                                        new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.LeftColumnSpacing, Index))
                                    ?.Value ?? Stage.COLUMN_SPACING;

            rightColumnSpacing = skin.GetConfig<ManiaSkinConfigurationLookup, float>(
                                         new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.RightColumnSpacing, Index))
                                     ?.Value ?? Stage.COLUMN_SPACING;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            NewResult += OnNewResult;
        }

        protected override void Dispose(bool isDisposing)
        {
            // must happen before children are disposed in base call to prevent illegal accesses to the hit explosion pool.
            NewResult -= OnNewResult;

            if (skin.IsNotNull())
                skin.SourceChanged -= onSourceChanged;

            HitTargetInsetContainer? unattachedContainer;

            lock (legacyHoldLightLock)
            {
                legacyHoldLightGeneration++;
                unattachedContainer = legacyHoldLightContainer?.Parent == null ? legacyHoldLightContainer : null;
                legacyHoldLightContainer = null;
                legacyHoldLight = null;
                legacyHoldLightLoaded = false;
            }

            unattachedContainer?.Dispose();

            activeLegacyHoldLightOwners.Clear();
            base.Dispose(isDisposing);
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
            dependencies.CacheAs<IBindable<ManiaAction>>(Action);
            return dependencies;
        }

        protected override void OnNewDrawableHitObject(DrawableHitObject drawableHitObject)
        {
            base.OnNewDrawableHitObject(drawableHitObject);

            DrawableManiaHitObject maniaObject = (DrawableManiaHitObject)drawableHitObject;

            maniaObject.AccentColour.BindTo(AccentColour);
            maniaObject.CheckHittable = hitPolicy.IsHittable;
        }

        internal void OnNewResult(DrawableHitObject judgedObject, JudgementResult result)
        {
            if (result.IsHit)
                hitPolicy.HandleHit(judgedObject);

            if (!result.IsHit || !judgedObject.DisplayResult || !DisplayJudgements.Value)
                return;

            HitObjectArea.Explosions.Add(hitExplosionPool.Get(e => e.Apply(result)));
        }

        public bool OnPressed(KeyBindingPressEvent<ManiaAction> e)
        {
            if (e.Action != Action.Value)
                return false;

            sampleTriggerSource.Play();
            return true;
        }

        public void OnReleased(KeyBindingReleaseEvent<ManiaAction> e)
        {
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            // Extend input coverage to the gaps close to this column.
            var spacingInflation = new MarginPadding { Left = leftColumnSpacing, Right = rightColumnSpacing };
            return DrawRectangle.Inflate(spacingInflation).Contains(ToLocalSpace(screenSpacePos));
        }

        #region Touch Input

        [Resolved]
        private ManiaInputManager? maniaInputManager { get; set; }

        private int touchActivationCount;

        protected override bool OnTouchDown(TouchDownEvent e)
        {
            // if touch overlay is visible, disallow columns from handling touch directly.
            if (touchOverlay.Value)
                return false;

            maniaInputManager?.KeyBindingContainer.TriggerPressed(Action.Value);
            touchActivationCount++;
            return true;
        }

        protected override void OnTouchUp(TouchUpEvent e)
        {
            touchActivationCount--;

            if (touchActivationCount == 0)
                maniaInputManager?.KeyBindingContainer.TriggerReleased(Action.Value);
        }

        #endregion
    }
}
