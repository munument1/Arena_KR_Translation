using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using TesArenaRemake.Foundation.Modding;

namespace ArenaKR
{
    /// <summary>
    /// "kofmt:" entries in ui/*.json: English template with {0},{1}... holes, e.g.
    /// "kofmt:MODS ({0})": "모드 ({0})". Holes may be reordered in the Korean value.
    /// Captured hole values are passed through literal translation (names, item words).
    /// </summary>
    internal static class Patterns
    {
        private const string Prefix = "kofmt:";
        private static readonly List<(Regex Match, string Template)> entries = new List<(Regex, string)>();

        public static int Count => entries.Count;

        public static void Load()
        {
            entries.Clear();
            // The host exposes lookups only by key; read its override table to enumerate pattern keys.
            var table = AccessTools.Field(typeof(ArenaModRuntimeHostV01), "uiStringOverrides")
                ?.GetValue(ArenaModRuntimeHostV01.Active) as IDictionary<string, string>;
            if (table == null)
            {
                ModEntry.Log("pattern table unavailable (uiStringOverrides not found)");
                return;
            }
            foreach (KeyValuePair<string, string> kv in table)
            {
                if (!kv.Key.StartsWith(Prefix, StringComparison.Ordinal) || string.IsNullOrEmpty(kv.Value))
                {
                    continue;
                }
                try
                {
                    entries.Add((Compile(kv.Key.Substring(Prefix.Length)), kv.Value));
                }
                catch (Exception ex)
                {
                    ModEntry.Log($"bad pattern '{kv.Key}': {ex.Message}");
                }
            }
            // Longer (more specific) templates first.
            entries.Sort((a, b) => b.Match.ToString().Length.CompareTo(a.Match.ToString().Length));
            ModEntry.Log($"loaded {entries.Count} text patterns");
        }

        private static Regex Compile(string template)
        {
            var sb = new StringBuilder("^");
            int i = 0;
            foreach (Match hole in Regex.Matches(template, @"\{(\d+)\}"))
            {
                sb.Append(Regex.Escape(template.Substring(i, hole.Index - i)));
                sb.Append("(?<h").Append(hole.Groups[1].Value).Append(">.+?)");
                i = hole.Index + hole.Length;
            }
            sb.Append(Regex.Escape(template.Substring(i))).Append('$');
            return new Regex(sb.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant);
        }

        public static string TryTranslate(string text, Func<string, string> translateHole)
        {
            foreach ((Regex match, string template) in entries)
            {
                Match m = match.Match(text);
                if (!m.Success)
                {
                    continue;
                }
                return Regex.Replace(template, @"\{(\d+)\}", h =>
                {
                    Group g = m.Groups["h" + h.Groups[1].Value];
                    return g.Success ? translateHole(g.Value) : h.Value;
                });
            }
            return null;
        }
    }

    /// <summary>Appends each distinct on-screen English string without a translation to ArenaKR-untranslated.txt.</summary>
    internal static class Untranslated
    {
        private const int Limit = 20000;
        private static readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        private static string path;

        public static void Open()
        {
            seen.Clear();
            try
            {
                path = Path.Combine(UnityEngine.Application.persistentDataPath, "ArenaKR-untranslated.txt");
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        seen.Add(line);
                    }
                }
                ModEntry.Log($"collecting untranslated strings in {path} ({seen.Count} known)");
            }
            catch (Exception ex)
            {
                path = null;
                ModEntry.Log("untranslated log disabled: " + ex.Message);
            }
        }

        public static void Record(string text)
        {
            if (path == null || seen.Count >= Limit || !HasLatinLetters(text))
            {
                return;
            }
            string line = text.Replace("\r", "").Replace("\n", "\\n");
            if (!seen.Add(line))
            {
                return;
            }
            try { File.AppendAllText(path, line + "\n", Encoding.UTF8); }
            catch { path = null; }
        }

        private static bool HasLatinLetters(string s)
        {
            int n = 0;
            foreach (char c in s)
            {
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    if (++n >= 2) return true;
                }
            }
            return false;
        }
    }
}
