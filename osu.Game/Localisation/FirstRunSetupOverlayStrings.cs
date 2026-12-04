// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.Localisation
{
    public static class FirstRunSetupOverlayStrings
    {
        private const string prefix = @"osu.Game.Resources.Localisation.FirstRunSetupOverlay";

        /// <summary>
        /// "Get started"
        /// </summary>
        public static LocalisableString GetStarted => new TranslatableString(getKey(@"get_started"), @"Get started");

        /// <summary>
        /// "Click to resume first-run setup at any point"
        /// </summary>
        public static LocalisableString ClickToResumeFirstRunSetupAtAnyPoint =>
            new TranslatableString(getKey(@"click_to_resume_first_run_setup_at_any_point"), @"Click to resume first-run setup at any point");

        /// <summary>
        /// "First-run setup"
        /// </summary>
        public static LocalisableString FirstRunSetupTitle => new TranslatableString(getKey(@"first_run_setup_title"), @"First-run setup");

        /// <summary>
        /// "Set up TumThai!Next to suit you"
        /// </summary>
        public static LocalisableString FirstRunSetupDescription => new TranslatableString(getKey(@"tumthai_next_first_run_setup_description"), @"Set up TumThai!Next to suit you");

        /// <summary>
        /// "Welcome"
        /// </summary>
        public static LocalisableString WelcomeTitle => new TranslatableString(getKey(@"welcome_title"), @"Welcome");

        /// <summary>
        /// "Welcome to the TumThai!Next first-run setup guide!
        ///
        /// TumThai!Next is a heavily modified edition built on the same base as TumThai, featuring deep engine, audio, input, and rendering modifications. This guide will help you get the important choices out of the way for a great first experience!"
        /// </summary>
        public static LocalisableString WelcomeDescription => new TranslatableString(getKey(@"tumthai_next_welcome_description"), @"Welcome to the TumThai!Next first-run setup guide!

TumThai!Next is a heavily modified edition built on the same base as TumThai, featuring deep engine, audio, input, and rendering modifications. This guide will help you get the important choices out of the way for a great first experience!");

        /// <summary>
        /// "The size of the TumThai!Next user interface can be adjusted to your liking."
        /// </summary>
        public static LocalisableString UIScaleDescription => new TranslatableString(getKey(@"tumthai_next_ui_scale_description"), @"The size of the TumThai!Next user interface can be adjusted to your liking.");

        /// <summary>
        /// "Behaviour"
        /// </summary>
        public static LocalisableString Behaviour => new TranslatableString(getKey(@"behaviour"), @"Behaviour");

        /// <summary>
        /// "Some new defaults for game behaviours have been implemented, with the aim of improving the game experience and making it more accessible to everyone.
        ///
        /// We recommend you give the new defaults a try, but if you&#39;d like to have things feel more like classic versions of TumThai, you can easily apply some sane defaults below."
        /// </summary>
        public static LocalisableString BehaviourDescription => new TranslatableString(getKey(@"tumthai_behaviour_description"),
            @"Some new defaults for game behaviours have been implemented, with the aim of improving the game experience and making it more accessible to everyone.

We recommend you give the new defaults a try, but if you'd like to have things feel more like classic versions of TumThai, you can easily apply some sane defaults below.");

        /// <summary>
        /// "New defaults"
        /// </summary>
        public static LocalisableString NewDefaults => new TranslatableString(getKey(@"new_defaults"), @"New defaults");

        /// <summary>
        /// "Classic defaults"
        /// </summary>
        public static LocalisableString ClassicDefaults => new TranslatableString(getKey(@"classic_defaults"), @"Classic defaults");

        /// <summary>
        /// "osu!droid"
        /// </summary>
        public static LocalisableString Droid => new TranslatableString(getKey(@"tumthai_droid"), @"osu!droid"); // TumThai

        /// <summary>
        /// "This device has a touch screen. osu!droid mode plays osu! the way the osu!droid app does: bigger circles, its timing, and up to three fingers. Its scores are ranked, on their own leaderboards."
        /// </summary>
        public static LocalisableString DroidDescription => new TranslatableString(getKey(@"tumthai_droid_description"),
            @"This device has a touch screen. osu!droid mode plays osu! the way the osu!droid app does: bigger circles, its timing, and up to three fingers. Its scores are ranked, on their own leaderboards.");

        /// <summary>
        /// "Play osu!droid mode by default?"
        /// </summary>
        public static LocalisableString DroidQuestion => new TranslatableString(getKey(@"tumthai_droid_question"), @"Play osu!droid mode by default?");

        /// <summary>
        /// "Yes, osu!droid"
        /// </summary>
        public static LocalisableString DroidYes => new TranslatableString(getKey(@"tumthai_droid_yes"), @"Yes, osu!droid");

        /// <summary>
        /// "No, regular osu!"
        /// </summary>
        public static LocalisableString DroidNo => new TranslatableString(getKey(@"tumthai_droid_no"), @"No, regular osu!");

        /// <summary>
        /// "You can change this later in Settings → Input → Touch, or turn the mod off in song select for a single play."
        /// </summary>
        public static LocalisableString DroidLater => new TranslatableString(getKey(@"tumthai_droid_later"),
            @"You can change this later in Settings → Input → Touch, or turn the mod off in song select for a single play.");

        /// <summary>
        /// "Interface theme"
        /// </summary>
        public static LocalisableString Theme => new TranslatableString(getKey(@"tumthai_theme"), @"Interface theme");

        /// <summary>
        /// "Pick how TumThai looks. TumThai is the modern look; osu!stable makes the HUD, song select and results look like classic osu!, skins included."
        /// </summary>
        public static LocalisableString ThemeDescription => new TranslatableString(getKey(@"tumthai_theme_description"),
            @"Pick how TumThai looks. TumThai is the modern look; osu!stable makes the HUD, song select and results look like classic osu!, skins included.");

        /// <summary>
        /// "A new theme needs a restart: TumThai restarts once when you finish setup. You can switch later in Settings → User interface."
        /// </summary>
        public static LocalisableString ThemeRestartNote => new TranslatableString(getKey(@"tumthai_theme_restart_note"),
            @"A new theme needs a restart: TumThai restarts once when you finish setup. You can switch later in Settings → User interface.");

        /// <summary>
        /// "Results screen"
        /// </summary>
        public static LocalisableString ResultsScreen => new TranslatableString(getKey(@"tumthai_results_screen"), @"Results screen");

        /// <summary>
        /// "Pick the screen you see after a play. The preview below uses a sample score. You can change it any time in Settings → User interface."
        /// </summary>
        public static LocalisableString ResultsScreenDescription => new TranslatableString(getKey(@"tumthai_results_screen_description"),
            @"Pick the screen you see after a play. The preview below uses a sample score. You can change it any time in Settings → User interface.");

        /// <summary>
        /// "Automatic: osu!stable's results with the osu!stable theme, osu!lazer's otherwise."
        /// </summary>
        public static LocalisableString ResultsAutoNote => new TranslatableString(getKey(@"tumthai_results_auto_note"),
            @"Automatic: osu!stable's results with the osu!stable theme, osu!lazer's otherwise.");

        /// <summary>
        /// "This update added setup options: {0}. Click to set them up."
        /// </summary>
        public static LocalisableString NewSetupOptions(string names) => new TranslatableString(getKey(@"tumthai_new_setup_options"),
            @"This update added setup options: {0}. Click to set them up.", names);

        /// <summary>
        /// "Share with osu!lazer or forks"
        /// </summary>
        public static LocalisableString LazerShare => new TranslatableString(getKey(@"tumthai_lazer_share"), @"Share with osu!lazer or forks");

        /// <summary>
        /// "Performance"
        /// </summary>
        public static LocalisableString Performance => new TranslatableString(getKey(@"tumthai_performance"), @"Performance");

        private static string getKey(string key) => $@"{prefix}:{key}";
    }
}
