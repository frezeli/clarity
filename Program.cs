using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ClarityToggle
{
    /// <summary>
    /// No window and nothing left running: set the key up, say what happened, exit.
    /// Drag a FiveM.app folder onto the exe if FiveM isn't in the usual place.
    /// </summary>
    static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

        const uint Info = 0x40, Warning = 0x30;

        [STAThread]
        static void Main(string[] args)
        {
            try
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var clarity = Path.Combine(local, "Clarity");
                var app = args.Length > 0 ? args[0]
                    : new Ini(Path.Combine(clarity, "settings.ini")).Get("General", "FiveMApp")
                      ?? Path.Combine(local, "FiveM", "FiveM.app");
                var plugins = Path.Combine(app, "plugins");

                if (!File.Exists(Path.Combine(plugins, "ReShade.ini")) || !File.Exists(Path.Combine(plugins, "dxgi.dll")))
                {
                    Show("ReShade wasn't found in:\n" + plugins + "\n\nInstall ReShade first, or drag your FiveM.app folder onto this program.", Warning);
                    return;
                }
                // ReShade writes its files back while the game runs, which would undo the changes.
                if (Process.GetProcesses().Any(p => p.ProcessName.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase)))
                {
                    Show("Close FiveM first, then run this again.", Warning);
                    return;
                }

                var setup = new Setup(plugins, clarity, Path.Combine(local, "ClarityToggle", "Backup", DateTime.Now.ToString("yyyyMMdd-HHmmss")));
                setup.Run();

                var key = KeyName(setup.Key);
                Show((setup.Changed ? "Done." : "Already set up. Nothing was changed.") +
                     "\n\nIn game, press " + key + " to turn your preset off, and press it again to turn it on." +
                     "\nPreset: " + Path.GetFileNameWithoutExtension(setup.PresetPath) +
                     "\n\nYou don't need to keep this program open or run it again." +
                     (setup.Changed ? "\n\nBackups: " + setup.BackupDir : ""), Info);
            }
            catch (Exception e)
            {
                Show("Something went wrong:\n" + e.Message, Warning);
            }
        }

        static void Show(string text, uint icon) => MessageBoxW(IntPtr.Zero, text, "Clarity Toggle", icon);

        static string KeyName(string key)
        {
            var p = key.Split(',').Select(x => int.TryParse(x.Trim(), out var v) ? v : 0).ToArray();
            string[] named = { "Page Up", "Page Down", "End", "Home" };
            int vk = p[0];
            var name = vk >= 33 && vk <= 36 ? named[vk - 33]
                : vk == 45 ? "Insert"
                : vk == 46 ? "Delete"
                : vk >= 112 && vk <= 135 ? "F" + (vk - 111)
                : vk >= 96 && vk <= 105 ? "Num " + (vk - 96)
                : (vk >= 48 && vk <= 57) || (vk >= 65 && vk <= 90) ? ((char)vk).ToString()
                : "your hotkey (key code " + vk + ")";
            return (p.Length > 1 && p[1] != 0 ? "Ctrl + " : "") + (p.Length > 2 && p[2] != 0 ? "Shift + " : "") +
                   (p.Length > 3 && p[3] != 0 ? "Alt + " : "") + name;
        }
    }
}
