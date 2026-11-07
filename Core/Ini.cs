using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Clarity.Core
{
    /// <summary>
    /// Line-preserving INI editor. ReShade presets keep keys before the first [section],
    /// so the "" section means "top of file". Unknown lines and ordering are kept intact.
    /// </summary>
    public sealed class Ini
    {
        readonly List<string> _lines;
        public string FilePath { get; }

        public Ini(string path)
        {
            FilePath = path;
            _lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
        }

        public static string Inv(double v) => v.ToString("0.000000", CultureInfo.InvariantCulture);

        static bool IsHeader(string line, out string name)
        {
            var t = line.Trim();
            if (t.Length > 1 && t[0] == '[' && t[t.Length - 1] == ']') { name = t.Substring(1, t.Length - 2); return true; }
            name = null; return false;
        }

        // Returns [start, end) of the body lines of a section; start=-1 when missing.
        (int start, int end) Body(string section)
        {
            if (string.IsNullOrEmpty(section))
            {
                int e = _lines.FindIndex(l => IsHeader(l, out _));
                return (0, e < 0 ? _lines.Count : e);
            }
            for (int i = 0; i < _lines.Count; i++)
            {
                if (IsHeader(_lines[i], out var n) && n.Equals(section, StringComparison.OrdinalIgnoreCase))
                {
                    int j = i + 1;
                    while (j < _lines.Count && !IsHeader(_lines[j], out _)) j++;
                    return (i + 1, j);
                }
            }
            return (-1, -1);
        }

        int FindKey(string section, string key)
        {
            var (s, e) = Body(section);
            if (s < 0) return -1;
            for (int i = s; i < e; i++)
            {
                int eq = _lines[i].IndexOf('=');
                if (eq > 0 && _lines[i].Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        public string Get(string section, string key, string def = null)
        {
            int i = FindKey(section, key);
            if (i < 0) return def;
            var l = _lines[i];
            return l.Substring(l.IndexOf('=') + 1).Trim();
        }

        public int GetInt(string section, string key, int def = 0) =>
            int.TryParse(Get(section, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;

        public double GetDouble(string section, string key, double def = 0) =>
            double.TryParse(Get(section, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;

        public bool GetBool(string section, string key, bool def = false)
        {
            var v = Get(section, key);
            return v == null ? def : v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public void Set(string section, string key, string value)
        {
            int i = FindKey(section, key);
            if (i >= 0) { _lines[i] = key + "=" + value; return; }
            var (s, e) = Body(section);
            if (s < 0)
            {
                if (_lines.Count > 0 && _lines[_lines.Count - 1].Trim().Length > 0) _lines.Add("");
                _lines.Add("[" + section + "]");
                _lines.Add(key + "=" + value);
                return;
            }
            // Insert after the last non-blank line of the section body.
            int at = e;
            while (at > s && _lines[at - 1].Trim().Length == 0) at--;
            _lines.Insert(at, key + "=" + value);
        }

        public void Remove(string section, string key)
        {
            int i = FindKey(section, key);
            if (i >= 0) _lines.RemoveAt(i);
        }

        public IEnumerable<string> Keys(string section)
        {
            var (s, e) = Body(section);
            if (s < 0) yield break;
            for (int i = s; i < e; i++)
            {
                int eq = _lines[i].IndexOf('=');
                if (eq > 0) yield return _lines[i].Substring(0, eq).Trim();
            }
        }

        public IEnumerable<string> Sections()
        {
            foreach (var l in _lines) if (IsHeader(l, out var n)) yield return n;
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, string.Join("\r\n", _lines) + "\r\n", new UTF8Encoding(false));
        }

        /// <summary>Splits a ReShade comma list ("a,b,c").</summary>
        public static List<string> List(string v) =>
            (v ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
    }
}
