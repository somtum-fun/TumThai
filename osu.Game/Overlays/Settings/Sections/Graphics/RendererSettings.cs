// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Configuration;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Graphics
{
    public partial class RendererSettings : SettingsSubsection
    {
        protected override LocalisableString Header => GraphicsSettingsStrings.RendererHeader;

        private bool automaticRendererInUse;

        [BackgroundDependencyLoader]
        private void load(FrameworkConfigManager config, OsuConfigManager osuConfig, IDialogOverlay? dialogOverlay, OsuGame? game, GameHost host)
        {
            var renderer = config.GetBindable<RendererType>(FrameworkSetting.Renderer);
            automaticRendererInUse = renderer.Value == RendererType.Automatic;

            IEnumerable<RendererType> availableRenderers = host.GetPreferredRenderersForCurrentPlatform().Order();

            // Vulkan renderers are pretty broken to the point it may result in a startup crash at worst.
            // If a user isn't already using it let's hide it until we can fix.
            if (renderer.Value != RendererType.Deferred_Vulkan)
                availableRenderers = availableRenderers.Where(t => t != RendererType.Deferred_Vulkan);
            if (renderer.Value != RendererType.Vulkan)
                availableRenderers = availableRenderers.Where(t => t != RendererType.Vulkan);

            Children = new Drawable[]
            {
                new SettingsItemV2(new RendererDropdown
                {
                    Caption = GraphicsSettingsStrings.Renderer,
                    Current = renderer,
                    Items = availableRenderers,
                })
                {
                    Keywords = new[] { @"compatibility", @"directx" },
                },
                // TODO: this needs to be a custom dropdown at some point
                new SettingsItemV2(new FormEnumDropdown<FrameSync>
                {
                    Caption = GraphicsSettingsStrings.FrameLimiter,
                    Current = config.GetBindable<FrameSync>(FrameworkSetting.FrameSync),
                })
                {
                    Keywords = new[] { @"fps", @"framerate" },
                },
                new SettingsItemV2(new FormEnumDropdown<ExecutionMode>
                {
                    Caption = GraphicsSettingsStrings.ThreadingMode,
                    Current = config.GetBindable<ExecutionMode>(FrameworkSetting.ExecutionMode)
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = GraphicsSettingsStrings.ShowFPS,
                    Current = osuConfig.GetBindable<bool>(OsuSetting.ShowFpsDisplay),
                })
                {
                    Keywords = new[] { @"framerate", @"counter" },
                },
            };

            RendererType baselineRenderer = automaticRendererInUse ? RendererType.Automatic : host.ResolvedRenderer;
            bool suppressRendererPrompt = false;
            ConfirmDialog? activeRendererDialog = null;

            void revertRenderer()
            {
                suppressRendererPrompt = true;

                try
                {
                    renderer.Value = baselineRenderer;
                    config.Save();
                }
                finally
                {
                    suppressRendererPrompt = false;
                }
            }

            renderer.BindValueChanged(r =>
            {
                if (suppressRendererPrompt)
                    return;

                bool matchesActiveRenderer = r.NewValue == baselineRenderer
                                             || (r.NewValue == host.ResolvedRenderer && !automaticRendererInUse);

                if (matchesActiveRenderer)
                {
                    var dialogToDismiss = activeRendererDialog;
                    activeRendererDialog = null;
                    dialogToDismiss?.DismissWithoutAction();
                    game?.CancelRestartOnExit();
                    return;
                }

                if (activeRendererDialog != null && activeRendererDialog.State.Value == osu.Framework.Graphics.Containers.Visibility.Visible)
                {
                    config.Save();
                    return;
                }

                if (dialogOverlay == null)
                {
                    if (game?.RestartAppWhenExited() == true)
                        game.ExitForConfirmedSetting(onAborted: revertRenderer);

                    return;
                }

                bool declined = false;
                ConfirmDialog? dialog = null;

                void declineOnce()
                {
                    if (declined)
                        return;

                    declined = true;
                    if (ReferenceEquals(activeRendererDialog, dialog))
                        activeRendererDialog = null;

                    game?.CancelRestartOnExit();
                    revertRenderer();
                }

                dialog = new ConfirmDialog(GraphicsSettingsStrings.ChangeRendererConfirmation, () =>
                {
                    if (ReferenceEquals(activeRendererDialog, dialog))
                        activeRendererDialog = null;

                    config.Save();

                    if (game != null)
                    {
                        game.RestartAppWhenExited();
                        game.ExitForConfirmedSetting(onAborted: declineOnce);
                    }
                }, declineOnce);

                activeRendererDialog = dialog;
                dialogOverlay.Push(dialog);
            });
        }

        private partial class RendererDropdown : FormEnumDropdown<RendererType>
        {
            private RendererType hostResolvedRenderer;
            private bool automaticRendererInUse;

            [BackgroundDependencyLoader]
            private void load(FrameworkConfigManager config, GameHost host)
            {
                var renderer = config.GetBindable<RendererType>(FrameworkSetting.Renderer);
                automaticRendererInUse = renderer.Value == RendererType.Automatic;
                hostResolvedRenderer = host.ResolvedRenderer;
            }

            protected override LocalisableString GenerateItemText(RendererType item)
            {
                if (item == RendererType.Automatic && automaticRendererInUse)
                    return LocalisableString.Interpolate($"{base.GenerateItemText(item)} ({hostResolvedRenderer.GetDescription()})");

                return base.GenerateItemText(item);
            }
        }
    }
}
