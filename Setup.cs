using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ClarityToggle
{
    /// <summary>
    /// Sets ReShade's own "Effect toggle key", so one key turns the preset off and on inside the game.
    /// Also removes the crosshair and the hotkey changes that the full Clarity app made.
    /// Only edits files on disk, and backs each one up first.
    /// </summary>
    sealed class Setup
    {
        const string PageUp = "33,0,0,0";
        const string CrosshairFile = "ClarityCrosshair.fx";
        const string Crosshair = "ClarityCrosshair@ClarityCrosshair.fx";
        const string Marker = "ClarityPresetKey";  // hotkey that the full app gave a preset's effects
        const string OwnKey = "ClarityOwnKey";     // an effect's own key, saved by the full app

        readonly string _plugins, _clarityData, _backup;
        readonly List<string> _restore = new List<string>();

        public string Key { get; private set; }
        public string PresetPath { get; private set; }
        public bool Changed => _restore.Count > 0;
        public string BackupDir => _backup;

        /// <param name="plugins">FiveM.app\plugins</param>
        /// <param name="clarityData">The full Clarity app's data folder, which may not exist.</param>
        /// <param name="backup">Folder for this run's backups; created only if something changes.</param>
        public Setup(string plugins, string clarityData, string backup)
        {
            _plugins = plugins;
            _clarityData = clarityData;
            _backup = backup;
        }

        public void Run()
        {
            var reshade = new Ini(Path.Combine(_plugins, "ReShade.ini"));
            var presetPath = reshade.Get("GENERAL", "PresetPath");
            PresetPath = Resolve(string.IsNullOrWhiteSpace(presetPath) ? "ReShadePreset.ini" : presetPath);

            var keys = Ini.List(reshade.Get("GENERAL", "PresetShortcutKeys"));
            var paths = Ini.List(reshade.Get("GENERAL", "PresetShortcutPaths"));
            var shortcuts = new List<(string key, string path)>();
            for (int i = 0; i < paths.Count && i * 4 + 3 < keys.Count; i++)
                shortcuts.Add((string.Join(",", keys.Skip(i * 4).Take(4)), paths[i]));

            Key = ChooseKey(reshade, shortcuts);

            // ReShade's preset shortcut on the same key would reload the preset on every press.
            var kept = shortcuts.Where(s => s.key != Key).ToList();
            if (kept.Count != shortcuts.Count)
            {
                reshade.Set("GENERAL", "PresetShortcutKeys", string.Join(",", kept.Select(s => s.key)));
                reshade.Set("GENERAL", "PresetShortcutPaths", string.Join(",", kept.Select(s => s.path)));
            }
            reshade.Set("INPUT", "KeyEffects", Key);
            Save(reshade);

            var presets = new List<string>();
            var library = Path.Combine(_clarityData, "Presets");
            if (Directory.Exists(library)) presets.AddRange(Directory.GetFiles(library, "*.ini"));
            if (File.Exists(PresetPath) && !presets.Any(p => Same(p, PresetPath))) presets.Add(PresetPath);
            foreach (var p in presets) Clean(p);

            // The crosshair effect itself. With the file gone no preset can draw it.
            var shaders = Path.Combine(_plugins, "reshade-shaders");
            MoveAway(Path.Combine(shaders, "Shaders", "Clarity", CrosshairFile));
            MoveAway(Path.Combine(shaders, "Textures", "ClarityCrosshair.png"));
        }

        /// <summary>The key already used for the active preset, so nothing new has to be learned.</summary>
        string ChooseKey(Ini reshade, List<(string key, string path)> shortcuts)
        {
            var shortcut = shortcuts.FirstOrDefault(s => Same(Resolve(s.path), PresetPath)).key;
            if (IsSet(shortcut)) return shortcut;

            var current = reshade.Get("INPUT", "KeyEffects");
            if (IsSet(current)) return current;

            var clarity = new Ini(Path.Combine(_clarityData, "settings.ini")).Get("PresetKeys", Path.GetFileName(PresetPath));
            return IsSet(clarity) ? clarity : PageUp;
        }

        static bool IsSet(string key) => key != null && key.Split(',')[0].Trim() is var vk && vk.Length > 0 && vk != "0";

        /// <summary>Removes the crosshair and any per-effect hotkeys from one preset.</summary>
        void Clean(string path)
        {
            var ini = new Ini(path);
            var marker = ini.Get("", Marker);
            if (marker != null)
            {
                var keyed = ini.Keys("")
                    .Where(k => k.StartsWith("Key", StringComparison.OrdinalIgnoreCase) && !k.EndsWith(Crosshair, StringComparison.OrdinalIgnoreCase) && ini.Get("", k) == marker)
                    .Select(k => k.Substring(3))
                    .ToList();

                // All of them off means the preset was switched off with the hotkey: turn it back on.
                var enabled = Ini.List(ini.Get("", "Techniques"));
                if (keyed.Count > 0 && !keyed.Any(t => enabled.Contains(t, StringComparer.OrdinalIgnoreCase)))
                    ini.Set("", "Techniques", string.Join(",", keyed.Concat(enabled)));

                foreach (var t in keyed)
                {
                    var own = ini.Get("", OwnKey + t);
                    if (own == null) ini.Remove("", "Key" + t);
                    else ini.Set("", "Key" + t, own);
                }
                foreach (var k in ini.Keys("").Where(k => k.StartsWith(OwnKey, StringComparison.OrdinalIgnoreCase)))
                    ini.Remove("", k);
                ini.Remove("", Marker);
            }

            // An effect with the same key would flip on its own as well.
            foreach (var k in ini.Keys("").Where(k => k.StartsWith("Key", StringComparison.OrdinalIgnoreCase)))
                if (ini.Get("", k) == Key) ini.Remove("", k);

            foreach (var list in new[] { "Techniques", "TechniqueSorting" })
            {
                var items = Ini.List(ini.Get("", list));
                if (items.RemoveAll(t => t.Equals(Crosshair, StringComparison.OrdinalIgnoreCase)) > 0)
                    ini.Set("", list, string.Join(",", items));
            }
            ini.Remove("", "Key" + Crosshair);
            ini.RemoveSection(CrosshairFile);
            Save(ini);
        }

        void Save(Ini ini)
        {
            if (!ini.Changed) return;
            if (File.Exists(ini.FilePath)) File.Copy(ini.FilePath, BackupPath(ini.FilePath));
            ini.Save();
        }

        void MoveAway(string path)
        {
            if (File.Exists(path)) File.Move(path, BackupPath(path));
        }

        /// <summary>A new name in the backup folder, noted in restore.txt.</summary>
        string BackupPath(string original)
        {
            Directory.CreateDirectory(_backup);
            var name = (_restore.Count + 1) + "-" + Path.GetFileName(original);
            _restore.Add(name + "  came from  " + original);
            File.WriteAllLines(Path.Combine(_backup, "restore.txt"), _restore);
            return Path.Combine(_backup, name);
        }

        string Resolve(string path) =>
            Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(_plugins, path));

        bool Same(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }
}
