// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play;
using osuTK;

namespace osu.Game.Skinning
{
    /// <summary>
    /// TumThai: osu!stable-style combo burst sprites sliding in from alternating edges at combo milestones.
    /// </summary>
    public partial class LegacyComboBurst : SkinReloadableDrawable
    {
        private readonly List<(Texture Texture, ISample? Sample)> frames = new List<(Texture, ISample?)>();

        private readonly IBindable<int> combo = new BindableInt();

        private bool comboBurstRandom;
        private int nextFrameIndex;
        private bool nextRightSide;

        [Resolved]
        private ScoreProcessor scoreProcessor { get; set; } = null!;

        [Resolved]
        private IGameplayClock gameplayClock { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private ISamplePlaybackDisabler? samplePlaybackDisabler { get; set; }

        public new bool Masking
        {
            get => base.Masking;
            set => base.Masking = value;
        }

        public LegacyComboBurst()
        {
            RelativeSizeAxes = Axes.Both;
            Masking = true;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            combo.BindTo(scoreProcessor.Combo);
            combo.BindValueChanged(onComboChanged);
        }

        protected override void SkinChanged(ISkinSource skin)
        {
            base.SkinChanged(skin);

            frames.Clear();
            ClearInternal();
            nextFrameIndex = 0;

            comboBurstRandom = skin.GetConfig<string, bool>(@"ComboBurstRandom")?.Value == true;
            bool customSounds = skin.GetConfig<string, bool>(@"CustomComboBurstSounds")?.Value == true;

            ISample? defaultSample = skin.GetSample(new SampleInfo(@"Gameplay/comboburst"));

            string? rulesetPrefix = ruleset.Value.ShortName switch
            {
                @"mania" => @"comboburst-mania",
                @"fruits" => @"comboburst-fruits",
                _ => null,
            };

            bool provided = rulesetPrefix != null && tryLoadFrames(skin, rulesetPrefix, customSounds, defaultSample);
            if (!provided)
                tryLoadFrames(skin, @"comboburst", customSounds, defaultSample);
        }

        private bool tryLoadFrames(ISkinSource skin, string prefix, bool customSounds, ISample? defaultSample)
        {
            var numberedZero = skin.GetTexture($"{prefix}-0");
            if (numberedZero != null)
            {
                Texture? tex = numberedZero;
                int index = 0;

                while (tex != null)
                {
                    if (!isBlankTexture(tex))
                    {
                        ISample? sample = customSounds
                            ? (skin.GetSample(new SampleInfo($"Gameplay/comboburst-{index}")) ?? defaultSample)
                            : defaultSample;

                        frames.Add((tex, sample));
                    }

                    index++;
                    tex = skin.GetTexture($"{prefix}-{index}");
                }

                return true;
            }

            var unnumbered = skin.GetTexture(prefix);
            if (unnumbered != null)
            {
                if (!isBlankTexture(unnumbered))
                {
                    ISample? sample = customSounds
                        ? (skin.GetSample(new SampleInfo(@"Gameplay/comboburst-0")) ?? defaultSample)
                        : defaultSample;

                    frames.Add((unnumbered, sample));
                }

                return true;
            }

            return false;
        }

        private static bool isBlankTexture(Texture texture) => texture.Width <= 1 && texture.Height <= 1;

        private void onComboChanged(ValueChangedEvent<int> change)
        {
            if (gameplayClock.IsRewinding || change.NewValue == 0)
            {
                nextFrameIndex = 0;
                nextRightSide = false;
                return;
            }

            if (change.NewValue <= change.OldValue)
                return;

            int value = change.NewValue;
            if (value != 30 && value != 60 && (value < 100 || value % 50 != 0))
                return;

            FlushPendingSkinChanges();

            if (frames.Count == 0)
                return;

            int index;
            if (comboBurstRandom)
                index = RNG.Next(0, frames.Count);
            else
            {
                index = nextFrameIndex % frames.Count;
                nextFrameIndex = (nextFrameIndex + 1) % frames.Count;
            }

            var (texture, sample) = frames[index];

            bool rightSide = nextRightSide;
            nextRightSide = !nextRightSide;

            var sprite = new Sprite
            {
                Texture = texture,
                Anchor = rightSide ? Anchor.BottomRight : Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Scale = rightSide ? new Vector2(-1, 1) : Vector2.One,
                Alpha = 1,
            };

            sprite.X = rightSide ? sprite.DrawWidth : -sprite.DrawWidth;

            AddInternal(sprite);

            sprite.MoveToX(0, 700, Easing.OutQuint)
                  .Then()
                  .FadeOut(400)
                  .Expire();

            if (samplePlaybackDisabler?.SamplePlaybackDisabled.Value != true)
                sample?.Play();
        }
    }
}
