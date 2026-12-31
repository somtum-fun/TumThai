# TumThai setup artwork

SetupArtwork draws the welcome hit circle, number, approach ring and beatmap slider on a 400-unit canvas. The slider ball follows the same curve as the track. The mixer uses the editable mixer.svg with moving faders and a decorative waveform independent of audio settings. Ultra mode keeps the pictures still.

From the repository root, export with librsvg installed.

```sh
sh assets/first-run/export.sh
```

The completion screen uses the menu's Somtum logo directly.

## Ruleset previews

Each preview is six seconds of silent gameplay captured in TumThai using the ruleset's own renderer. The rhythm examples use an original practice beatmap and autoplay. FPSosu! projects the standard autoplay replay in its own view. Sandbox shows its Numbers mini-game with arrow-key input.

Use the catalogue slug for both the 640 × 360 H.264 clip in `osu.Game/Resources/Videos/FirstRun/` and the JPEG poster in `osu.Game/Resources/Textures/FirstRun/Rulesets/`. Both files are embedded so the gallery works offline. The live server catalogue supplies the download details and file hashes at install time. No ruleset binaries are bundled with the gallery.

| Preview | Ruleset project | Build shown |
| --- | --- | --- |
| sentakki | [LumpBloom7/sentakki](https://github.com/LumpBloom7/sentakki) | [2026.920.0](https://github.com/LumpBloom7/sentakki/releases/tag/2026.920.0) |
| Tau | [taulazer/tau](https://github.com/taulazer/tau) | [2026.921.0](https://github.com/taulazer/tau/releases/tag/2026.921.0) |
| touhosu | [EVAST9919/touhosu](https://github.com/EVAST9919/touhosu) | [2026.920.0](https://github.com/EVAST9919/touhosu/releases/tag/2026.920.0) |
| osu!space | [michioxd/osu-space](https://github.com/michioxd/osu-space) | [2026.1210.0](https://github.com/michioxd/osu-space/releases/tag/2026.1210.0) |
| Rush! | [Beamographic/rush](https://github.com/Beamographic/rush) | [2026.926.0](https://github.com/Beamographic/rush/releases/tag/2026.926.0) |
| Hishigata | [LumpBloom7/hishigata](https://github.com/LumpBloom7/hishigata) | [2026.920.0](https://github.com/LumpBloom7/hishigata/releases/tag/2026.920.0) |
| soyokaze | [goodtrailer/soyokaze](https://github.com/goodtrailer/soyokaze) | [2026.716.0](https://github.com/goodtrailer/soyokaze/releases/tag/2026.716.0) |
| keybosu! | [egehankara/keybosu](https://github.com/egehankara/keybosu) | [v1.0.1](https://github.com/egehankara/keybosu/releases/tag/v1.0.1) |
| osu!fps | [wuaht/osu-fps](https://github.com/wuaht/osu-fps) | [2026.1026.3](https://github.com/wuaht/osu-fps/releases/tag/2026.1026.3) |
| FPSosu! | [theokrueger/FPSosu](https://github.com/theokrueger/FPSosu) | [v0.5](https://github.com/theokrueger/FPSosu/releases/tag/v0.5) |
| Swing | [EVAST9919/lazer-swing](https://github.com/EVAST9919/lazer-swing) | [2026.920.0](https://github.com/EVAST9919/lazer-swing/releases/tag/2026.920.0) |
| bosu | [EVAST9919/bosu](https://github.com/EVAST9919/bosu) | [2026.920.0](https://github.com/EVAST9919/bosu/releases/tag/2026.920.0) |
| Sandbox | [EVAST9919/lazer-sandbox](https://github.com/EVAST9919/lazer-sandbox) | [2026.920.0](https://github.com/EVAST9919/lazer-sandbox/releases/tag/2026.920.0) |
