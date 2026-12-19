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
        public static TextMatcher Matcher { get; private set; }

        public static void Load(Func<string, string> literalLookup)
        {
            Matcher = new TextMatcher(literalLookup);
            // The host exposes lookups only by key; read its override table to enumerate pattern keys.
            var table = AccessTools.Field(typeof(ArenaModRuntimeHostV01), "uiStringOverrides")
                ?.GetValue(ArenaModRuntimeHostV01.Active) as IDictionary<string, string>;
            if (table == null)
            {
                ModEntry.Log("pattern table unavailable (uiStringOverrides not found)");
                return;
            }
            Matcher.AddPatterns(table, ModEntry.Log);
            ModEntry.Log($"loaded {Matcher.PatternCount} text patterns");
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
