// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.Overlays.FirstRunSetup
{
    internal static class SetupLibraryStrings
    {
        private const string prefix = @"osu.Game.Resources.Localisation.FirstRunSetupBeatmapScreen";

        /// <summary>
        /// "Download the tutorial"
        /// </summary>
        public static LocalisableString Tutorial => new TranslatableString(getKey(@"tutorial"), @"Download the tutorial");

        /// <summary>
        /// "Learn the basics with a guided song."
        /// </summary>
        public static LocalisableString TutorialDetail => new TranslatableString(getKey(@"tutorial_detail"), @"Learn the basics with a guided song.");

        /// <summary>
        /// "Download starter beatmaps"
        /// </summary>
        public static LocalisableString StarterMaps => new TranslatableString(getKey(@"starter_maps"), @"Download starter beatmaps");

        /// <summary>
        /// "Try a mix of songs for four game modes."
        /// </summary>
        public static LocalisableString StarterDetail => new TranslatableString(getKey(@"starter_detail"), @"Try a mix of songs for four game modes.");

        /// <summary>
        /// "Use your {0} library"
        /// </summary>
        public static LocalisableString Share(string client) => new TranslatableString(getKey(@"share"), @"Use your {0} library", client);

        /// <summary>
        /// "Share beatmaps, skins and collections with TumThai."
        /// </summary>
        public static LocalisableString ShareDetail => new TranslatableString(getKey(@"share_detail"), @"Share beatmaps, skins and collections with TumThai.");

        /// <summary>
        /// "Import from osu!stable or Somtum Client"
        /// </summary>
        public static LocalisableString Import => new TranslatableString(getKey(@"import"), @"Import from osu!stable or Somtum Client");

        /// <summary>
        /// "Bring over beatmaps, scores, skins and collections."
        /// </summary>
        public static LocalisableString ImportDetail => new TranslatableString(getKey(@"import_detail"), @"Bring over beatmaps, scores, skins and collections.");

        /// <summary>
        /// "Find osu!stable"
        /// </summary>
        public static LocalisableString FindStable => new TranslatableString(getKey(@"find_stable"), @"Find osu!stable");

        /// <summary>
        /// "Choose your osu!stable or Somtum Client folder."
        /// </summary>
        public static LocalisableString FindStableDetail => new TranslatableString(getKey(@"find_stable_detail"), @"Choose your osu!stable or Somtum Client folder.");

        /// <summary>
        /// "{0:N0} beatmap set in your library|{0:N0} beatmap sets in your library"
        /// </summary>
        public static LocalisableString LibraryCount(int count) => new PluralisableString(
            new TranslatableString(getKey(@"library_count"), @"{0:N0} beatmap set in your library|{0:N0} beatmap sets in your library", count), count, '|');

        /// <summary>
        /// "Downloading the tutorial… {0:P0}"
        /// </summary>
        public static LocalisableString TutorialProgress(double progress) => new TranslatableString(getKey(@"tutorial_progress"), @"Downloading the tutorial… {0:P0}", progress);

        /// <summary>
        /// "Downloading in the background. {0} of {1} ready."
        /// </summary>
        public static LocalisableString StarterProgress(int ready, int total) => new TranslatableString(getKey(@"starter_progress"), @"Downloading in the background. {0} of {1} ready.", ready, total);

        /// <summary>
        /// "Ready to play"
        /// </summary>
        public static LocalisableString Ready => new TranslatableString(getKey(@"ready"), @"Ready to play");

        /// <summary>
        /// "Download interrupted. Select to try again."
        /// </summary>
        public static LocalisableString Retry => new TranslatableString(getKey(@"retry"), @"Download interrupted. Select to try again.");

        private static string getKey(string key) => $@"{prefix}:{key}";
    }
}
