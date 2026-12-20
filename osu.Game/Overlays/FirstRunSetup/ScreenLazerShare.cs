// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Database.LazerShare;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// TumThai: share beatmaps and skins from osu!lazer or a lazer-based fork with TumThai (shown only when one is on this computer).
    /// </summary>
    [LocalisableDescription(typeof(FirstRunSetupOverlayStrings), nameof(FirstRunSetupOverlayStrings.LazerShare))]
    public partial class ScreenLazerShare : WizardScreen
    {
        [Resolved]
        private LazerShareRunner runner { get; set; } = null!;

        private readonly CancellationTokenSource inspectCancellation = new CancellationTokenSource();

        private OsuTextFlowContainer description = null!;
        private ChoiceCard yes = null!;
        private ChoiceCard no = null!;

        private LazerInstall? install;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            install = runner.FindInstall();
            string clientName = install?.DisplayName ?? @"osu!lazer";

            Content.Children = new Drawable[]
            {
                description = new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Text = $"Looking at {clientName}'s library...",
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    ColumnDimensions = new[] { new Dimension(), new Dimension(GridSizeMode.Absolute, 10), new Dimension() },
                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            yes = new ChoiceCard("Yes, share them", $"TumThai uses {clientName}'s beatmaps and skins too. {clientName} stays as it is.", null, share),
                            Empty(),
                            no = new ChoiceCard("No", "Keep TumThai's library separate. You can share later in Settings → Maintenance.", null, () =>
                            {
                                yes.Selected = false;
                                no.Selected = true;
                            }),
                        },
                    },
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = "Keep in sync",
                    HintText = $"Bring over what's new in {clientName} every time TumThai starts.",
                    Current = config.GetBindable<bool>(OsuSetting.LazerShareKeepInSync),
                }),
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE * 0.8f))
                {
                    Text = "Only beatmaps, skins and collections are shared, one way (osu!lazer or fork → TumThai). Scores, settings and logins aren't. Nothing is written to the other client's folder. Ranked status comes from somtum.fun.",
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Alpha = 0.7f,
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (install == null)
            {
                description.Text = "No osu!lazer or lazer-based client was found on this computer.";
                return;
            }

            var found = install;

            runner.Inspect(found, inspectCancellation.Token).ContinueWith(t => Schedule(() =>
            {
                if (t.IsFaulted)
                {
                    description.Text = t.Exception?.InnerException is LazerShareException e
                        ? e.Message
                        : $"{found.DisplayName}'s library couldn't be read right now. You can try again in Settings → Maintenance.";
                    return;
                }

                if (t.IsCanceled)
                    return;

                var plan = t.GetResultSafely();

                string space = plan.HardLinksAvailable
                    ? "It takes no extra disk space."
                    : plan.SpaceNeeded == 0
                        ? $"It takes no extra disk space ({found.DisplayName} is on another drive, so TumThai reads its files directly in place without copying them)."
                        : $"{found.DisplayName} is on another drive, so files are copied into TumThai's folder: about {LazerShareRunner.FormatBytes(plan.SpaceNeeded)}.";

                description.Text = plan.BeatmapSets + plan.Skins == 0
                    ? $"Found {found.DisplayName} at {found.DataPath}. TumThai already has everything in it."
                    : $"Found {found.DisplayName} at {found.DataPath} ({plan.BeatmapSets:N0} beatmap sets, {plan.Skins:N0} skins). Share them with TumThai? {space}";
            }), TaskScheduler.Default);
        }

        private void share()
        {
            if (install == null)
                return;

            yes.Selected = true;
            no.Selected = false;

            runner.Start(install);
        }

        protected override void Dispose(bool isDisposing)
        {
            inspectCancellation.Cancel();
            base.Dispose(isDisposing);
        }
    }
}
