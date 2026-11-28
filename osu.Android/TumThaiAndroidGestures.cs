// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Views.Accessibility;

namespace osu.Android
{
    /// <summary>
    /// TumThai: the enabled accessibility services that can perform gestures (tap and swipe for the player): what auto-tap
    /// and macro apps need. Their names go to the server (<c>TumThaiClient.GESTURES_HEADER</c>), which then doesn't submit
    /// scores; the play itself goes on, unranked (some people need accessibility apps, so the game isn't blocked).
    /// </summary>
    public static class TumThaiAndroidGestures
    {
        private const int can_perform_gestures = 0x20;

        public static IReadOnlyList<string> Enabled()
        {
            var context = Application.Context;
            if (context.GetSystemService(Context.AccessibilityService) is not AccessibilityManager manager || !manager.IsEnabled)
                return Array.Empty<string>();

            var names = new List<string>();

            foreach (var info in manager.GetEnabledAccessibilityServiceList(FeedbackFlags.AllMask) ?? (IList<AccessibilityServiceInfo>)Array.Empty<AccessibilityServiceInfo>())
            {
                // AccessibilityServiceInfo.CAPABILITY_CAN_PERFORM_GESTURES (0x20): the service can tap and swipe for the player.
                if ((Convert.ToInt32(info.Capabilities) & can_perform_gestures) == 0)
                    continue;

                string? label = info.ResolveInfo?.LoadLabel(context.PackageManager!)?.ToString();
                names.Add(string.IsNullOrWhiteSpace(label) ? info.Id ?? @"an accessibility service" : label);
            }

            return names;
        }
    }
}
