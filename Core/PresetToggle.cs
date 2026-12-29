using System;
using System.Collections.Generic;
using System.Linq;

namespace Clarity.Core
{
    /// <summary>
    /// "Press the preset's hotkey again to turn it off". ReShade's preset shortcuts only load a preset,
    /// but every effect in a preset can have its own on/off key. Giving a preset's effects the preset's
    /// hotkey makes ReShade flip them when that key is pressed while the preset is loaded. ReShade saves
    /// the result into the preset, so the preset stays off until the key is pressed again.
    /// Clarity's crosshair never gets the key, so it stays on.
    /// </summary>
    public static class PresetToggle
    {
        // ReShade keeps keys it doesn't know when it saves a preset, so Clarity's notes survive.
        const string Marker = "ClarityPresetKey";  // the hotkey Clarity gave this preset's effects
        const string OwnKey = "ClarityOwnKey";     // an effect's own toggle key, to put back later

        sealed class State
        {
            public List<string> Enabled, Keyed;
            /// <summary>The hotkey's effects are all off: the preset was turned off in game.</summary>
            public bool Off => Keyed.Count > 0 && !Keyed.Any(k => Enabled.Contains(k, StringComparer.OrdinalIgnoreCase));
        }

        static bool IsCrosshair(string technique) =>
            technique.Equals(CrosshairManager.Technique, StringComparison.OrdinalIgnoreCase) ||
            CrosshairManager.Technique.StartsWith(technique + "@", StringComparison.OrdinalIgnoreCase);

        static State Read(Ini preset)
        {
            var key = preset.Get("", Marker);
            return new State
            {
                Enabled = Ini.List(preset.Get("", "Techniques")).Where(t => !IsCrosshair(t)).ToList(),
                Keyed = key == null ? new List<string>() : preset.Keys("")
                    .Where(k => k.StartsWith("Key", StringComparison.OrdinalIgnoreCase) && preset.Get("", k) == key)
                    .Select(k => k.Substring(3))
                    .Where(t => !IsCrosshair(t))
                    .ToList(),
            };
        }

        public static bool IsOff(Ini preset) => Read(preset).Off;

        /// <summary>The preset's effects, including ones currently turned off with the hotkey.</summary>
        public static List<string> Techniques(Ini preset)
        {
            var s = Read(preset);
            return s.Off ? s.Enabled.Union(s.Keyed, StringComparer.OrdinalIgnoreCase).ToList() : s.Enabled;
        }

        /// <summary>Turns a preset that was switched off in game back on. Returns true if it changed.</summary>
        public static bool TurnOn(Ini preset)
        {
            var s = Read(preset);
            if (!s.Off) return false;
            var all = Ini.List(preset.Get("", "Techniques"));
            all.InsertRange(0, s.Keyed);
            preset.Set("", "Techniques", string.Join(",", all));
            return true;
        }

        /// <summary>
        /// Makes the preset's effects follow <paramref name="key"/> ("vk,ctrl,shift,alt"), or none when
        /// it's null. Returns false when there was nothing to do.
        /// </summary>
        public static bool Sync(Ini preset, string key)
        {
            if (key == null && preset.Get("", Marker) == null) return false;
            var s = Read(preset);

            // Stay off only if it's cleanly off. Otherwise turn it on, so the key can't half-flip it.
            bool newEffects = s.Enabled.Except(s.Keyed, StringComparer.OrdinalIgnoreCase).Any();
            if (s.Off && (key == null || newEffects)) TurnOn(preset);
            var members = Techniques(preset);

            foreach (var t in s.Keyed)
            {
                var own = preset.Get("", OwnKey + t);
                if (own == null) preset.Remove("", "Key" + t);
                else preset.Set("", "Key" + t, own);
                preset.Remove("", OwnKey + t);
            }

            if (key == null) preset.Remove("", Marker);
            else
            {
                preset.Set("", Marker, key);
                foreach (var t in members)
                {
                    var own = preset.Get("", "Key" + t);
                    if (own != null && own != key) preset.Set("", OwnKey + t, own);
                    preset.Set("", "Key" + t, key);
                }
            }
            return true;
        }
    }
}
