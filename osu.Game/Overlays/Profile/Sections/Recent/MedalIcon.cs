// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Online;
using osu.Game.Online.API;

namespace osu.Game.Overlays.Profile.Sections.Recent
{
    [LongRunningLoad]
    public partial class MedalIcon : Container
    {
        private readonly string slug;
        private readonly Sprite sprite;

        [Resolved(canBeNull: true)]
        private IAPIProvider? api { get; set; }

        public MedalIcon(string slug)
        {
            this.slug = slug;

            Child = sprite = new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            };
        }

        [BackgroundDependencyLoader]
        private void load(LargeTextureStore textures)
        {
            string primaryUrl = SomtumEndpointConfiguration.ResolveMedalImageUrl(api?.Endpoints.APIUrl, slug);
            var texture = textures.Get(primaryUrl);

            if (texture == null)
            {
                string fallbackUrl = SomtumEndpointConfiguration.OfficialMedalImageUrl(slug);
                if (!string.Equals(primaryUrl, fallbackUrl, StringComparison.OrdinalIgnoreCase))
                    texture = textures.Get(fallbackUrl);
            }

            sprite.Texture = texture;
        }
    }
}
