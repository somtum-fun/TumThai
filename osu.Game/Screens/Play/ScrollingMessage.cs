// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
// Optimisation concept credited to Morasooma (https://github.com/morasooma/mosu) / GooGuTeam.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;

namespace osu.Game.Screens.Play
{
    public partial class ScrollingMessage : CompositeDrawable
    {
        private const float scroll_speed = 0.05f;
        private const float snap_subpixels = 4f;

        private readonly Drawable messageContent;
        private float exactScrollX;

        public ScrollingMessage(Drawable messageContent)
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            InternalChild = this.messageContent = messageContent;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            messageContent.FadeInFromZero(2000, Easing.OutQuint);
            resetMessagePosition();
        }

        protected override void Update()
        {
            base.Update();

            if (exactScrollX + messageContent.DrawWidth > 0)
            {
                exactScrollX -= (float)Clock.ElapsedFrameTime * scroll_speed;

                // Snap applied X to quarter-pixel steps to preserve sub-pixel smoothness while avoiding
                // thousands of redundant glyph-subtree DrawInfo invalidations per second at uncapped update rates.
                float snappedX = MathF.Round(exactScrollX * snap_subpixels) / snap_subpixels;

                if (snappedX != messageContent.X)
                    messageContent.X = snappedX;
            }
            else
                resetMessagePosition();
        }

        private void resetMessagePosition()
        {
            exactScrollX = DrawWidth + 10;
            messageContent.X = MathF.Round(exactScrollX * snap_subpixels) / snap_subpixels;
        }
    }
}
