# Clarity gallery

The Gallery page in Clarity reads [`index.json`](index.json) from this folder. Anything listed there can be installed in one click.

## Submitting something

1. Fork the repo and add your file:
   - **Preset:** a ReShade `.ini` (or a `.zip` with the `.ini` plus any custom shaders/textures) in `presets/`
   - **Crosshair:** a `.png` (512×512 or smaller, transparent background) in `crosshairs/`
   - **FPS pack:** a `.zip` laid out like `FiveM.app` (a `citizen/` and/or `mods/` folder) in `packs/`. Packs may not contain `.dll`, `.exe`, `.asi` or scripts; Clarity skips those files.
2. Add an entry to `index.json`:

   ```json
   {
     "id": "your-unique-id",
     "type": "preset",
     "name": "Shown in the app",
     "author": "You",
     "description": "One or two sentences.",
     "license": "MIT",
     "file": "presets/Your Preset.ini",
     "preview": "presets/your-preview.jpg",
     "tags": [ "pvp", "night" ],
     "warning": "Optional, e.g. Removes grass; some servers don't allow this."
   }
   ```

   `type` is `preset`, `crosshair` or `pack`. `preview` is optional; a 16:7 screenshot works best.
   Large files can live elsewhere: use a full `https://` URL for `file` and fill in `sha256` yourself.
3. Run `powershell -File tools\update-gallery.ps1` to fill in `sha256` and `size`, then open a pull request.

## Rules

- Only submit work that's yours or that you have permission to share, under the license you state.
- No cheats: nothing that aims, removes recoil, shows players through walls, or touches the game process.
- Packs that remove visual elements (grass, fog, effects) must include a `warning`, because some servers ban them.

Items without a valid `sha256` are hidden by the app, and a download that doesn't match its `sha256` is never installed.
