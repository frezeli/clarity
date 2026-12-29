using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Clarity.Core
{
    /// <summary>Installs, updates and configures ReShade inside FiveM.app\plugins.</summary>
    public static class ReShadeManager
    {
        public static string DllPath => Path.Combine(Env.Plugins, "dxgi.dll");
        public static string IniPath => Path.Combine(Env.Plugins, "ReShade.ini");

        public static Ini LoadIni() => new Ini(IniPath);

        /// <summary>Installed ReShade version, or null if missing / not ReShade.</summary>
        public static Version InstalledVersion()
        {
            if (Env.FiveMApp == null || !File.Exists(DllPath)) return null;
            var vi = FileVersionInfo.GetVersionInfo(DllPath);
            if (vi.ProductName == null || vi.ProductName.IndexOf("ReShade", StringComparison.OrdinalIgnoreCase) < 0) return null;
            return new Version(vi.FileMajorPart, vi.FileMinorPart, vi.FileBuildPart);
        }

        /// <summary>A dxgi.dll that isn't ReShade (some other mod) is in the way.</summary>
        public static bool ForeignDllPresent() => Env.FiveMApp != null && File.Exists(DllPath) && InstalledVersion() == null;

        public static async Task<Version> LatestVersion()
        {
            var html = await Env.Http.GetStringAsync("https://reshade.me/");
            var m = Regex.Match(html, @"ReShade_Setup_(\d+\.\d+\.\d+)\.exe");
            if (!m.Success) throw new UserError("Couldn't read the latest ReShade version from reshade.me.");
            return Version.Parse(m.Groups[1].Value);
        }

        public static async Task Install(IProgress<string> progress)
        {
            if (Env.FiveMApp == null) throw new UserError("Set your FiveM folder first.");
            Env.RequireGameClosed("install ReShade");

            progress.Report("Checking the latest ReShade version…");
            var v = await LatestVersion();
            progress.Report($"Downloading ReShade {v} from reshade.me…");
            var setup = await Env.Http.GetByteArrayAsync($"https://reshade.me/downloads/ReShade_Setup_{v}.exe");

            progress.Report("Extracting…");
            var dll = ExtractDll(setup);

            Directory.CreateDirectory(Env.Plugins);
            if (File.Exists(DllPath))
            {
                // Keep whatever was there (old ReShade or another dxgi mod) so it can be restored.
                Directory.CreateDirectory(Env.BackupDir);
                File.Copy(DllPath, Path.Combine(Env.BackupDir, $"dxgi_{DateTime.Now:yyyyMMdd_HHmmss}.dll"), true);
            }
            var tmp = DllPath + ".clarity-new";
            File.WriteAllBytes(tmp, dll);
            if (File.Exists(DllPath)) File.Delete(DllPath);
            File.Move(tmp, DllPath);

            bool fresh = !File.Exists(IniPath);
            EnsureConfig(fresh);

            if (fresh)
            {
                // A fresh install gets ReShade's required standard effects, same as the official installer.
                var pkgs = await ShaderManager.Packages();
                foreach (var p in pkgs.Where(p => p.Required)) await ShaderManager.InstallPackage(p, progress);
            }
            progress.Report($"ReShade {v} installed.");
        }

        /// <summary>Pulls ReShade64.dll out of the zip that's embedded in the official setup .exe.</summary>
        internal static byte[] ExtractDll(byte[] exe)
        {
            // End-of-central-directory record: PK\5\6. Scan from the end (a code signature follows the zip).
            for (int i = exe.Length - 22; i >= 0; i--)
            {
                if (exe[i] != 0x50 || exe[i + 1] != 0x4B || exe[i + 2] != 5 || exe[i + 3] != 6) continue;
                long cdSize = BitConverter.ToUInt32(exe, i + 12);
                long cdOffset = BitConverter.ToUInt32(exe, i + 16);
                long zipStart = i - cdSize - cdOffset;
                if (zipStart < 0) continue;
                int end = i + 22 + BitConverter.ToUInt16(exe, i + 20);
                if (end > exe.Length) continue;
                try
                {
                    using (var ms = new MemoryStream(exe, (int)zipStart, end - (int)zipStart))
                    using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                    {
                        var e = zip.GetEntry("ReShade64.dll");
                        if (e == null) continue;
                        using (var s = e.Open())
                        using (var o = new MemoryStream())
                        {
                            s.CopyTo(o);
                            return o.ToArray();
                        }
                    }
                }
                catch (InvalidDataException) { /* false match, keep scanning */ }
            }
            throw new UserError("The ReShade download didn't contain ReShade64.dll. The setup format may have changed.");
        }

        /// <summary>Moves dxgi.dll into Clarity's backup folder. Presets and shaders are kept.</summary>
        public static void Uninstall()
        {
            Env.RequireGameClosed("remove ReShade");
            if (!File.Exists(DllPath)) return;
            Directory.CreateDirectory(Env.BackupDir);
            var dest = Path.Combine(Env.BackupDir, $"dxgi_removed_{DateTime.Now:yyyyMMdd_HHmmss}.dll");
            File.Move(DllPath, dest);
        }

        /// <summary>Makes sure ReShade can find Clarity's shader + texture and has sane defaults.</summary>
        public static void EnsureConfig(bool fresh = false)
        {
            var ini = LoadIni();
            EnsureSearchPath(ini, "EffectSearchPaths", @".\reshade-shaders\Shaders\**");
            EnsureSearchPath(ini, "TextureSearchPaths", @".\reshade-shaders\Textures\**");
            if (fresh)
            {
                ini.Set("INPUT", "KeyOverlay", "36,0,0,0");       // Home opens the ReShade menu
                ini.Set("INPUT", "KeyReload", "0,0,0,0");
                ini.Set("OVERLAY", "TutorialProgress", "4");        // skip the first-run tutorial
                ini.Set("GENERAL", "PerformanceMode", "1");
                var shots = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Clarity");
                ini.Set("SCREENSHOT", "SavePath", shots);
            }
            ini.Save();
        }

        static void EnsureSearchPath(Ini ini, string key, string path)
        {
            var list = Ini.List(ini.Get("GENERAL", key));
            if (!list.Any(p => p.Replace("/", "\\").IndexOf(path.Substring(2, path.Length - 5), StringComparison.OrdinalIgnoreCase) >= 0))
            {
                list.Add(path);
                ini.Set("GENERAL", key, string.Join(",", list));
            }
        }

        /// <summary>Absolute path of ReShade's active preset, or null.</summary>
        public static string ActivePreset()
        {
            if (Env.FiveMApp == null || !File.Exists(IniPath)) return null;
            var p = LoadIni().Get("GENERAL", "PresetPath");
            if (string.IsNullOrWhiteSpace(p)) return null;
            return Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(Env.Plugins, p));
        }

        public static void SetActivePreset(string path)
        {
            var ini = LoadIni();
            ini.Set("GENERAL", "PresetPath", path);
            ini.Save();
        }

        /// <summary>Key ReShade uses to open its menu, as "vk,ctrl,shift,alt".</summary>
        public static Hotkey OverlayKey()
        {
            if (Env.FiveMApp == null || !File.Exists(IniPath)) return Hotkey.Parse("36,0,0,0");
            return Hotkey.Parse(LoadIni().Get("INPUT", "KeyOverlay") ?? "36,0,0,0");
        }

        public static void SetOverlayKey(Hotkey k)
        {
            var ini = LoadIni();
            ini.Set("INPUT", "KeyOverlay", k.ToReShade());
            ini.Save();
        }

        /// <summary>
        /// Turning a preset off with its hotkey relies on ReShade saving the change into the preset,
        /// and on it still loading the effects that are off.
        /// </summary>
        public static void EnsureToggleSettings()
        {
            var ini = LoadIni();
            ini.Set("OVERLAY", "AutoSavePreset", "1");
            ini.Set("GENERAL", "SkipLoadingDisabledEffects", "0");
            ini.Save();
        }

        /// <summary>Writes ReShade's built-in "press key → load preset" shortcuts.</summary>
        public static void SetPresetShortcuts((Hotkey key, string path)[] shortcuts)
        {
            var ini = LoadIni();
            var used = shortcuts.Where(s => !s.key.IsEmpty).ToArray();
            ini.Set("GENERAL", "PresetShortcutKeys", string.Join(",", used.Select(s => s.key.ToReShade())));
            ini.Set("GENERAL", "PresetShortcutPaths", string.Join(",", used.Select(s => s.path)));
            ini.Save();
        }
    }
}
