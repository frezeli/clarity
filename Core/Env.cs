using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;

namespace Clarity.Core
{
    /// <summary>Paths, settings and shared helpers.</summary>
    public static class Env
    {
        // CLARITY_HOME lets testers point Clarity at a sandbox instead of the real data folder.
        public static readonly string DataDir =
            Environment.GetEnvironmentVariable("CLARITY_HOME") is string h && h.Length > 0 ? h
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clarity");

        public static Ini Settings { get; private set; }

        /// <summary>The FiveM.app folder, or null when FiveM was not found.</summary>
        public static string FiveMApp { get; private set; }

        public static string Plugins => Path.Combine(FiveMApp, "plugins");
        public static string ShaderRoot => Path.Combine(Plugins, "reshade-shaders");
        public static string ShadersDir => Path.Combine(ShaderRoot, "Shaders");
        public static string TexturesDir => Path.Combine(ShaderRoot, "Textures");
        public static string BackupDir => Path.Combine(DataDir, "Backup");

        static HttpClient _http;
        public static HttpClient Http
        {
            get
            {
                if (_http != null) return _http;
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
                _http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
                _http.DefaultRequestHeaders.UserAgent.ParseAdd("Clarity/0.1 (+https://github.com)");
                return _http;
            }
        }

        public static void Init()
        {
            Directory.CreateDirectory(DataDir);
            Settings = new Ini(Path.Combine(DataDir, "settings.ini"));
            FiveMApp = Detect();
        }

        static bool LooksLikeFiveMApp(string dir) =>
            !string.IsNullOrEmpty(dir) && Directory.Exists(dir) &&
            (File.Exists(Path.Combine(dir, "CitizenFX.ini")) || Directory.Exists(Path.Combine(dir, "citizen")));

        static string Detect()
        {
            var saved = Settings.Get("General", "FiveMApp");
            if (LooksLikeFiveMApp(saved)) return saved;
            // In a CLARITY_HOME sandbox, never fall back to the real FiveM install.
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLARITY_HOME"))) return null;
            var def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app");
            return LooksLikeFiveMApp(def) ? def : null;
        }

        /// <summary>Accepts FiveM.exe, its folder, or FiveM.app. Returns false if it isn't a FiveM install.</summary>
        public static bool SetFiveMLocation(string picked)
        {
            if (File.Exists(picked)) picked = Path.GetDirectoryName(picked);
            var app = picked.EndsWith("FiveM.app", StringComparison.OrdinalIgnoreCase) ? picked : Path.Combine(picked, "FiveM.app");
            if (!LooksLikeFiveMApp(app)) return false;
            FiveMApp = app;
            Settings.Set("General", "FiveMApp", app);
            Settings.Save();
            return true;
        }

        /// <summary>True while FiveM (launcher or game) is running.</summary>
        public static bool GameRunning() =>
            Process.GetProcesses().Any(p =>
            {
                try { return p.ProcessName.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            });

        public static void RequireGameClosed(string what)
        {
            if (GameRunning()) throw new UserError($"Close FiveM first, then {what}.");
        }

        /// <summary>Makes a safe file name from arbitrary text.</summary>
        public static string SafeName(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim().Length == 0 ? "Untitled" : s.Trim();
        }

        /// <summary>Returns a path in dir that doesn't exist yet, based on fileName.</summary>
        public static string Unique(string dir, string fileName)
        {
            var path = Path.Combine(dir, fileName);
            var stem = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            for (int i = 2; File.Exists(path) || Directory.Exists(path); i++)
                path = Path.Combine(dir, $"{stem} ({i}){ext}");
            return path;
        }

        /// <summary>Resolves a zip entry path under baseDir, rejecting entries that escape it.</summary>
        public static string SafeJoin(string baseDir, string relative)
        {
            var full = Path.GetFullPath(Path.Combine(baseDir, relative));
            var root = Path.GetFullPath(baseDir).TrimEnd('\\') + "\\";
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new UserError("The archive contains an unsafe path: " + relative);
            return full;
        }

        public static void OpenFolder(string dir)
        {
            Directory.CreateDirectory(dir);
            Process.Start("explorer.exe", "\"" + dir + "\"");
        }
    }

    /// <summary>An error whose message is safe and useful to show the user as-is.</summary>
    public sealed class UserError : Exception
    {
        public UserError(string message) : base(message) { }
    }
}
