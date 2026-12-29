using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ClarityToggle
{
    /// <summary>
    /// Line-preserving INI editor. ReShade presets keep keys before the first [section],
    /// so the "" section means "top of file". Unknown lines and ordering are kept intact.
    /// </summary>
    sealed class Ini
    {
        readonly List<string> _lines;
        public string FilePath { get; }
        public bool Changed { get; private set; }

        public Ini(string path)
        {
            FilePath = path;
            _lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
        }

        static bool IsHeader(string line, out string name)
        {
            var t = line.Trim();
            if (t.Length > 1 && t[0] == '[' && t[t.Length - 1] == ']') { name = t.Substring(1, t.Length - 2); return true; }
            name = null; return false;
        }

        // Returns [start, end) of the body lines of a section; start=-1 when missing.
        (int start, int end) Body(string section)
        {
            if (section.Length == 0)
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

        public string Get(string section, string key)
        {
            int i = FindKey(section, key);
            return i < 0 ? null : _lines[i].Substring(_lines[i].IndexOf('=') + 1).Trim();
        }

        public void Set(string section, string key, string value)
        {
            if (Get(section, key) == value) return;
            Changed = true;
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
            if (i < 0) return;
            _lines.RemoveAt(i);
            Changed = true;
        }

        public void RemoveSection(string section)
        {
            var (s, e) = Body(section);
            if (s < 1) return;
            _lines.RemoveRange(s - 1, e - s + 1);
            Changed = true;
        }

        public List<string> Keys(string section)
        {
            var (s, e) = Body(section);
            var keys = new List<string>();
            for (int i = Math.Max(s, 0); i < e; i++)
            {
                int eq = _lines[i].IndexOf('=');
                if (eq > 0) keys.Add(_lines[i].Substring(0, eq).Trim());
            }
            return keys;
        }

        public void Save() =>
            File.WriteAllText(FilePath, string.Join("\r\n", _lines) + "\r\n", new UTF8Encoding(false));

        /// <summary>Splits a ReShade comma list. ",," is ReShade's escape for a comma inside a value.</summary>
        public static List<string> List(string v)
        {
            var items = new List<string>();
            var item = new StringBuilder();
            v = v ?? "";
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] != ',') { item.Append(v[i]); continue; }
                if (i + 1 < v.Length && v[i + 1] == ',') { item.Append(",,"); i++; continue; }
                items.Add(item.ToString().Trim());
                item.Clear();
            }
            items.Add(item.ToString().Trim());
            return items.Where(x => x.Length > 0).ToList();
        }
    }
}
