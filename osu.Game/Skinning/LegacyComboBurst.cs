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
    /// TumThai: osu!stable-style combo burst sprites sliding in from screen edges at combo milestones.
    /// </summary>
    public partial class LegacyComboBurst : SkinReloadableDrawable
    {
        private readonly List<Texture> frames = new List<Texture>();
        private readonly List<int> customSoundMilestones = new List<int>();

        private readonly IBindable<int> combo = new BindableInt();

        private ISample? defaultSample;
        private bool comboBurstRandom;
        private int nextFrameIndex;
        private int burstSampleNumber;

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
            customSoundMilestones.Clear();
            ClearInternal();
            nextFrameIndex = 0;
            burstSampleNumber = 0;

            comboBurstRandom = skin.GetConfig<SkinConfiguration.LegacySetting, bool>(SkinConfiguration.LegacySetting.ComboBurstRandom)?.Value == true;

            string? customSoundsRaw = skin.GetConfig<SkinConfiguration.LegacySetting, string>(SkinConfiguration.LegacySetting.CustomComboBurstSounds)?.Value;
            if (!string.IsNullOrWhiteSpace(customSoundsRaw))
            {
                foreach (string part in customSoundsRaw.Split(','))
                {
                    if (int.TryParse(part.Trim(), out int milestone) && milestone > 0)
                        customSoundMilestones.Add(milestone);
                }
            }

            defaultSample = skin.GetSample(new SampleInfo(@"Gameplay/comboburst"));

            string? rulesetPrefix = ruleset.Value.ShortName switch
            {
                @"mania" => @"comboburst-mania",
                @"fruits" => @"comboburst-fruits",
                _ => null,
            };

            bool provided = rulesetPrefix != null && tryLoadFrames(skin, rulesetPrefix);
            if (!provided)
                tryLoadFrames(skin, @"comboburst");
        }

        private bool tryLoadFrames(ISkinSource skin, string prefix)
        {
            var numberedZero = skin.GetTexture($"{prefix}-0");
            if (numberedZero != null)
            {
                Texture? tex = numberedZero;
                int index = 0;

                while (tex != null)
                {
                    if (!isBlankTexture(tex))
                        frames.Add(tex);

                    index++;
                    tex = skin.GetTexture($"{prefix}-{index}");
                }

                return true;
            }

            var unnumbered = skin.GetTexture(prefix);
            if (unnumbered != null)
            {
                if (!isBlankTexture(unnumbered))
                    frames.Add(unnumbered);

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
                burstSampleNumber = 0;
                return;
            }

            if (change.NewValue <= change.OldValue)
                return;

            FlushPendingSkinChanges();

            int value = change.NewValue;
            bool isStandardMilestone = value == 30 || value == 60 || (value >= 100 && value % 50 == 0);

            if (samplePlaybackDisabler?.SamplePlaybackDisabled.Value != true)
            {
                if (customSoundMilestones.Count > 0)
                {
                    int idx = customSoundMilestones.IndexOf(value);
                    if (idx >= 0)
                        (CurrentSkin.GetSample(new SampleInfo($"Gameplay/comboburst-{idx}")) ?? defaultSample)?.Play();
                }
                else if (isStandardMilestone)
                {
                    ISample? sample = CurrentSkin.GetSample(new SampleInfo($"Gameplay/comboburst-{burstSampleNumber}"));
                    if (sample != null)
                    {
                        burstSampleNumber++;
                        sample.Play();
                    }
                    else if (burstSampleNumber > 0)
                    {
                        (CurrentSkin.GetSample(new SampleInfo(@"Gameplay/comboburst-0")) ?? defaultSample)?.Play();
                        burstSampleNumber = 1;
                    }
                    else
                    {
                        defaultSample?.Play();
                    }
                }
            }

            if (!isStandardMilestone || frames.Count == 0)
                return;

            int index;
            if (comboBurstRandom)
                index = RNG.Next(0, frames.Count);
            else
            {
                index = nextFrameIndex % frames.Count;
                nextFrameIndex = (nextFrameIndex + 1) % frames.Count;
            }

            var texture = frames[index];
            bool rightSide = RNG.NextDouble() > 0.5;

            var sprite = new Sprite
            {
                Texture = texture,
                Anchor = rightSide ? Anchor.BottomRight : Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Scale = rightSide ? new Vector2(-1, 1) : Vector2.One,
                X = rightSide ? texture.DisplayWidth : -texture.DisplayWidth,
                Alpha = 1,
            };

            AddInternal(sprite);

            sprite.MoveToX(0, 700, Easing.Out);
            sprite.Delay(200).FadeOut(1000, Easing.In).Expire();
        }
    }
}
