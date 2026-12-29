# Clarity Toggle

One key to turn your ReShade preset off and on in FiveM. No window, and nothing runs in the background.

## Use

1. Close FiveM.
2. Run `ClarityToggle.exe` once. A message tells you which key to press.
3. Start FiveM. Press the key to turn the preset off, and press it again to turn it on.

It uses the key you already had for your preset, or Page Up if there was none. To pick another key, open ReShade's menu in game and change **Effect toggle key** under Settings.

The preset starts switched on each time FiveM starts.

ReShade must already be installed in `FiveM.app\plugins`. If FiveM isn't in the usual place, drag your `FiveM.app` folder onto the exe.

## What it changes

- Sets ReShade's effect toggle key in `ReShade.ini`, and removes a preset shortcut on the same key.
- Removes the crosshair and per-effect hotkeys that the full [Clarity](https://github.com/frezeli/clarity) app added. GTA's own crosshair comes back.

Every file it changes is copied to `%LOCALAPPDATA%\ClarityToggle\Backup` first, with a `restore.txt` that says where each one came from. It never reads or writes the FiveM process.

Opening the full Clarity app afterwards can add the crosshair or old hotkeys back.

## Build

```
dotnet build -c Release
```

The output is `bin\Release\net48\ClarityToggle.exe`.

Not affiliated with Cfx.re, Rockstar Games or ReShade. MIT licensed.
