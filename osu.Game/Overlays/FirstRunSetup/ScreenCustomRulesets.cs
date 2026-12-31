// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osuTK;
using osuTK.Input;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>Browse gameplay before sign-in. Only the live server catalogue supplies installable files.</summary>
    public partial class ScreenCustomRulesets : WizardScreen
    {
        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private SomtumCustomRulesets? rulesets { get; set; }

        [Resolved(canBeNull: true)]
        private FirstRunSetupOverlay? setup { get; set; }

        [Resolved(canBeNull: true)]
        private AccountCreationOverlay? registration { get; set; }

        private readonly Bindable<Visibility> setupVisibility = new Bindable<Visibility>();
        private readonly IBindable<APIState> connection = new Bindable<APIState>();
        private readonly List<RulesetRow> rows = new List<RulesetRow>();
        private readonly Dictionary<string, double> downloads = new Dictionary<string, double>();
        private readonly HashSet<string> failures = new HashSet<string>();
        private string? statusMessage;

        private readonly Container signIn = new Container { RelativeSizeAxes = Axes.Both };
        private Container panel = null!;
        private Container body = null!;
        private OsuScrollContainer list = null!;
        private OsuScrollContainer details = null!;
        private Container media = null!;
        private SetupRulesetPreview preview = null!;
        private OsuSpriteText position = null!;
        private TruncatingSpriteText name = null!;
        private OsuTextFlowContainer description = null!;
        private OsuTextFlowContainer controls = null!;
        private OsuTextFlowContainer status = null!;
        private Box buttonBackground = null!;
        private Box progress = null!;
        private OsuSpriteText buttonText = null!;
        private int index;

        internal SetupRulesetInfo Selected => SetupRulesetCatalogue.All[index];
        internal OsuClickableContainer InstallButton { get; private set; } = null!;
        internal OsuClickableContainer SignInButton { get; private set; } = null!;

        protected override void CreateLayout()
        {
            var choices = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(6),
            };

            foreach (var entry in SetupRulesetCatalogue.All)
            {
                int i = rows.Count;
                var row = new RulesetRow(entry, i) { Action = () => select(i) };
                rows.Add(row);
                choices.Add(row);
            }

            InternalChildren = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Ink },
                panel = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = "Custom rulesets",
                            Font = OsuFont.GetFont(size: 30, weight: FontWeight.Bold),
                            Colour = SetupPalette.Paper,
                        },
                        position = new OsuSpriteText
                        {
                            Anchor = Anchor.TopRight, Origin = Anchor.TopRight, Y = 8,
                            Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                            Colour = SetupPalette.Peach,
                        },
                        body = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                list = new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ScrollbarOverlapsContent = false,
                                    Child = choices,
                                },
                                details = new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Anchor = Anchor.BottomRight, Origin = Anchor.BottomRight,
                                    ScrollbarOverlapsContent = false,
                                    Child = createDetails(),
                                },
                            },
                        },
                    },
                },
                signIn,
            };
        }

        private FillFlowContainer createDetails() => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(9),
            Children = new Drawable[]
            {
                media = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Child = new Container
                    {
                        Anchor = Anchor.Centre, Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                        FillMode = FillMode.Fit,
                        FillAspectRatio = 16f / 9,
                        Masking = true, CornerRadius = 12,
                        Child = preview = new SetupRulesetPreview { RelativeSizeAxes = Axes.Both },
                    },
                },
                new Container
                {
                    RelativeSizeAxes = Axes.X, Height = 48,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Right = 169 },
                            Child = name = new TruncatingSpriteText
                            {
                                RelativeSizeAxes = Axes.X,
                                Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft,
                                Font = OsuFont.GetFont(size: 29, weight: FontWeight.Bold),
                                Colour = SetupPalette.Paper,
                            },
                        },
                        SignInButton = new OsuClickableContainer
                        {
                            Name = "ruleset-sign-in",
                            Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight,
                            Size = new Vector2(159, 42), Masking = true, CornerRadius = 10,
                            Action = openSignIn,
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Peach },
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre, Origin = Anchor.Centre,
                                    Text = "Sign in", Colour = SetupPalette.Ink,
                                    Font = OsuFont.GetFont(size: 17, weight: FontWeight.Bold),
                                },
                            },
                        },
                        InstallButton = new OsuClickableContainer
                        {
                            Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight,
                            Size = new Vector2(159, 42), Masking = true, CornerRadius = 10,
                            Action = install,
                            Children = new Drawable[]
                            {
                                buttonBackground = new Box { RelativeSizeAxes = Axes.Both },
                                progress = new Box { RelativeSizeAxes = Axes.Both, Width = 0, Colour = SetupPalette.Peach.Opacity(0.25f) },
                                buttonText = new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre, Origin = Anchor.Centre,
                                    Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                                },
                            },
                        },
                    },
                },
                description = text(19, SetupPalette.Paper),
                controls = text(17, SetupPalette.Peach),
                status = text(16, SetupPalette.Mist),
            },
        };

        private static OsuTextFlowContainer text(float size, Colour4 colour) => new OsuTextFlowContainer(t => t.Font = OsuFont.GetFont(size: size))
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Colour = colour,
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();
            select(0);

            if (rulesets != null)
                rulesets.Refreshed += refresh;

            connection.BindTo(api.State);
            connection.BindValueChanged(_ => Schedule(() =>
            {
                if (connection.Value == APIState.Online)
                    closeSignIn();

                refresh();
            }));

            // Hiding setup to resume it later does not exit the current screen.
            if (setup != null)
                setupVisibility.BindTo(setup.State);
            setupVisibility.BindValueChanged(v =>
            {
                if (v.NewValue == Visibility.Hidden)
                {
                    preview.StopPlayback();
                    closeSignIn();
                }
                else
                    refresh();
            });
        }

        protected override void Update()
        {
            base.Update();
            bool narrow = DrawWidth < 600;
            bool small = narrow || DrawHeight < 520;
            position.Alpha = DrawWidth < 280 ? 0 : 1;
            panel.Padding = new MarginPadding { Horizontal = small ? 14 : 28, Vertical = small ? 12 : 24 };
            body.Padding = new MarginPadding { Top = small ? 42 : 54 };
            list.Size = narrow ? new Vector2(1, 0.27f) : new Vector2(0.3f, 1);
            details.Size = narrow ? new Vector2(1, 0.7f) : new Vector2(0.68f, 1);
            media.Height = Math.Min(media.DrawWidth * 9 / 16, Math.Max(143, details.DrawHeight - 174));
            if (InstallButton.Enabled.Value)
                buttonBackground.Colour = InstallButton.IsHovered ? SetupPalette.Paper : SetupPalette.Peach;
        }

        private void select(int i)
        {
            index = i;
            position.Text = $"{i + 1} / {rows.Count}";
            name.Text = Selected.Name;
            description.Text = Selected.Description;
            controls.Text = Selected.Controls;
            preview.SelectRuleset(Selected);
            details.ScrollToStart(false);
            refresh();
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (signIn.Count > 0 || e.Key is not (Key.Up or Key.Down))
                return base.OnKeyDown(e);

            int next = Math.Clamp(index + (e.Key == Key.Up ? -1 : 1), 0, rows.Count - 1);
            if (next != index)
            {
                select(next);
                list.ScrollIntoView(rows[next]);
            }

            return true;
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            preview.StopPlayback();
            closeSignIn();
            return base.OnExiting(e);
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            preview.StopPlayback();
            closeSignIn();
            base.OnSuspending(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (rulesets != null)
                rulesets.Refreshed -= refresh;

            base.Dispose(isDisposing);
        }

        // LoginForm calls AccountCreationOverlay on Register, so only offer it with that dependency.
        private bool canSignIn => registration != null && TumThaiClient.IsTomYumServer && api.State.Value != APIState.Online;

        private void openSignIn()
        {
            if (!canSignIn || signIn.Count > 0)
                return;

            preview.StopPlayback();
            panel.Hide();
            signIn.Child = new SetupRulesetSignIn(closeSignIn);
        }

        private void closeSignIn()
        {
            if (signIn.Count == 0)
                return;

            signIn.Clear();
            panel.Show();
        }

        private bool online => api.State.Value == APIState.Online && api.IsLoggedIn && TumThaiClient.IsTomYumServer;

        private APISomtumCustomRuleset? liveEntry(string slug) =>
            rulesets?.Available.FirstOrDefault(r => string.Equals(r.Slug, slug, StringComparison.OrdinalIgnoreCase));

        private void refresh()
        {
            foreach (var row in rows)
            {
                var live = online ? liveEntry(row.Name) : null;
                row.UpdateState(row.Name == Selected.Slug, live != null && rulesets?.StateOf(live) == CustomRulesetState.Installed);
            }

            SignInButton.Enabled.Value = canSignIn;
            SignInButton.Alpha = canSignIn ? 1 : 0;
            InstallButton.Alpha = canSignIn ? 0 : 1;
            progress.Width = 0;
            status.Colour = SetupPalette.Mist;
            if (downloads.TryGetValue(Selected.Slug, out double current))
            {
                showProgress(current);
                return;
            }

            if (!online || rulesets == null)
            {
                button("Install", TumThaiClient.IsTomYumServer
                    ? "Sign in to install, or come back later in Settings → General."
                    : "Switch to Somtum to install these rulesets.");
                return;
            }

            var entry = liveEntry(Selected.Slug);
            if (entry == null)
            {
                button("Refresh list", rulesets.Available.Count == 0
                    ? "Waiting for the server list. You can watch previews in the meantime."
                    : "This ruleset isn’t in the current server list. You can still watch the preview.", true);
                return;
            }

            if (rulesets.IsInstalling(entry))
            {
                button("Installing…", "You can keep browsing while it installs.");
                return;
            }

            var state = rulesets.StateOf(entry);
            switch (state)
            {
                case CustomRulesetState.NotInstalled:
                case CustomRulesetState.UpdateAvailable:
                    if (failures.Contains(Selected.Slug))
                    {
                        status.Colour = SetupPalette.Peach;
                        button("Try again", "Couldn’t install this ruleset. Check your connection or try again later.", true);
                        break;
                    }

                    bool update = state == CustomRulesetState.UpdateAvailable;
                    string size = entry.Size >= 1048576 ? $"{entry.Size / 1048576d:0.0} MB" : $"{Math.Ceiling(entry.Size / 1024d)} KB";
                    string label = update ? "Update" : "Install";
                    button(entry.Size > 0 ? $"{label} · {size}" : label,
                        update ? "Restart TumThai after updating to load this version." : "You can change your rulesets later in Settings → General.", true);
                    break;

                case CustomRulesetState.Installed:
                    button("Installed", "Select this ruleset at the top of the screen when you’re ready to play.");
                    break;

                case CustomRulesetState.RestartToLoad:
                case CustomRulesetState.RestartToUpdate:
                    button("Installed", "Restart TumThai to load this version.");
                    break;

                case CustomRulesetState.RestartToRemove:
                    button("Removing", "This ruleset will be removed on restart. Undo in Settings → General → Custom rulesets.");
                    break;

                default:
                    button("Unavailable", "This version couldn’t load. Check Settings → General → Custom rulesets.");
                    break;
            }
        }

        private void button(string label, string note, bool enabled = false)
        {
            InstallButton.Enabled.Value = enabled;
            buttonBackground.Colour = enabled ? SetupPalette.Peach : SetupPalette.Surface;
            buttonText.Colour = enabled ? SetupPalette.Ink : SetupPalette.Mist;
            buttonText.Text = label;
            if (statusMessage != note)
                status.Text = statusMessage = note;
        }

        private void showProgress(double fraction)
        {
            progress.Width = (float)fraction;
            button(fraction < 1 ? $"Installing {fraction:P0}" : "Checking file…", "You can keep browsing while it installs.");
        }

        private void install()
        {
            if (!online || rulesets == null || downloads.ContainsKey(Selected.Slug))
                return;

            var entry = liveEntry(Selected.Slug);
            if (entry == null)
            {
                rulesets.Refresh();
                return;
            }

            if (rulesets.IsInstalling(entry) || rulesets.StateOf(entry) is not (CustomRulesetState.NotInstalled or CustomRulesetState.UpdateAvailable))
                return;

            string slug = Selected.Slug;
            failures.Remove(slug);
            downloads[slug] = 0;
            refresh();

            var reporter = new Progress<double>(value => Schedule(() =>
            {
                if (!downloads.TryGetValue(slug, out double previous) || value <= previous)
                    return;

                downloads[slug] = value;
                if (Selected.Slug == slug)
                    showProgress(value);
            }));

            // The installer owns the download. Leaving setup must not cancel a requested install.
            Task.Run(() => rulesets.InstallAsync(entry, CancellationToken.None, reporter)).ContinueWith(task =>
            {
                if (task.IsFaulted)
                    Logger.Error(task.Exception, $"Couldn’t install {entry.Name} during setup.");

                if (!IsAlive)
                    return;

                Schedule(() =>
                {
                    downloads.Remove(slug);
                    if (!task.IsCompletedSuccessfully)
                        failures.Add(slug);

                    refresh();
                });
            });
        }

        private partial class RulesetRow : OsuClickableContainer
        {
            private readonly Box background;
            private readonly SpriteIcon marker;
            private bool selected;

            public RulesetRow(SetupRulesetInfo entry, int index)
            {
                Name = entry.Slug;
                RelativeSizeAxes = Axes.X;
                Height = 46;
                Masking = true;
                CornerRadius = 10;
                BorderColour = SetupPalette.Peach;
                Children = new Drawable[]
                {
                    background = new Box { RelativeSizeAxes = Axes.Both, Colour = SetupPalette.Surface },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft, X = 14,
                        Text = (index + 1).ToString("00"),
                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                        Colour = SetupPalette.Mist,
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Left = 43, Right = 32 },
                        Child = new TruncatingSpriteText
                        {
                            RelativeSizeAxes = Axes.X,
                            Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft,
                            Text = entry.Name, Colour = SetupPalette.Paper,
                            Font = OsuFont.GetFont(size: 18, weight: FontWeight.SemiBold),
                        },
                    },
                    marker = new SpriteIcon
                    {
                        Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight, X = -13,
                        Size = new Vector2(14),
                    },
                };
            }

            public void UpdateState(bool active, bool installed)
            {
                selected = active;
                BorderThickness = selected ? 2 : 0;
                marker.Alpha = installed || selected ? 1 : 0;
                marker.Icon = installed ? FontAwesome.Solid.Check : FontAwesome.Solid.ChevronRight;
                marker.Colour = installed ? SetupPalette.Lime : SetupPalette.Peach;
                updateColour();
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateColour();
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateColour();
                base.OnHoverLost(e);
            }

            private void updateColour() => background.FadeColour(selected || IsHovered ? SetupPalette.Hover : SetupPalette.Surface, 100, Easing.OutQuint);
        }
    }
}
