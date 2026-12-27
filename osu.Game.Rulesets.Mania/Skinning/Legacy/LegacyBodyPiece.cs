// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Testing;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Mania.Skinning.Default;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.Mania.Skinning.Legacy
{
    public partial class LegacyBodyPiece : LegacyManiaColumnElement, IHoldNoteBody
    {
        private DrawableHoldNote holdNote = null!;

        private readonly IBindable<ScrollingDirection> direction = new Bindable<ScrollingDirection>();
        private readonly IBindable<bool> isHitting = new Bindable<bool>();
        private readonly IBindable<double?> missingStartTime = new Bindable<double?>();

        private Drawable? bodySprite;
        private const float legacy_body_height = 32800;
        private Sprite? scaledBodySprite;
        private LegacyManiaSkinConfiguration.LegacyNoteBodyStyle? bodyStyle;
        private bool holdingLight;

        public LegacyBodyPiece()
        {
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(ISkinSource skin, IScrollingInfo scrollingInfo, DrawableHitObject drawableObject)
        {
            holdNote = (DrawableHoldNote)drawableObject;

            string imageName = GetColumnSkinConfig<string>(skin, LegacyManiaSkinConfigurationLookups.HoldNoteBodyImage)?.Value
                               ?? $"mania-note{FallbackColumnIndex}L";

            bodyStyle = skin.GetConfig<ManiaSkinConfigurationLookup, LegacyManiaSkinConfiguration.LegacyNoteBodyStyle>(new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.NoteBodyStyle))?.Value;

            direction.BindTo(scrollingInfo.Direction);
            isHitting.BindTo(holdNote.IsHolding);
            missingStartTime.BindTo(holdNote.MissingStartTime);

            // Load the light's textures now rather than on the first press.
            Column.LoadLegacyHoldLight();

            var textures = skin.GetTextures(imageName, WrapMode.ClampToEdge, WrapMode.ClampToEdge, true, "-", null, out _);
            if (textures.Length == 0)
                return;

            // A skinnable animation would seek to the hit object's start time on load and reuse.
            // The hold body starts playing only when the player holds the note.
            if (textures.Length > 1)
            {
                var animation = new TextureAnimation { DefaultFrameLength = 30, IsPlaying = false };
                animation.AddFrames(textures);
                bodySprite = animation;
            }
            else
                bodySprite = new Sprite { Texture = textures[0] };

            bodySprite.Origin = Anchor.TopCentre;
            bodySprite.RelativeSizeAxes = Axes.Both;
            bodySprite.Size = Vector2.One;
            InternalChild = bodySprite;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (bodyStyle != LegacyManiaSkinConfiguration.LegacyNoteBodyStyle.Stretch && bodySprite != null)
            {
                scaledBodySprite = bodySprite as Sprite ?? bodySprite.ChildrenOfType<Sprite>().Single();
                scaledBodySprite.TextureRelativeSizeAxes = Axes.X;
                scaledBodySprite.TextureRectangle = new RectangleF(0, 0, 1, legacy_body_height);
            }

            direction.BindValueChanged(onDirectionChanged, true);
            isHitting.BindValueChanged(onIsHittingChanged, true);
            missingStartTime.BindValueChanged(onMissingStartTimeChanged, true);

            holdNote.ApplyCustomUpdateState += onApplyCustomUpdateState;
        }

        public void Recycle() => setHolding(false);

        private void onIsHittingChanged(ValueChangedEvent<bool> hitting) => setHolding(hitting.NewValue);

        private void setHolding(bool holding)
        {
            if (holdingLight == holding)
                return;

            if (bodySprite is TextureAnimation animation)
            {
                animation.IsPlaying = holding;

                if (!holding)
                    animation.GotoFrame(0);
            }

            holdingLight = holding;
            Column.SetLegacyHoldLight(this, holding);
        }

        private void onDirectionChanged(ValueChangedEvent<ScrollingDirection> direction)
        {
            if (bodySprite == null)
                return;

            bool up = direction.NewValue == ScrollingDirection.Up;
            bodySprite.Anchor = up ? Anchor.BottomCentre : Anchor.TopCentre;
            bodySprite.Scale = up ? new Vector2(1, -1) : Vector2.One;
        }

        private void onMissingStartTimeChanged(ValueChangedEvent<double?> startTime)
            => applyMissingDim();

        private void onApplyCustomUpdateState(DrawableHitObject obj, ArmedState state)
            => applyMissingDim();

        private void applyMissingDim()
        {
            if (missingStartTime.Value == null)
                return;

            using (BeginAbsoluteSequence(missingStartTime.Value.Value))
                this.FadeColour(Colour4.DarkGray, 60);
        }

        protected override void Update()
        {
            base.Update();

            if (scaledBodySprite == null)
                return;

            // A body taller than the legacy texture height should display the entire texture once.
            float height = MathF.Max(legacy_body_height, scaledBodySprite.DrawHeight);
            if (height != scaledBodySprite.TextureRectangle.Height)
                scaledBodySprite.TextureRectangle = new RectangleF(0, 0, 1, height);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (holdNote.IsNotNull())
                holdNote.ApplyCustomUpdateState -= onApplyCustomUpdateState;

            if (holdingLight && Column.IsNotNull())
            {
                holdingLight = false;
                Column.ReleaseLegacyHoldLightFromDispose(this);
            }
        }
    }
}
