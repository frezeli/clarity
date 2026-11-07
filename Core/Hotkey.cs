using System.Linq;
using System.Windows.Input;

namespace Clarity.Core
{
    /// <summary>A key + modifiers in ReShade's "vk,ctrl,shift,alt" format.</summary>
    public struct Hotkey
    {
        public int Vk;
        public bool Ctrl, Shift, Alt;

        public bool IsEmpty => Vk == 0;

        public static Hotkey Parse(string s)
        {
            var p = (s ?? "").Split(',').Select(x => int.TryParse(x.Trim(), out var v) ? v : 0).ToArray();
            return new Hotkey
            {
                Vk = p.Length > 0 ? p[0] : 0,
                Ctrl = p.Length > 1 && p[1] != 0,
                Shift = p.Length > 2 && p[2] != 0,
                Alt = p.Length > 3 && p[3] != 0,
            };
        }

        public string ToReShade() => $"{Vk},{(Ctrl ? 1 : 0)},{(Shift ? 1 : 0)},{(Alt ? 1 : 0)}";

        public static Hotkey FromKeyEvent(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var m = Keyboard.Modifiers;
            return new Hotkey
            {
                Vk = KeyInterop.VirtualKeyFromKey(key),
                Ctrl = (m & ModifierKeys.Control) != 0,
                Shift = (m & ModifierKeys.Shift) != 0,
                Alt = (m & ModifierKeys.Alt) != 0,
            };
        }

        public static bool IsModifierOnly(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            return key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift || key == Key.RightShift ||
                   key == Key.LeftAlt || key == Key.RightAlt || key == Key.LWin || key == Key.RWin;
        }

        public override string ToString()
        {
            if (IsEmpty) return "Not set";
            var name = KeyInterop.KeyFromVirtualKey(Vk).ToString();
            if (name.StartsWith("D") && name.Length == 2) name = name.Substring(1);
            if (name.StartsWith("NumPad")) name = "Num " + name.Substring(6);
            return (Ctrl ? "Ctrl + " : "") + (Shift ? "Shift + " : "") + (Alt ? "Alt + " : "") + name;
        }
    }
}
