<p align="center"><img src="assets/clarity.png" width="64" alt="Clarity icon"></p>

# Clarity

**ReShade made easy for FiveM.** One small app (about 200 KB, nothing to install) that sets up ReShade, hides GTA's crosshair, swaps in your own, and manages presets and FPS packs.

## Features

- **One-click ReShade.** Downloads the official ReShade from [reshade.me](https://reshade.me) and installs it into `FiveM.app\plugins`. Anything it replaces is backed up first.
- **GTA crosshair hider.** A ReShade effect paints over GTA's reticle in the middle of the screen, blending it with the pixels around it. Because it runs inside ReShade, it also works on servers that block game-file mods (pure mode).
- **PNG crosshairs.** 20 built-in crosshairs (plus, dots, circles, T, X and more), or add your own PNGs. Adjust size, opacity and position, and set a hotkey to toggle it in game.
- **Presets.** Import `.ini` or `.zip` ReShade presets, switch between them with in-game hotkeys (press a preset's hotkey again to turn its effects off, leaving just your crosshair, and once more to turn them back on), and let Clarity download any shaders a preset needs from the official shader repositories. Your crosshair is added to every preset automatically.
- **FPS packs.** Install graphics and FPS packs into FiveM's `citizen` and `mods` folders. The original files are backed up and put back when you turn a pack off, and Clarity tells you when a FiveM update has undone a pack.
- **Online gallery.** Install presets, crosshairs and packs in one click. Every file is checked against its SHA-256 fingerprint before it's installed.

## Download

Get `Clarity.exe` from [Releases](https://github.com/frezeli/clarity/releases) and run it. It needs Windows 10 or 11, which already include .NET Framework 4.8.

## Fair play

Clarity only edits ReShade and game files on disk. It never reads or writes the FiveM game process, and it has no aim assist, recoil control or wallhack features. Some servers have rules about visual mods, especially no-grass or no-fog packs, so check your server's rules.

## Build

```
dotnet build -c Release
```

The output is `bin\Release\net48\Clarity.exe`. Helper scripts:

| Script | What it does |
|---|---|
| `tools\make-crosshairs.ps1` | Redraws the built-in crosshairs (`assets\crosshairs`) and the gallery crosshairs |
| `tools\make-icon.ps1` | Draws the app icon (`-Design D -Ico assets\clarity.ico -Png assets\clarity.png`) |
| `tools\update-gallery.ps1` | Recomputes the SHA-256 fingerprints in `gallery\index.json` |

Run the PowerShell scripts with `powershell -STA -File <script>`.

## Sharing in the gallery

See [gallery/README.md](gallery/README.md).

## Credits

- ReShade © crosire, [BSD 3-Clause](https://github.com/crosire/reshade/blob/main/LICENSE.md). Clarity downloads it from reshade.me and doesn't bundle it.
- Shaders are downloaded from their authors' official repositories, using ReShade's own package list.
- Clarity is MIT licensed. See [LICENSE](LICENSE).

Clarity isn't affiliated with Cfx.re, Rockstar Games or ReShade.
