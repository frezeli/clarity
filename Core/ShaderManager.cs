using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;

namespace Clarity.Core
{
    public sealed class EffectPackage
    {
        public string Name, Description, InstallPath, TextureInstallPath, DownloadUrl;
        public bool Required;
        public HashSet<string> EffectFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> DenyEffectFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public override string ToString() => Name;
    }

    /// <summary>
    /// Finds and installs official ReShade shader repositories using ReShade's own package list
    /// (the same list the official installer uses).
    /// </summary>
    public static class ShaderManager
    {
        const string PackageListUrl = "https://raw.githubusercontent.com/crosire/reshade-shaders/list/EffectPackages.ini";
        static List<EffectPackage> _cache;

        public static async Task<List<EffectPackage>> Packages()
        {
            if (_cache != null) return _cache;
            var text = await Env.Http.GetStringAsync(PackageListUrl);
            var tmp = Path.Combine(Path.GetTempPath(), "clarity_packages.ini");
            File.WriteAllText(tmp, text);
            var ini = new Ini(tmp);
            var list = new List<EffectPackage>();
            foreach (var s in ini.Sections())
            {
                var url = ini.Get(s, "DownloadUrl");
                if (string.IsNullOrEmpty(url)) continue;
                var p = new EffectPackage
                {
                    Name = ini.Get(s, "PackageName") ?? s,
                    Description = ini.Get(s, "PackageDescription") ?? "",
                    InstallPath = ini.Get(s, "InstallPath") ?? @".\reshade-shaders\Shaders",
                    TextureInstallPath = ini.Get(s, "TextureInstallPath") ?? @".\reshade-shaders\Textures",
                    DownloadUrl = url,
                    Required = ini.GetBool(s, "Required"),
                };
                foreach (var f in Ini.List(ini.Get(s, "EffectFiles"))) p.EffectFiles.Add(f);
                foreach (var f in Ini.List(ini.Get(s, "DenyEffectFiles"))) p.DenyEffectFiles.Add(f);
                list.Add(p);
            }
            File.Delete(tmp);
            return _cache = list;
        }

        /// <summary>All .fx file names currently installed (case-insensitive).</summary>
        public static HashSet<string> InstalledEffects()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Env.FiveMApp == null || !Directory.Exists(Env.ShaderRoot)) return set;
            foreach (var f in Directory.EnumerateFiles(Env.ShaderRoot, "*.fx", SearchOption.AllDirectories))
                set.Add(Path.GetFileName(f));
            return set;
        }

        /// <summary>Works out which packages provide the given missing effect files.</summary>
        public static async Task<(List<EffectPackage> packages, List<string> unknown)> Resolve(IEnumerable<string> missing)
        {
            var pkgs = await Packages();
            var need = new List<EffectPackage>();
            var unknown = new List<string>();
            foreach (var fx in missing.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (need.Any(p => p.EffectFiles.Contains(fx))) continue;
                var p = pkgs.FirstOrDefault(x => x.EffectFiles.Contains(fx));
                if (p != null) need.Add(p); else unknown.Add(fx);
            }
            return (need, unknown);
        }

        static string Resolve(string rel) =>
            Path.GetFullPath(Path.Combine(Env.Plugins, rel.TrimStart('.', '\\', '/')));

        public static async Task InstallPackage(EffectPackage pkg, IProgress<string> progress)
        {
            progress.Report($"Downloading {pkg.Name}…");
            var bytes = await Env.Http.GetByteArrayAsync(pkg.DownloadUrl);
            progress.Report($"Installing {pkg.Name}…");
            var shaderDest = Resolve(pkg.InstallPath);
            var texDest = Resolve(pkg.TextureInstallPath);
            using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
                ExtractShaderArchive(zip, shaderDest, texDest, pkg.DenyEffectFiles, overwrite: true);
        }

        /// <summary>
        /// Copies everything under a "Shaders" folder into shaderDest and "Textures" into texDest.
        /// Archives without those folders have their loose .fx/.fxh files copied instead.
        /// Returns the number of files written.
        /// </summary>
        public static int ExtractShaderArchive(ZipArchive zip, string shaderDest, string texDest,
                                               ISet<string> deny, bool overwrite)
        {
            int written = 0;
            bool hasShaderDir = zip.Entries.Any(e => Segments(e.FullName).Any(s => s.Equals("Shaders", StringComparison.OrdinalIgnoreCase)));
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue; // directory
                var parts = Segments(e.FullName);
                string dest = null;
                int si = Array.FindIndex(parts, s => s.Equals("Shaders", StringComparison.OrdinalIgnoreCase));
                int ti = Array.FindIndex(parts, s => s.Equals("Textures", StringComparison.OrdinalIgnoreCase));
                if (si >= 0 && (ti < 0 || si < ti))
                    dest = Env.SafeJoin(shaderDest, string.Join("\\", parts.Skip(si + 1)));
                else if (ti >= 0)
                    dest = Env.SafeJoin(texDest, string.Join("\\", parts.Skip(ti + 1)));
                else if (!hasShaderDir && (e.Name.EndsWith(".fx", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".fxh", StringComparison.OrdinalIgnoreCase)))
                    dest = Env.SafeJoin(shaderDest, e.Name);
                if (dest == null || (deny != null && deny.Contains(e.Name))) continue;
                if (!overwrite && File.Exists(dest)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                e.ExtractToFile(dest, true);
                written++;
            }
            return written;
        }

        static string[] Segments(string p) => p.Replace('\\', '/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
