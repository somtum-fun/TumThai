// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;

namespace osu.Game.Overlays.FirstRunSetup
{
    internal sealed record SetupRulesetInfo(string Slug, string Name, string Description, string Controls);

    /// <summary>Offline guide only. The live server catalogue decides which files can be installed.</summary>
    internal static class SetupRulesetCatalogue
    {
        public static IReadOnlyList<SetupRulesetInfo> All { get; } = new SetupRulesetInfo[]
        {
            new("sentakki", "sentakki", "Tap notes as they reach the ring. Hold the long ones and trace the slides.", "Touchscreen or keyboard"),
            new("tau", "Tau", "Move your paddle around the circle to catch the beat. Tap when a note reaches the edge.", "Mouse or tablet and keyboard"),
            new("touhosu", "touhosu", "Weave through waves of bullets. Hold focus for finer movement through tight gaps.", "Keyboard"),
            new("osuspace", "osu!space", "Aim at each square on a 3 × 3 grid as the notes fly towards you.", "Mouse, tablet or touchscreen"),
            new("rush", "Rush!", "Watch both lanes and hit the high and low notes as they reach your character.", "Keyboard or touch"),
            new("hishigata", "Hishigata", "Block the arrows as they reach the diamond. Match the direction they come from.", "Keyboard"),
            new("soyokaze", "soyokaze", "Watch the rings close in. Press the key for each circle when the two outlines meet.", "Keyboard"),
            new("keybosu", "keybosu!", "The playfield is your keyboard. Press each letter as its square fills up.", "Physical keyboard"),
            new("osufps", "osu!fps", "Play osu! in first person. Turn the camera to aim, then tap to the beat.", "Mouse and keyboard"),
            new("fpsosu", "FPSosu!", "Train your aim by flicking between targets in a 3D playfield.", "Mouse or tablet and keyboard"),
            new("swing", "Swing", "Follow the swinging rhythm and tap as the notes reach the target.", "Keyboard or mouse"),
            new("bosu", "bosu", "Dodge waves of projectiles. Find a gap and jump to safety.", "Keyboard"),
            new("sandbox", "Sandbox", "Try a collection of mini-games. In Numbers, use the arrow keys to slide and merge matching tiles.", "Mouse and keyboard"),
        };
    }
}
