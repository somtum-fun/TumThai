// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Audio;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osu.Game.Users.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Users
{
    /// <summary>
    /// TumThai!Next: osu!stable user profile box (<c>User.cs</c> top-left / song select footer panel).
    /// </summary>
    public partial class StableUserPanel : OsuClickableContainer
    {
        public static readonly Vector2 DEFAULT_SIZE = new Vector2(330f, 86f);

        private readonly bool opaqueBackground;

        private Box hoverLayer = null!;
        private Box userBgFallbackBox = null!;
        private Sprite userBgSprite = null!;
        private Sprite borderSprite = null!;
        private UpdateableAvatar avatar = null!;
        private OsuSpriteText usernameText = null!;
        private OsuSpriteText line1Text = null!;
        private OsuSpriteText line2Text = null!;
        private OsuSpriteText levelText = null!;
        private OsuSpriteText rankText = null!;
        private Sprite modeSprite = null!;
        private Box levelBarBgFallbackBox = null!;
        private Sprite levelBarBgSprite = null!;
        private Box levelBarFillFallbackBox = null!;
        private Sprite levelBarFillSprite = null!;
        private Container levelBarFill = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private LocalUserStatisticsProvider? statisticsProvider { get; set; }

        [Resolved(canBeNull: true)]
        private LeaderboardManager? leaderboardManager { get; set; }

        private readonly IBindable<LeaderboardVariant> activeVariant = new Bindable<LeaderboardVariant>();

        [Resolved(canBeNull: true)]
        private UserProfileOverlay? userProfile { get; set; }

        [Resolved(canBeNull: true)]
        private LoginOverlay? loginOverlay { get; set; }

        private IBindable<APIUser> localUser = null!;
        private IBindable<APIState> apiState = null!;
        private IBindable<Skin> currentSkin = null!;

        private const float level_bar_max_width = 180f;

        public StableUserPanel(bool opaqueBackground = false)
        {
            this.opaqueBackground = opaqueBackground;
            Size = DEFAULT_SIZE;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Masking = true;

            // osu!stable's own player panel (User.cs): user-bg in (1, 1, 1) at 200/255 and user-border in black.
            Color4 stableBg = new Color4(1, 1, 1, (byte)(opaqueBackground ? 255 : 200));

            Children = new Drawable[]
            {
                userBgFallbackBox = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = stableBg,
                },
                userBgSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Size = Vector2.One,
                    Colour = stableBg,
                    Alpha = 0,
                },
                hoverLayer = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4Extensions.FromHex("292929"),
                    Blending = BlendingParameters.Additive,
                    Alpha = 0f,
                },
                borderSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Size = Vector2.One,
                    Colour = Color4.Black,
                    Alpha = 0,
                },
                new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(68f),
                    Margin = new MarginPadding { Left = 4f },
                    Masking = true,
                    CornerRadius = 2f,
                    Child = avatar = new UpdateableAvatar(isInteractive: false)
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                },
                modeSprite = new Sprite
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-12f, 4f),
                    Scale = new Vector2(0.85f),
                    Colour = Color4.White.Opacity(0.28f),
                },
                rankText = new OsuSpriteText
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Position = new Vector2(-8f, 0f),
                    Font = OsuFont.GetFont(size: 40, weight: FontWeight.Light),
                    Colour = Color4.White.Opacity(0.39f),
                },
                usernameText = new OsuSpriteText
                {
                    Position = new Vector2(78f, 3f),
                    Font = OsuFont.GetFont(size: 20, weight: FontWeight.SemiBold),
                    Colour = Color4.White,
                    Shadow = true,
                },
                line1Text = new OsuSpriteText
                {
                    Position = new Vector2(78f, 24f),
                    Font = OsuFont.GetFont(size: 14),
                    Colour = Color4.White,
                    Shadow = true,
                },
                line2Text = new OsuSpriteText
                {
                    Position = new Vector2(78f, 39f),
                    Font = OsuFont.GetFont(size: 14),
                    Colour = Color4.White,
                    Shadow = true,
                },
                levelText = new OsuSpriteText
                {
                    Position = new Vector2(78f, 54f),
                    Font = OsuFont.GetFont(size: 14),
                    Colour = Color4.White,
                    Shadow = true,
                },
                new Container
                {
                    Position = new Vector2(124f, 60f),
                    Size = new Vector2(level_bar_max_width, 10f),
                    Children = new Drawable[]
                    {
                        levelBarBgFallbackBox = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.White.Opacity(0.25f),
                        },
                        levelBarBgSprite = new Sprite
                        {
                            Size = new Vector2(level_bar_max_width, 10f),
                            Alpha = 0,
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.Y,
                            Width = 0f,
                            Masking = true,
                            Children = new Drawable[]
                            {
                                levelBarFillFallbackBox = new Box
                                {
                                    Size = new Vector2(level_bar_max_width, 10f),
                                    Colour = Color4Extensions.FromHex("FCB806"),
                                },
                                levelBarFillSprite = new Sprite
                                {
                                    Size = new Vector2(level_bar_max_width, 10f),
                                    Colour = new Color4(252, 184, 6, 255),
                                    Alpha = 0,
                                },
                            },
                        }.With(c => levelBarFill = c),
                    }
                }
            };

            updateSkin();

            Action = () =>
            {
                if (api.IsLoggedIn)
                    userProfile?.ShowUser(api.LocalUser.Value);
                else
                    loginOverlay?.Show();
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            localUser = api.LocalUser.GetBoundCopy();
            localUser.BindValueChanged(_ => Schedule(updateDisplay));

            apiState = api.State.GetBoundCopy();
            apiState.BindValueChanged(_ => Schedule(updateDisplay));

            currentSkin = skinManager.CurrentSkin.GetBoundCopy();
            currentSkin.BindValueChanged(_ =>
            {
                updateSkin();
                Schedule(updateDisplay);
            }, true);
            skinManager.SourceChanged += onSkinSourceChanged;

            ruleset.BindValueChanged(_ => Schedule(updateDisplay), true);

            if (leaderboardManager != null)
            {
                activeVariant.BindTo(leaderboardManager.ActiveVariant);
                activeVariant.BindValueChanged(_ => Schedule(updateDisplay));
            }

            if (statisticsProvider != null)
                statisticsProvider.StatisticsUpdated += onStatisticsUpdated;
        }

        private void onSkinSourceChanged() => Scheduler.AddOnce(refreshSkin);

        private void refreshSkin()
        {
            updateSkin();
            updateDisplay();
        }

        private void updateSkin()
        {
            var userBgTex = skinManager.GetClassicTexture(@"user-bg");
            userBgSprite.Texture = userBgTex;
            userBgSprite.Alpha = userBgTex != null ? 1 : 0;
            userBgFallbackBox.Alpha = userBgTex == null ? 1 : 0;

            var userBorderTex = skinManager.GetClassicTexture(@"user-border");
            borderSprite.Texture = userBorderTex;
            borderSprite.Alpha = userBorderTex != null ? 1 : 0;

            var levelBarBgTex = skinManager.GetClassicTexture(@"levelbar-bg");
            levelBarBgSprite.Texture = levelBarBgTex;
            levelBarBgSprite.Alpha = levelBarBgTex != null ? 1 : 0;
            levelBarBgFallbackBox.Alpha = levelBarBgTex == null ? 1 : 0;

            var levelBarTex = skinManager.GetClassicTexture(@"levelbar");
            levelBarFillSprite.Texture = levelBarTex;
            levelBarFillSprite.Alpha = levelBarTex != null ? 1 : 0;
            levelBarFillFallbackBox.Alpha = levelBarTex == null ? 1 : 0;
        }

        private void onStatisticsUpdated(UserStatisticsUpdate update) => Schedule(updateDisplay);

        private void updateDisplay()
        {
            var user = localUser.Value;
            avatar.User = user;

            string modeSpriteName = ruleset.Value.OnlineID switch
            {
                0 => @"mode-osu-small",
                1 => @"mode-taiko-small",
                2 => @"mode-fruits-small",
                3 => @"mode-mania-small",
                _ => @"mode-osu-small",
            };
            // osu!stable User.cs lines 693-700 uses SkinManager.LoadPermanent (internal default texture only, never user skin)
            var modeTex = skinManager.DefaultClassicSkin.GetTexture(modeSpriteName);
            modeSprite.Texture = modeTex;
            modeSprite.Size = modeTex?.DisplaySize ?? Vector2.Zero;

            if (!api.IsLoggedIn || user == null || user.Id <= 1)
            {
                usernameText.Text = user?.Username ?? "Guest";
                line1Text.Text = "Click to sign in";
                line2Text.Text = string.Empty;
                levelText.Text = string.Empty;
                rankText.Text = string.Empty;
                levelBarFill.Width = 0f;
                return;
            }

            usernameText.Text = user.Username;

            var effectiveRuleset = ruleset.Value.ApplyVariant(activeVariant.Value);
            var stats = statisticsProvider?.GetStatisticsFor(effectiveRuleset)
                        ?? (effectiveRuleset.Equals(ruleset.Value) ? user.Statistics : null);
            if (stats != null)
            {
                decimal pp = stats.PP ?? 0;
                line1Text.Text = $"Performance:{pp:#,0}pp";
                line2Text.Text = $"Accuracy:{stats.Accuracy:0.00}%";
                levelText.Text = $"Lv{stats.Level.Current}";

                float progress = Math.Clamp(stats.Level.Progress / 100f, 0f, 1f);
                levelBarFill.ResizeWidthTo(level_bar_max_width * progress, PotatoMode.UltraActive ? 0 : 300, Easing.OutQuint);

                if (stats.GlobalRank is int rank && rank > 0)
                {
                    rankText.Text = $"#{rank}";
                    // User.cs: the rank's colour by how high it is
                    rankText.Colour = rank switch
                    {
                        1 => new Color4(88, 171, 248, 120),
                        <= 10 => new Color4(244, 218, 73, 120),
                        <= 1000 => new Color4(255, 255, 255, 100),
                        <= 50000 => new Color4(255, 255, 255, 80),
                        <= 100000 => new Color4(255, 255, 255, 60),
                        <= 200000 => new Color4(255, 255, 255, 40),
                        _ => new Color4(255, 255, 255, 20),
                    };
                }
                else
                {
                    rankText.Text = string.Empty;
                }
            }
            else
            {
                line1Text.Text = "Performance:0pp";
                line2Text.Text = "Accuracy:0.00%";
                levelText.Text = "Lv1";
                rankText.Text = string.Empty;
                levelBarFill.Width = 0f;
            }
        }

        protected override bool OnHover(HoverEvent e)
        {
            hoverLayer.FadeTo(0.8f, PotatoMode.UltraActive ? 0 : 150, Easing.OutQuad);
            borderSprite.FadeColour(Color4.White, PotatoMode.UltraActive ? 0 : 300, Easing.OutQuad);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hoverLayer.FadeOut(PotatoMode.UltraActive ? 0 : 200, Easing.OutQuad);
            borderSprite.FadeColour(Color4.Black, PotatoMode.UltraActive ? 0 : 300, Easing.OutQuad);
            base.OnHoverLost(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (skinManager != null)
                skinManager.SourceChanged -= onSkinSourceChanged;

            base.Dispose(isDisposing);

            if (statisticsProvider != null)
                statisticsProvider.StatisticsUpdated -= onStatisticsUpdated;
        }
    }
}
