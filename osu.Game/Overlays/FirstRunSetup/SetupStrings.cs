// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Localisation;

namespace osu.Game.Overlays.FirstRunSetup
{
    internal static class SetupStrings
    {
        private static LocalisableString text(string key, string fallback, params object[] args) =>
            new TranslatableString(@"osu.Game.Resources.Localisation.FirstRunSetupOverlay:setup_" + key, fallback, args);

        public static LocalisableString Title(int page) => page switch
        {
            1 => text("welcome_next", "Welcome to TumThai!Next"),
            2 => text("library", "Choose your beatmaps"),
            _ => text("tune", "Make it yours"),
        };

        public static LocalisableString Description(int page) => page switch
        {
            1 => text("about_next", "TumThai is a version of osu!lazer made for Somtum. Play custom rulesets and climb the Relax and Autopilot leaderboards. "
                                    + "You’re on Next, where we try out new graphics and performance features."),
            2 => text("maps", "Try a tutorial, get some songs or use your own library."),
            _ => text("later", "Pick a look and choose how the game runs."),
        };

        public static LocalisableString Progress(int page, int count) => text("setup_progress", "FIRST-TIME SETUP   ·   {0} OF {1}", page, count);
        public static LocalisableString Close => text("close", "Close and resume later");
        public static LocalisableString Hint(int page) => page switch
        {
            1 => text("hint_welcome", "Quick setup skips the theme and performance choices."),
            2 => text("hint_library", "You can skip this step and add beatmaps later."),
            _ => text("hint_preferences", "You can change these choices later in Settings."),
        };

        public static LocalisableString Done => text("done", "Done");
        public static LocalisableString Greeting => text("enjoy", "Enjoy Somtum!");
        public static LocalisableString FirstSong => text("first_song", "Select the logo, then {0} → {1} to choose a song.", ButtonSystemStrings.Play, ButtonSystemStrings.Solo);
        public static LocalisableString Continue => text("continue", "Continue");
        public static LocalisableString ExploreRulesets => text("explore_rulesets", "Explore custom rulesets");
        public static LocalisableString ExploreRulesetsHint => text("explore_rulesets_hint", "Watch gameplay and choose what to install");
        public static LocalisableString Quick => text("quick", "Quick setup");
        public static LocalisableString QuickHint => text("quick_hint", "Keep my settings");
        public static LocalisableString Custom => text("custom", "Customise");
        public static LocalisableString CustomHint => text("custom_hint", "Pick how I play");
        public static LocalisableString Classic => text("classic", "Classic or modern defaults");
        public static LocalisableString Mode => text("mode", "Setup style");
        public static LocalisableString Android => text("touch", "Touch controls");
        public static LocalisableString Recommended(string preset) => text("recommended", "{0} suggested", preset);
    }
}
