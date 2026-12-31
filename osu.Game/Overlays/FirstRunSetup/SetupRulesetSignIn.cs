// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Input.Bindings;
using osu.Game.Overlays.Login;
using osu.Game.Overlays.Settings;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>The standard sign-in form without opening the global overlay, which dismisses setup.</summary>
    internal partial class SetupRulesetSignIn : InputBlockingContainer, IKeyBindingHandler<GlobalAction>
    {
        private readonly Action close;

        public SetupRulesetSignIn(Action close)
        {
            this.close = close;
            RelativeSizeAxes = Axes.Both;
            Children = new Drawable[]
            {
                new OsuClickableContainer
                {
                    Name = "close-ruleset-login",
                    Size = new Vector2(180, 42),
                    Action = close,
                    Children = new Drawable[]
                    {
                        new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft,
                            Size = new Vector2(16), Icon = FontAwesome.Solid.ArrowLeft,
                            Colour = SetupPalette.Peach,
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft, X = 26,
                            Text = "Back to rulesets",
                            Font = OsuFont.GetFont(size: 18, weight: FontWeight.SemiBold),
                            Colour = SetupPalette.Peach,
                        },
                    },
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = 48 },
                    Child = new OsuScrollContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = new OsuContextMenuContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Masking = true,
                            CornerRadius = 12,
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Surface },
                                new LoginPanel
                                {
                                    Padding = new MarginPadding { Vertical = SettingsSection.ITEM_SPACING },
                                    RequestHide = close,
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void Update()
        {
            base.Update();
            Padding = new MarginPadding
            {
                Horizontal = Math.Max(12, (DrawWidth - 410) / 2),
                Vertical = Math.Max(8, (DrawHeight - 440) / 2),
            };
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Action == GlobalAction.Back && !e.Repeat)
                close();

            // Enter belongs to the login fields while this panel is open.
            return e.Action is GlobalAction.Back or GlobalAction.Select;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }
    }
}
