// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.Video;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>Only decode the selected, bundled clip when the player asks to watch it.</summary>
    internal partial class SetupRulesetPreview : OsuClickableContainer
    {
        [Resolved]
        private LargeTextureStore textures { get; set; } = null!;

        private readonly Sprite poster = new Sprite { RelativeSizeAxes = Axes.Both };
        private readonly Container playback = new Container { RelativeSizeAxes = Axes.Both };
        private readonly SpriteIcon icon = new SpriteIcon { Size = new Vector2(13), Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft };
        private readonly OsuSpriteText label = new OsuSpriteText { Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold) };
        private Video? current;

        internal string? SelectedSlug { get; private set; }
        internal bool IsPlaying => current != null;

        public SetupRulesetPreview()
        {
            Children = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = Colour4.Black },
                poster,
                playback,
                new Container
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Position = new Vector2(12, -12),
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 16,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Ink.Opacity(0.92f) },
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(8, 0),
                            Padding = new MarginPadding { Horizontal = 14, Vertical = 8 },
                            Children = new Drawable[] { icon, label },
                        },
                    },
                },
            };
            label.Anchor = label.Origin = Anchor.CentreLeft;
            icon.Colour = SetupPalette.Pink;
            Action = toggle;
        }

        internal void SelectRuleset(SetupRulesetInfo entry)
        {
            if (entry.Slug == SelectedSlug)
                return;

            StopPlayback();
            SelectedSlug = entry.Slug;
            poster.Texture = textures.Get($"FirstRun/Rulesets/{SelectedSlug}");
        }

        internal void StopPlayback()
        {
            current = null;
            playback.Clear();
            icon.Icon = FontAwesome.Solid.Play;
            label.Text = "Watch gameplay";
        }

        private void toggle()
        {
            if (IsPlaying)
            {
                StopPlayback();
                return;
            }

            var stream = typeof(SetupRulesetPreview).Assembly.GetManifestResourceStream($"osu.Game.Resources.Videos.FirstRun.{SelectedSlug}.mp4");
            if (stream == null)
            {
                label.Text = "Preview unavailable";
                return;
            }

            icon.Icon = FontAwesome.Solid.Stop;
            label.Text = "Loading…";
            current = new Video(stream) { RelativeSizeAxes = Axes.Both, Loop = true };
            LoadComponentAsync(current, loaded =>
            {
                // The user may already have stopped playback or picked another ruleset.
                if (current != loaded)
                {
                    loaded.Dispose();
                    return;
                }

                playback.Child = loaded;
                label.Text = "Stop";
            });
        }

        protected override void Update()
        {
            base.Update();
            if (current?.IsFaulted == true)
            {
                StopPlayback();
                label.Text = "Preview unavailable";
            }
        }
    }
}
