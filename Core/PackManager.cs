using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Clarity.Core
{
    public sealed class PackInfo
    {
        public string Id { get; set; }
        public string Dir { get; set; }
        public string Name { get; set; }
        public bool Enabled { get; set; }
        public bool NeedsReapply { get; set; }
        public List<string> Files { get; set; } = new List<string>(); // relative to FiveM.app, e.g. citizen\common\data\visualsettings.dat

        public string Detail =>
            $"{Files.Count} file{(Files.Count == 1 ? "" : "s")}  ·  " +
            string.Join(", ", Files.Select(f => f.Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase));
        public string StatusText => !Enabled ? "Off" : NeedsReapply ? "Needs re-apply (FiveM updated)" : "On";
        public string StatusColor => !Enabled ? "#9AA3B2" : NeedsReapply ? "#FFB547" : "#3DDC97";
    }

    /// <summary>
    /// FPS / graphics packs: files for FiveM.app\citizen and FiveM.app\mods.
    /// Each pack's files are stored by Clarity; turning a pack on backs up the originals,
    /// turning it off restores them.
    /// </summary>
    public static class PackManager
    {
        public static readonly string Root = Path.Combine(Env.DataDir, "Packs");
        static readonly string[] Blocked = { ".dll", ".exe", ".asi", ".bat", ".cmd", ".ps1", ".vbs", ".scr" };

        static string FilesDir(string packDir) => Path.Combine(packDir, "files");
        static string BackupDir(string packDir) => Path.Combine(packDir, "backup");
        static Ini Meta(string packDir) => new Ini(Path.Combine(packDir, "pack.ini"));

        public static List<PackInfo> List()
        {
            Directory.CreateDirectory(Root);
            var list = new List<PackInfo>();
            foreach (var d in Directory.GetDirectories(Root))
            {
                var meta = Meta(d);
                var fd = FilesDir(d);
                if (!Directory.Exists(fd)) continue;
                var files = Directory.GetFiles(fd, "*", SearchOption.AllDirectories)
                                     .Select(f => f.Substring(fd.Length + 1)).ToList();
                var p = new PackInfo
                {
                    Id = Path.GetFileName(d),
                    Dir = d,
                    Name = meta.Get("Pack", "Name", Path.GetFileName(d)),
                    Enabled = meta.GetBool("Pack", "Enabled"),
                    Files = files,
                };
                if (p.Enabled && Env.FiveMApp != null)
                    p.NeedsReapply = files.Any(f => !Same(Path.Combine(fd, f), Path.Combine(Env.FiveMApp, f)));
                list.Add(p);
            }
            return list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static bool Same(string a, string b)
        {
            if (!File.Exists(b)) return false;
            var fa = new FileInfo(a); var fb = new FileInfo(b);
            return fa.Length == fb.Length && fa.LastWriteTimeUtc == fb.LastWriteTimeUtc;
        }

        /// <summary>Maps a path inside a pack to where it belongs in FiveM.app, or null to skip it.</summary>
        static string Map(string entryPath)
        {
            var parts = entryPath.Replace('/', '\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return null;
            var name = parts[parts.Length - 1];
            if (Blocked.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase))) return null; // never install code
            int i = Array.FindIndex(parts, s => s.Equals("citizen", StringComparison.OrdinalIgnoreCase) || s.Equals("mods", StringComparison.OrdinalIgnoreCase));
            if (i >= 0 && i < parts.Length - 1)
                return parts[i].ToLowerInvariant() + "\\" + string.Join("\\", parts.Skip(i + 1));
            if (name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)) return "mods\\" + name;
            return null;
        }

        /// <summary>Imports a pack from a .zip or a folder. Returns the new pack's info.</summary>
        public static PackInfo Import(string source)
        {
            Directory.CreateDirectory(Root);
            var name = Path.GetFileNameWithoutExtension(source.TrimEnd('\\'));
            var dir = Env.Unique(Root, Env.SafeName(name));
            var fd = FilesDir(dir);
            int count = 0;
            try
            {
                if (Directory.Exists(source))
                {
                    foreach (var f in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                    {
                        var rel = Map(f.Substring(source.TrimEnd('\\').Length + 1));
                        if (rel == null) continue;
                        var dest = Env.SafeJoin(fd, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        File.Copy(f, dest, true);
                        count++;
                    }
                }
                else
                {
                    using (var zip = ZipFile.OpenRead(source))
                        foreach (var e in zip.Entries.Where(e => e.Name.Length > 0))
                        {
                            var rel = Map(e.FullName);
                            if (rel == null) continue;
                            var dest = Env.SafeJoin(fd, rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            e.ExtractToFile(dest, true);
                            count++;
                        }
                }
                if (count == 0)
                    throw new UserError("That doesn't look like a FiveM pack. Clarity looks for a \"citizen\" or \"mods\" folder, or .rpf files.");
            }
            catch
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                throw;
            }
            var meta = Meta(dir);
            meta.Set("Pack", "Name", name);
            meta.Set("Pack", "Enabled", "0");
            meta.Set("Pack", "Source", source);
            meta.Save();
            return List().First(p => p.Dir == dir);
        }

        public static void Enable(PackInfo pack)
        {
            if (Env.FiveMApp == null) throw new UserError("Set your FiveM folder on the Home page first.");
            Env.RequireGameClosed("turn packs on or off");

            // Two packs can't both own the same game file.
            var clash = List().Where(p => p.Enabled && p.Id != pack.Id)
                              .SelectMany(p => p.Files.Intersect(pack.Files, StringComparer.OrdinalIgnoreCase).Select(f => (p.Name, f)))
                              .FirstOrDefault();
            if (clash.f != null)
                throw new UserError($"\"{clash.Name}\" already changes {clash.f}. Turn that pack off first.");

            var fd = FilesDir(pack.Dir);
            var bd = BackupDir(pack.Dir);
            foreach (var rel in pack.Files)
            {
                var src = Path.Combine(fd, rel);
                var dest = Path.Combine(Env.FiveMApp, rel);
                if (File.Exists(dest))
                {
                    var bak = Path.Combine(bd, rel);
                    bool same = Same(src, dest);
                    // Back up the game's current file: always when it differs (this also refreshes the
                    // backup after a FiveM update), and once when it's identical but isn't ours yet.
                    if (!same || (!pack.Enabled && !File.Exists(bak)))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(bak));
                        File.Copy(dest, bak, true);
                    }
                    if (same) continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(src, dest, true);
            }
            var meta = Meta(pack.Dir);
            meta.Set("Pack", "Enabled", "1");
            meta.Save();
        }

        public static void Disable(PackInfo pack)
        {
            if (Env.FiveMApp == null) throw new UserError("Set your FiveM folder on the Home page first.");
            Env.RequireGameClosed("turn packs on or off");
            var bd = BackupDir(pack.Dir);
            foreach (var rel in pack.Files)
            {
                var dest = Path.Combine(Env.FiveMApp, rel);
                var bak = Path.Combine(bd, rel);
                if (File.Exists(bak)) { File.Copy(bak, dest, true); File.Delete(bak); }
                else if (File.Exists(dest)) File.Delete(dest); // the pack added this file
            }
            var meta = Meta(pack.Dir);
            meta.Set("Pack", "Enabled", "0");
            meta.Save();
        }

        public static void Remove(PackInfo pack)
        {
            if (pack.Enabled) Disable(pack);
            Directory.Delete(pack.Dir, true);
        }
    }
}
