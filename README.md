<p align="center">
  <img width="400" alt="TumThai logo" src="assets/lazer.png">
</p>

# TumThai

The osu! (lazer) client for [somtum.fun](https://osu.somtum.fun), a community private server.

TumThai is a fork of [osu!](https://github.com/ppy/osu). It plays the same game, connects to somtum.fun out of the box, and adds what the server offers: Relax and Autopilot, custom rulesets, osu!droid, and more.

It comes in two streams. **TumThai** is osu!lazer's own codebase, as ppy releases it, with somtum.fun's add-ons on top. **TumThai!Next** goes further: it runs on [tumthai-framework](https://github.com/somtum-fun/tumthai-framework), our fork of osu!framework that changes how the game renders, plus performance tweaks and options of its own.

> TumThai is fan-made and unofficial. It is not affiliated with, endorsed by or connected to ppy Pty Ltd or the osu! team. osu! is a trademark of ppy Pty Ltd.

## Please read first

- **Support osu! first.** TumThai only exists because of ppy and the osu! contributors. Play the official game at [osu.ppy.sh](https://osu.ppy.sh), and consider [osu!supporter](https://osu.ppy.sh/home/support).
- **Never use TumThai on official osu!** (`osu.ppy.sh` or `dev.ppy.sh`). Third-party clients there break the [osu! rules](https://osu.ppy.sh/wiki/en/Rules) and get accounts restricted. TumThai is for somtum.fun.
- **It's a work in progress.** Expect bugs, and please [report them](https://github.com/somtum-fun/TumThai/issues).

## Two streams

| | Built from | For |
|---|---|---|
| **TumThai** | osu!lazer releases (stock osu! code and osu!framework) + somtum.fun add-ons, on .NET 10 | most players: tested and steady |
| **TumThai!Next** | osu!'s latest code + [tumthai-framework](https://github.com/somtum-fun/tumthai-framework) (rendering changes) + tweaks, on .NET 11 | trying new things first (and new bugs) |

Switch any time in **Settings → General → Updates** or on the TumThai page of the Somtum Launcher. They're the same app and share your data.

## What's different from osu!

**In both streams**
- Connects to somtum.fun with nothing to set up.
- **Relax and Autopilot**: pp worked out like osu!(stable)'s and Akatsuki's, their own leaderboards (ordered by pp), profiles and rankings, and spectating.
- **Custom rulesets** from [rulesets.info](https://rulesets.info), installed from Settings, with somtum.fun's leaderboards and rankings.
- **osu!droid**: a ranked touch mode for phones and tablets.
- **Spectating across clients**: watch osu!(stable) players from TumThai and the other way round *(spectating osu!(stable) players requires a TomYum-based server such as somtum.fun)*.
- **Crash reports** go to somtum.fun on their own, so bugs get fixed without you writing anything.
- **Discord presence** for somtum.fun.
- **New results screens**: Spotlight and Rev 11 (from community designs) and a Torii-style score ring.
- **An osu!(stable) interface theme**, skins included.
- **macOS builds** (Apple Silicon and Intel).

**TumThai!Next only**
- **Its own engine**, [tumthai-framework](https://github.com/somtum-fun/tumthai-framework): rendering changes, frame rates past 1000 fps, 500 to 8000 Hz input and audio, Vulkan, and a choice of display refresh rate on phones.
- **Potato modes** for older PCs and phones, down to Ultra Ultimate Potato.
- **Built on .NET 11**, ahead of osu!lazer.

## Download

Get TumThai from [somtum.fun's download page](https://osu.somtum.fun/home/download), or let the **Somtum Launcher** install and update it for you.

| Platform | File |
|---|---|
| Windows | installer (`…-win-Setup.exe`, updates itself) or portable zip (`…-win-Portable.zip`) |
| Linux | AppImage (`…-x86_64.AppImage` or `…-aarch64.AppImage`): `chmod +x` it and run it |
| macOS | app zip (`…-osx-arm64.zip` or `…-osx-x64.zip`) |
| Android | APK (`….apk`) |

On NixOS, the Somtum Launcher starts TumThai inside `steam-run` for you. On macOS, run `xattr -cr /Applications/TumThai.app` once in Terminal before opening an unsigned zip build; iPhone/iPad builds require sideloading, and Apple platform fixes rely on community bug reports since our dev team doesn't currently have Apple devices on hand.

## Building from source

TumThai needs the [.NET 10 SDK](https://dotnet.microsoft.com/download), TumThai!Next the [.NET 11 SDK](https://dotnet.microsoft.com/download). Any C# IDE works: [Rider](https://www.jetbrains.com/rider/), [Visual Studio](https://visualstudio.microsoft.com/vs/) or [VS Code](https://code.visualstudio.com/) with the C# Dev Kit (open `osu.Desktop.slnf`).

```shell
git clone https://github.com/somtum-fun/TumThai
cd TumThai
dotnet run --project osu.Desktop            # add -c Release for a fast build
```

TumThai!Next (the `tumthai-next` branch) builds against tumthai-framework's `tumthai-next` branch, in a folder named `osu-framework` beside this one:

```shell
git clone -b tumthai-next https://github.com/somtum-fun/TumThai
git clone -b tumthai-next https://github.com/somtum-fun/tumthai-framework osu-framework
cd TumThai && dotnet run --project osu.Desktop
```

You can point TumThai at your own TomYum server or another osu!lazer private server in **Settings → Server → Connection → Enable connecting external server (non-somtum.fun)** (`osu.ppy.sh` and `dev.ppy.sh` are always blocked). Note that logging in to other private servers (such as g0v0 or Torii) via TumThai may disable score submission because each private server enforces its own client requirements — check that private server's website for its dedicated client.

**Linux AppImage:** `./build-osu-appimage.sh -o dist` (bundles the .NET runtime, packs with [appimagetool](https://github.com/AppImage/appimagetool)).

**Logo and icons:** the logo is `assets/tumthai/logo.png`. After changing it, run `python3 assets/tumthai/make-textures.py` (needs Pillow) to remake the in-game textures, `assets/lazer.png` and `osu.Desktop/lazer.ico`.

## Contributing

Issues and pull requests are welcome; please read [somtum.fun's contributing guide](https://github.com/somtum-fun/.github/blob/main/CONTRIBUTING.md) first, including its rules on AI tools.

Where a change goes:
- **Game features and fixes** (screens, settings, gameplay, somtum.fun features): a pull request here, to `master` for TumThai or `tumthai-next` for TumThai!Next.
- **Engine changes** (rendering, frame timing, input, audio, windowing, platform code): a pull request to [tumthai-framework](https://github.com/somtum-fun/tumthai-framework), branch `tumthai-next`. That is where TumThai!Next's engine lives, and it keeps the game repository clean of engine code.

**Bugs in TumThai go here, not to ppy/osu.** osu! currently doesn't let outside contributors open issues or pull requests (only [Discussions](https://github.com/ppy/osu/discussions)), closes anything made with AI, and isn't responsible for this fork. See [their contributing guide](https://github.com/ppy/osu/blob/master/CONTRIBUTING.md).

## Credits

**The game**
- [osu!](https://github.com/ppy/osu), [osu!framework](https://github.com/ppy/osu-framework) and [osu-resources](https://github.com/ppy/osu-resources) by [ppy](https://github.com/ppy) and the osu! contributors. Almost everything here is their work. Thank you. ❤️

**Projects TumThai learned from or builds on**
- [Akatsuki](https://github.com/osuAkatsuki)'s [akatsuki-pp-rs](https://github.com/osuAkatsuki/akatsuki-pp-rs): how Relax and Autopilot pp are worked out.
- [torii-osu](https://github.com/ShikkesoraSIM/torii-osu) (Torii): reference for the Relax/Autopilot private-server integration, and the idea behind the Torii-style results screen.
- [mosu](https://github.com/morasooma/mosu) (Morasooma / GooGuTeam): performance research and optimisation ideas across gameplay, text glyph caching, and Song Select.
- [g0v0-server](https://github.com/GooGuTeam/g0v0-server): reference for lazer private-server support.
- [osu!droid](https://github.com/osudroid): the touch gameplay the osu!droid mode follows.
- [rulesets.info](https://rulesets.info) and every custom ruleset's developers.
- The community designs behind two results screens, posted on r/osugame: [New lazer result screen](https://www.reddit.com/r/osugame/comments/1l4w3g7/new_lazer_result_screen/) (the beatmap art in the score ring, our **Spotlight**) and [New iteration of lazer result screen design](https://www.reddit.com/r/osugame/comments/1m18vvx/new_iteration_of_lazer_result_screen_design/) (**Rev 11**).
- [Velopack](https://github.com/velopack/velopack) (installs and updates) and [discord-rpc-csharp](https://github.com/Lachee/discord-rpc-csharp) (Discord presence).

**somtum.fun**
- blueskychan_, sundeiii and lily, and everyone who plays, tests and reports bugs.

## Licence

TumThai, like osu!, is under the [MIT licence](LICENCE): do what you like, as long as you keep the copyright and licence notice ([tl;dr](https://tldrlegal.com/license/mit-license)).

That doesn't cover the "osu!" and "ppy" names and branding, which are trademarks, or ppy's game resources, which have [their own licence](https://github.com/ppy/osu-resources). The TumThai logo and icons belong to somtum.fun.
