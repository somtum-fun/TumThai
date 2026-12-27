// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.Audio;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.Judgements;
using osu.Game.Rulesets.Mania.Skinning.Default;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Screens.Play;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.Mania.Objects.Drawables
{
    /// <summary>
    /// Visualises a <see cref="HoldNote"/> hit object.
    /// </summary>
    public partial class DrawableHoldNote : DrawableManiaHitObject<HoldNote>, IKeyBindingHandler<ManiaAction>
    {
        public override bool DisplayResult => false;

        /// <summary>
        /// Whether the user is currently pressing the hold note.
        /// </summary>
        public IBindable<bool> IsHolding => isHolding;

        private readonly Bindable<bool> isHolding = new Bindable<bool>();

        /// <summary>
        /// The time at which the user starting missing the hold note.
        /// This could be the time at which they missed the head, broke on the body, or missed the tail.
        /// </summary>
        public IBindable<double?> MissingStartTime => missingStartTime;

        private readonly Bindable<double?> missingStartTime = new Bindable<double?>();

        public DrawableHoldNoteHead Head { get; private set; }
        public DrawableHoldNoteTail Tail { get; private set; }
        public DrawableHoldNoteBody Body { get; private set; }

        private Container<DrawableHoldNoteHead> headContainer;
        private Container<DrawableHoldNoteTail> tailContainer;

        private PausableSkinnableSound slidingSample;

        /// <summary>
        /// Clips the body and tail as the hold note is being held.
        /// Masking is enabled dynamically only when clipping is required.
        /// </summary>
        private Container clipContainer;

        private SkinnableDrawable bodyPiece;

        private float sizingRatio = 1;
        private float lastLayoutDrawHeight = float.NaN;
        private float lastLayoutHeadHeight = float.NaN;
        private float lastLayoutTailHeight = float.NaN;
        private float lastLayoutSizingRatio = float.NaN;

        public DrawableHoldNote()
            : this(null)
        {
        }

        public DrawableHoldNote(HoldNote hitObject)
            : base(hitObject)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddRangeInternal(new Drawable[]
            {
                clipContainer = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Children = new Drawable[]
                    {
                        bodyPiece = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.HoldNoteBody), _ => new DefaultBodyPiece
                        {
                            RelativeSizeAxes = Axes.Both,
                        })
                        {
                            RelativeSizeAxes = Axes.X
                        },
                        tailContainer = new Container<DrawableHoldNoteTail>
                        {
                            RelativeSizeAxes = Axes.X
                        },
                    }
                },
                headContainer = new Container<DrawableHoldNoteHead> { RelativeSizeAxes = Axes.Both },
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            isHolding.BindValueChanged(updateSlidingSample, true);
        }

        protected override void OnApply()
        {
            base.OnApply();

            sizingRatio = 1;
            clipContainer.Masking = false;
            invalidateLayout();
        }

        protected override void AddNestedHitObject(DrawableHitObject hitObject)
        {
            base.AddNestedHitObject(hitObject);

            switch (hitObject)
            {
                case DrawableHoldNoteHead head:
                    Head = head;
                    headContainer.Child = head;
                    break;

                case DrawableHoldNoteTail tail:
                    Tail = tail;
                    tailContainer.Child = tail;
                    break;

                case DrawableHoldNoteBody body:
                    Body = body;
                    AddInternal(body);
                    break;
            }
        }

        protected override void ClearNestedHitObjects()
        {
            base.ClearNestedHitObjects();
            headContainer.Clear(false);
            tailContainer.Clear(false);
            Head = null;
            Tail = null;

            if (Body != null)
            {
                RemoveInternal(Body, false);
                Body = null;
            }
        }

        protected override DrawableHitObject CreateNestedHitObject(HitObject hitObject)
        {
            switch (hitObject)
            {
                case TailNote tail:
                    return new DrawableHoldNoteTail(tail);

                case HeadNote head:
                    return new DrawableHoldNoteHead(head);

                case HoldNoteBody body:
                    return new DrawableHoldNoteBody(body);
            }

            return base.CreateNestedHitObject(hitObject);
        }

        protected override void OnDirectionChanged(ValueChangedEvent<ScrollingDirection> e)
        {
            base.OnDirectionChanged(e);

            if (e.NewValue == ScrollingDirection.Up)
            {
                clipContainer.Anchor = clipContainer.Origin = Anchor.BottomLeft;
                bodyPiece.Anchor = bodyPiece.Origin = Anchor.BottomLeft;
                tailContainer.Anchor = tailContainer.Origin = Anchor.BottomLeft;
                headContainer.Anchor = headContainer.Origin = Anchor.TopLeft;
            }
            else
            {
                clipContainer.Anchor = clipContainer.Origin = Anchor.TopLeft;
                bodyPiece.Anchor = bodyPiece.Origin = Anchor.TopLeft;
                tailContainer.Anchor = tailContainer.Origin = Anchor.TopLeft;
                headContainer.Anchor = headContainer.Origin = Anchor.BottomLeft;
            }

            invalidateLayout();
        }

        private void invalidateLayout() => lastLayoutDrawHeight = float.NaN;

        public override void PlaySamples()
        {
            // Samples are played by the head/tail notes.
        }

        public override void OnKilled()
        {
            base.OnKilled();

            // The column light and looping samples must stop even when a held note leaves the playfield.
            isHolding.Value = false;
            missingStartTime.Value = null;
            (bodyPiece.Drawable as IHoldNoteBody)?.Recycle();
        }

        protected override void Update()
        {
            base.Update();

            if (missingStartTime.Value > Time.Current)
                missingStartTime.Value = null;

            if (Head.Judged && !Head.IsHit)
                missingStartTime.Value ??= Head.Result.TimeAbsolute;
            if (Body.HasHoldBreak)
                missingStartTime.Value ??= Body.Result.TimeAbsolute;
            if (Tail.Judged && !Tail.IsHit)
                missingStartTime.Value ??= Tail.Result.TimeAbsolute;

            isHolding.Value = Result.IsHolding(Time.Current);

            var direction = Direction.Value;
            float drawHeight = DrawHeight;

            if (Time.Current >= HitObject.StartTime)
            {
                // As the note is being held, shrink the clip region and advance the head along the hold note.
                // As per stable, this should not apply for early hits, waiting until the object starts to touch the
                // judgement area first.
                if (Head.IsHit && !Result.DroppedHoldAfter(HitObject.StartTime) && drawHeight > 0)
                {
                    // How far past the hit target this hold note is.
                    float yOffset = direction == ScrollingDirection.Up ? -Y : Y;
                    sizingRatio = 1 - yOffset / drawHeight;
                }
            }
            else
                sizingRatio = 1;

            float headHeight = Head.Height;
            float tailHeight = Tail.Height;

            if (drawHeight != lastLayoutDrawHeight
                || headHeight != lastLayoutHeadHeight
                || tailHeight != lastLayoutTailHeight
                || sizingRatio != lastLayoutSizingRatio)
            {
                lastLayoutDrawHeight = drawHeight;
                lastLayoutHeadHeight = headHeight;
                lastLayoutTailHeight = tailHeight;
                lastLayoutSizingRatio = sizingRatio;

                int sign = direction == ScrollingDirection.Up ? 1 : -1;

                // Clip body and tail from half-way under the head down to the outer edge of the tail.
                clipContainer.Y = sign * tailHeight;
                clipContainer.Height = Math.Max(0, sizingRatio * drawHeight + tailHeight - headHeight / 2);
                clipContainer.Masking = sizingRatio < 1 || drawHeight < headHeight / 2;

                // Position and resize the body to lie half-way under the head and the tail notes.
                // Anchored to the tail-facing edge of clipContainer so shrinking clipContainer clips from the head end.
                bodyPiece.Y = -sign * tailHeight / 2;
                bodyPiece.Height = Math.Max(0, drawHeight - headHeight / 2 + tailHeight / 2);

                // Restore the hold note's [0, drawHeight] space for the nested tail note.
                tailContainer.Y = -sign * tailHeight;
                tailContainer.Height = drawHeight;

                headContainer.Y = sign * drawHeight * (1 - sizingRatio);
            }
        }

        protected override JudgementResult CreateResult(Judgement judgement) => new HoldNoteJudgementResult(HitObject, judgement);

        public new HoldNoteJudgementResult Result => (HoldNoteJudgementResult)base.Result;

        protected override void CheckForResult(bool userTriggered, double timeOffset)
        {
            if (Tail.AllJudged)
            {
                if (Tail.IsHit)
                    ApplyMaxResult();
                else
                    MissForcefully();

                // Make sure that the hold note is fully judged by giving the body a judgement.
                if (!Body.AllJudged)
                    Body.TriggerResult(Tail.IsHit);

                // Important that this is always called when a result is applied.
                Result.ReportHoldState(Time.Current, false);
            }
        }

        public override void MissForcefully()
        {
            base.MissForcefully();

            // Important that this is always called when a result is applied.
            Result.ReportHoldState(Time.Current, false);
        }

        public bool OnPressed(KeyBindingPressEvent<ManiaAction> e)
        {
            if (AllJudged)
                return false;

            if (e.Action != Action.Value)
                return false;

            // do not run any of this logic when rewinding, as it inverts order of presses/releases.
            if ((Clock as IGameplayClock)?.IsRewinding == true)
                return false;

            if (CheckHittable?.Invoke(this, Time.Current) == false)
                return false;

            // The tail has a lenience applied to it which is factored into the miss window (i.e. the miss judgement will be delayed).
            // But the hold cannot ever be started within the late-lenience window, so we should skip trying to begin the hold during that time.
            // Note: Unlike below, we use the tail's start time to determine the time offset.
            if (Time.Current > Tail.HitObject.StartTime && !Tail.HitObject.HitWindows.CanBeHit(Time.Current - Tail.HitObject.StartTime))
                return false;

            beginHoldAt(Time.Current - Head.HitObject.StartTime);

            return Head.UpdateResult();
        }

        private void beginHoldAt(double timeOffset)
        {
            if (timeOffset < -Head.HitObject.HitWindows.WindowFor(HitResult.Miss))
                return;

            Result.ReportHoldState(Time.Current, true);
        }

        public void OnReleased(KeyBindingReleaseEvent<ManiaAction> e)
        {
            if (AllJudged)
                return;

            if (e.Action != Action.Value)
                return;

            // do not run any of this logic when rewinding, as it inverts order of presses/releases.
            if ((Clock as IGameplayClock)?.IsRewinding == true)
                return;

            // When our action is released and we are in the middle of a hold, there's a chance that
            // the user has released too early (before the tail).
            //
            // In such a case, we want to record this against the DrawableHoldNoteBody.
            // A press and release can both arrive before Update refreshes the bindable.
            if (Result.IsHolding(Time.Current))
            {
                Tail.UpdateResult();
                Body.TriggerResult(Tail.IsHit);

                Result.ReportHoldState(Time.Current, false);
                isHolding.Value = false;
            }
        }

        protected override void LoadSamples()
        {
            // Note: base.LoadSamples() isn't called since the slider plays the tail's hitsounds for the time being.
            if (!HitObject.PlaySlidingSamples)
                return;

            if (slidingSample == null)
            {
                AddInternal(slidingSample = new PausableSkinnableSound
                {
                    Looping = true,
                    MinimumSampleVolume = MINIMUM_SAMPLE_VOLUME,
                });
            }

            slidingSample.Samples = HitObject.CreateSlidingSamples().Cast<ISampleInfo>().ToArray();
        }

        public override void StopAllSamples()
        {
            base.StopAllSamples();
            slidingSample?.Stop();
        }

        private void updateSlidingSample(ValueChangedEvent<bool> tracking)
        {
            if (tracking.NewValue && HitObject.PlaySlidingSamples)
                slidingSample?.Play();
            else
                slidingSample?.Stop();
        }

        protected override void OnFree()
        {
            isHolding.Value = false;
            missingStartTime.Value = null;
            slidingSample?.ClearSamples();
            base.OnFree();
        }
    }
}
