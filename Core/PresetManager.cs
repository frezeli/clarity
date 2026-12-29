using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Clarity.Core
{
    public sealed class PresetInfo
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public List<string> Effects { get; set; } = new List<string>();
        public List<string> Missing { get; set; } = new List<string>();
        public bool Active { get; set; }
        public bool TurnedOff { get; set; }
        public Hotkey Key { get; set; }

        public string Summary =>
            (Effects.Count == 0 ? "No effects enabled" : $"{Effects.Count} effect{(Effects.Count == 1 ? "" : "s")}") +
            (Key.IsEmpty ? "" : $"  ·  hotkey {Key}") +
            (TurnedOff ? "  ·  turned off in game" : "");
        public string MissingText => Missing.Count == 0 ? "" : $"{Missing.Count} missing shader{(Missing.Count == 1 ? "" : "s")}";
        public bool HasMissing => Missing.Count > 0;
    }

    /// <summary>Clarity's preset library (%LOCALAPPDATA%\Clarity\Presets).</summary>
    public static class PresetManager
    {
        public static readonly string Dir = System.IO.Path.Combine(Env.DataDir, "Presets");

        /// <summary>Effect files used by a preset ("Tech@File.fx" → "File.fx"), Clarity's own excluded.</summary>
        public static List<string> EnabledEffects(Ini preset) =>
            PresetToggle.Techniques(preset)
               .Select(t => t.Contains("@") ? t.Substring(t.IndexOf('@') + 1) : null)
               .Where(f => f != null && !f.Equals(CrosshairManager.EffectFile, StringComparison.OrdinalIgnoreCase))
               .Distinct(StringComparer.OrdinalIgnoreCase)
               .ToList();

        public static List<PresetInfo> List()
        {
            Directory.CreateDirectory(Dir);
            var installed = ShaderManager.InstalledEffects();
            var active = ReShadeManager.ActivePreset();
            var list = new List<PresetInfo>();
            foreach (var f in Directory.GetFiles(Dir, "*.ini").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var ini = new Ini(f);
                var fx = EnabledEffects(ini);
                list.Add(new PresetInfo
                {
                    Path = f,
                    Name = System.IO.Path.GetFileNameWithoutExtension(f),
                    Effects = fx,
                    TurnedOff = PresetToggle.IsOff(ini),
                    Missing = fx.Where(x => !installed.Contains(x)).ToList(),
                    Active = active != null && string.Equals(System.IO.Path.GetFullPath(f), System.IO.Path.GetFullPath(active), StringComparison.OrdinalIgnoreCase),
                    Key = Hotkey.Parse(Env.Settings.Get("PresetKeys", System.IO.Path.GetFileName(f))),
                });
            }
            return list;
        }

        static bool LooksLikePreset(string path)
        {
            try
            {
                var ini = new Ini(path);
                return ini.Get("", "Techniques") != null || ini.Sections().Any(s => s.EndsWith(".fx", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        /// <summary>Imports a preset .ini/.txt, or a .zip with presets (and optionally shaders/textures).</summary>
        public static List<string> Import(string path)
        {
            Directory.CreateDirectory(Dir);
            var imported = new List<string>();
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".zip")
            {
                using (var zip = ZipFile.OpenRead(path))
                {
                    // Shaders/Textures bundled with a preset are merged in, without overwriting existing files.
                    if (Env.FiveMApp != null)
                        ShaderManager.ExtractShaderArchive(zip, Env.ShadersDir, Env.TexturesDir, null, overwrite: false);
                    foreach (var e in zip.Entries.Where(e => e.Name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
                    {
                        var tmp = System.IO.Path.GetTempFileName();
                        e.ExtractToFile(tmp, true);
                        if (LooksLikePreset(tmp) && !e.Name.Equals("ReShade.ini", StringComparison.OrdinalIgnoreCase))
                        {
                            var dest = Env.Unique(Dir, Env.SafeName(System.IO.Path.GetFileNameWithoutExtension(e.Name)) + ".ini");
                            File.Copy(tmp, dest);
                            imported.Add(dest);
                        }
                        File.Delete(tmp);
                    }
                }
                if (imported.Count == 0) throw new UserError("That zip doesn't contain a ReShade preset (.ini).");
            }
            else
            {
                if (!LooksLikePreset(path)) throw new UserError(System.IO.Path.GetFileName(path) + " isn't a ReShade preset.");
                if (System.IO.Path.GetFileName(path).Equals("ReShade.ini", StringComparison.OrdinalIgnoreCase))
                    throw new UserError("ReShade.ini is ReShade's settings file, not a preset.");
                var dest = Env.Unique(Dir, Env.SafeName(System.IO.Path.GetFileNameWithoutExtension(path)) + ".ini");
                File.Copy(path, dest);
                imported.Add(dest);
            }
            foreach (var p in imported)
            {
                SyncToggle(p, new Hotkey());
                CrosshairManager.InjectInto(p);
            }
            return imported;
        }

        /// <summary>
        /// If ReShade's current preset lives outside the library, copy it in and switch to the copy.
        /// The original file is never modified. Returns the new preset's name, or null.
        /// </summary>
        public static string AdoptActivePreset()
        {
            var active = ReShadeManager.ActivePreset();
            if (active == null || !File.Exists(active)) return null;
            if (System.IO.Path.GetFullPath(active).StartsWith(System.IO.Path.GetFullPath(Dir), StringComparison.OrdinalIgnoreCase)) return null;
            if (Env.Settings.Get("Adopted", active) != null) return null;
            Directory.CreateDirectory(Dir);
            var dest = Env.Unique(Dir, Env.SafeName(System.IO.Path.GetFileNameWithoutExtension(active)) + ".ini");
            File.Copy(active, dest);
            CrosshairManager.InjectInto(dest);
            ReShadeManager.SetActivePreset(dest);
            Env.Settings.Set("Adopted", active, dest);
            Env.Settings.Save();
            return System.IO.Path.GetFileNameWithoutExtension(dest);
        }

        /// <summary>Creates an empty preset (only Clarity's crosshair) and returns its path.</summary>
        public static string EnsureDefault()
        {
            Directory.CreateDirectory(Dir);
            if (Directory.GetFiles(Dir, "*.ini").Length > 0) return null;
            var p = System.IO.Path.Combine(Dir, "Clarity Default.ini");
            var ini = new Ini(p);
            ini.Set("", "Techniques", "");
            ini.Save();
            CrosshairManager.InjectInto(p);
            return p;
        }

        public static void Activate(string path) => ReShadeManager.SetActivePreset(path);

        /// <summary>Turns a preset back on if it was switched off with its hotkey.</summary>
        public static void TurnOn(string path)
        {
            var ini = new Ini(path);
            if (PresetToggle.TurnOn(ini)) ini.Save();
        }

        static void SyncToggle(string path, Hotkey key)
        {
            var ini = new Ini(path);
            bool first = !key.IsEmpty && ini.Get("", "ClarityPresetKey") == null;
            if (!PresetToggle.Sync(ini, key.IsEmpty ? null : key.ToReShade())) return;
            if (first)
            {
                var backup = System.IO.Path.Combine(Env.BackupDir, "Presets");
                Directory.CreateDirectory(backup);
                File.Copy(path, Env.Unique(backup, System.IO.Path.GetFileName(path)));
            }
            ini.Save();
        }

        /// <summary>Makes each preset's hotkey also turn that preset's effects off and on.</summary>
        public static void SyncToggles()
        {
            Directory.CreateDirectory(Dir);
            var keys = Directory.GetFiles(Dir, "*.ini")
                .ToDictionary(f => f, f => Hotkey.Parse(Env.Settings.Get("PresetKeys", System.IO.Path.GetFileName(f))));
            foreach (var p in keys) SyncToggle(p.Key, p.Value);
            if (Env.FiveMApp != null && keys.Values.Any(k => !k.IsEmpty)) ReShadeManager.EnsureToggleSettings();
        }

        public static void Delete(string path)
        {
            var name = System.IO.Path.GetFileName(path);
            Directory.CreateDirectory(System.IO.Path.Combine(Env.BackupDir, "Presets"));
            File.Move(path, Env.Unique(System.IO.Path.Combine(Env.BackupDir, "Presets"), name));
            Env.Settings.Remove("PresetKeys", name);
            Env.Settings.Save();
            ApplyHotkeys();
        }

        public static void SetHotkey(string path, Hotkey key)
        {
            var name = System.IO.Path.GetFileName(path);
            if (key.IsEmpty) Env.Settings.Remove("PresetKeys", name);
            else
            {
                // A key can only belong to one preset.
                foreach (var other in Env.Settings.Keys("PresetKeys").ToList())
                    if (Hotkey.Parse(Env.Settings.Get("PresetKeys", other)).ToReShade() == key.ToReShade())
                        Env.Settings.Remove("PresetKeys", other);
                Env.Settings.Set("PresetKeys", name, key.ToReShade());
            }
            Env.Settings.Save();
            ApplyHotkeys();
        }

        /// <summary>Pushes preset hotkeys into ReShade.ini.</summary>
        public static void ApplyHotkeys()
        {
            if (Env.FiveMApp == null) return;
            SyncToggles();
            var items = Env.Settings.Keys("PresetKeys")
                .Select(n => (key: Hotkey.Parse(Env.Settings.Get("PresetKeys", n)), path: System.IO.Path.Combine(Dir, n)))
                .Where(x => File.Exists(x.path))
                .ToArray();
            ReShadeManager.SetPresetShortcuts(items);
        }
    }
}
