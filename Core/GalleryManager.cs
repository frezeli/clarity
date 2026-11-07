using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Clarity.Core
{
    [DataContract]
    public sealed class GalleryIndex
    {
        [DataMember(Name = "version")] public int Version { get; set; }
        [DataMember(Name = "items")] public List<GalleryItem> Items { get; set; }
    }

    [DataContract]
    public sealed class GalleryItem
    {
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "type")] public string Type { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "author")] public string Author { get; set; }
        [DataMember(Name = "description")] public string Description { get; set; }
        [DataMember(Name = "license")] public string License { get; set; }
        [DataMember(Name = "file")] public string File { get; set; }
        [DataMember(Name = "sha256")] public string Sha256 { get; set; }
        [DataMember(Name = "size")] public long Size { get; set; }
        [DataMember(Name = "preview")] public string Preview { get; set; }
        [DataMember(Name = "tags")] public string[] Tags { get; set; }
        [DataMember(Name = "warning")] public string Warning { get; set; }

        // ---- filled in by Clarity, used by the UI ----
        public string FileUrl { get; set; }
        public string PreviewUrl { get; set; }
        public bool Installed { get; set; }

        public string TypeLabel => Type == "preset" ? "Preset" : Type == "crosshair" ? "Crosshair" : "FPS pack";
        public string ByLine => $"{TypeLabel}  ·  by {Author ?? "unknown"}" + (string.IsNullOrEmpty(License) ? "" : $"  ·  {License}");
        public string TagText => Tags == null || Tags.Length == 0 ? "" : string.Join("  ", Tags.Select(t => "#" + t));
        public string ButtonText => Installed ? "Installed ✓" : "Install";
        public bool HasWarning => !string.IsNullOrEmpty(Warning);
        public bool IsCrosshair => Type == "crosshair";
    }

    /// <summary>
    /// The online gallery: a JSON catalogue (gallery/index.json in the Clarity GitHub repo) of presets,
    /// crosshairs and FPS packs. Every file is checked against its sha256 before it's installed.
    /// </summary>
    public static class GalleryManager
    {
        public const string DefaultSource = "https://raw.githubusercontent.com/frezeli/clarity/main/gallery/";

        /// <summary>Gallery base: an https URL or (for testing) a local folder. Override in settings.ini [Gallery] Source=.</summary>
        public static string Source
        {
            get
            {
                var s = Env.Settings.Get("Gallery", "Source");
                if (string.IsNullOrWhiteSpace(s)) s = DefaultSource;
                if (s.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !s.EndsWith("/")) s += "/";
                return s;
            }
        }

        static bool IsLocal(string src) => !src.StartsWith("http", StringComparison.OrdinalIgnoreCase);

        static async Task<byte[]> Fetch(string url)
        {
            if (IsLocal(url)) return File.ReadAllBytes(url);
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new UserError("Gallery downloads must use https.");
            return await Env.Http.GetByteArrayAsync(url);
        }

        /// <summary>Resolves a gallery-relative path (or a full https URL) to something Fetch can read.</summary>
        static string Resolve(string src, string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            if (file.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return file;
            if (file.Contains("..") || file.StartsWith("/") || file.Contains(":")) return null; // stay inside the gallery
            if (IsLocal(src)) return Path.Combine(src, file.Replace('/', '\\'));
            return src + string.Join("/", file.Split('/').Select(Uri.EscapeDataString));
        }

        public static async Task<List<GalleryItem>> Load()
        {
            var src = Source;
            byte[] json;
            try { json = await Fetch(IsLocal(src) ? Path.Combine(src, "index.json") : src + "index.json"); }
            catch (UserError) { throw; }
            catch (Exception) { throw new UserError("Couldn't reach the gallery. Check your connection and press Refresh."); }

            GalleryIndex index;
            try
            {
                using (var ms = new MemoryStream(json))
                    index = (GalleryIndex)new DataContractJsonSerializer(typeof(GalleryIndex)).ReadObject(ms);
            }
            catch { throw new UserError("The gallery list couldn't be read. It may be mid-update; try again in a minute."); }

            var items = new List<GalleryItem>();
            foreach (var it in index?.Items ?? new List<GalleryItem>())
            {
                if (string.IsNullOrEmpty(it.Id) || string.IsNullOrEmpty(it.Name)) continue;
                if (it.Type != "preset" && it.Type != "crosshair" && it.Type != "pack") continue;
                if (string.IsNullOrEmpty(it.Sha256)) continue; // unverifiable items are never shown
                it.FileUrl = Resolve(src, it.File);
                if (it.FileUrl == null) continue;
                it.PreviewUrl = Resolve(src, it.Preview);
                it.Installed = Env.Settings.Get("GalleryInstalled", it.Id) == it.Sha256;
                items.Add(it);
            }
            return items;
        }

        /// <summary>
        /// Downloads an item, verifies its sha256 and saves it into a fresh temp folder under its own file name.
        /// Returns the local path; the caller hands it to the right importer.
        /// </summary>
        public static async Task<string> Download(GalleryItem item, IProgress<string> progress)
        {
            progress.Report($"Downloading {item.Name}…");
            var bytes = await Fetch(item.FileUrl);
            string hash;
            using (var sha = SHA256.Create()) hash = string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
            if (!hash.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new UserError($"\"{item.Name}\" didn't match its checksum, so it wasn't installed. The gallery may be mid-update; try again later.");

            var name = Env.SafeName(Path.GetFileName(Uri.UnescapeDataString(item.File.Split('/').Last())));
            var ext = Path.GetExtension(name).ToLowerInvariant();
            var allowed = item.Type == "preset" ? new[] { ".ini", ".txt", ".zip" }
                        : item.Type == "crosshair" ? new[] { ".png" }
                        : new[] { ".zip" };
            if (!allowed.Contains(ext)) throw new UserError($"\"{item.Name}\" has an unexpected file type ({ext}).");

            var dir = Path.Combine(Path.GetTempPath(), "Clarity", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, name);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        public static void MarkInstalled(GalleryItem item)
        {
            Env.Settings.Set("GalleryInstalled", item.Id, item.Sha256);
            Env.Settings.Save();
        }
    }
}
