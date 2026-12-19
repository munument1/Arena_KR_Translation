using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ArenaKR
{
    /// <summary>
    /// Pure translation lookup (no Unity / game dependencies) so tools/verify can run the exact same logic.
    /// Literal keys: "ko:English". Pattern keys: "kofmt:English with {0} holes".
    /// Hole values are translated recursively, because the game fills some holes with sentences that
    /// themselves came from templates (occupation descriptions, oaths, holiday fragments).
    /// </summary>
    internal sealed class TextMatcher
    {
        public const string LiteralPrefix = "ko:";
        public const string PatternPrefix = "kofmt:";
        private const int MaxDepth = 3;

        private readonly Func<string, string> literal;
        private readonly List<(Regex Match, string Template)> patterns = new List<(Regex, string)>();
        private readonly Dictionary<string, List<int>> byPrefix = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        private readonly List<int> holeFirst = new List<int>();

        public TextMatcher(Func<string, string> literalLookup)
        {
            literal = literalLookup;
        }

        public int PatternCount => patterns.Count;

        /// <summary>Adds patterns from (key, value) pairs; keys without the pattern prefix are ignored.</summary>
        public void AddPatterns(IEnumerable<KeyValuePair<string, string>> table, Action<string> log = null)
        {
            var list = new List<(string Key, Regex Match, string Template)>();
            foreach (KeyValuePair<string, string> kv in table)
            {
                if (!kv.Key.StartsWith(PatternPrefix, StringComparison.Ordinal) || string.IsNullOrEmpty(kv.Value))
                {
                    continue;
                }
                string en = kv.Key.Substring(PatternPrefix.Length);
                try
                {
                    list.Add((en, Compile(en), kv.Value));
                }
                catch (Exception ex)
                {
                    log?.Invoke($"bad pattern '{kv.Key}': {ex.Message}");
                }
            }
            // Most specific first: more fixed (non-hole) characters, then fewer holes. A template whose hole
            // would swallow words that another template spells out ("I welcome {0}" vs "I welcome you") loses.
            list.Sort((a, b) =>
            {
                int c = LiteralLength(b.Key).CompareTo(LiteralLength(a.Key));
                return c != 0 ? c : HoleCount(a.Key).CompareTo(HoleCount(b.Key));
            });
            patterns.Clear();
            byPrefix.Clear();
            holeFirst.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                patterns.Add((list[i].Match, list[i].Template));
                string head = LiteralHead(list[i].Key);
                if (head == null)
                {
                    holeFirst.Add(i);
                    continue;
                }
                if (!byPrefix.TryGetValue(head, out List<int> bucket))
                {
                    byPrefix[head] = bucket = new List<int>();
                }
                bucket.Add(i);
            }
        }

        private static readonly Regex HolePattern = new Regex(@"\{\d+\}", RegexOptions.CultureInvariant);

        private static int LiteralLength(string template) => HolePattern.Replace(template, "").Length;

        private static int HoleCount(string template) => HolePattern.Matches(template).Count;

        // First few literal characters of a template, used to skip patterns that cannot match.
        private const int HeadLength = 3;

        private static string LiteralHead(string template)
        {
            int hole = template.IndexOf('{');
            while (hole >= 0 && !(hole + 2 < template.Length && char.IsDigit(template[hole + 1])))
            {
                hole = template.IndexOf('{', hole + 1);
            }
            int literalLength = hole < 0 ? template.Length : hole;
            return literalLength >= HeadLength ? template.Substring(0, HeadLength) : null;
        }

        private static Regex Compile(string template)
        {
            var sb = new StringBuilder("^");
            int i = 0;
            foreach (Match hole in Regex.Matches(template, @"\{(\d+)\}"))
            {
                sb.Append(Regex.Escape(template.Substring(i, hole.Index - i)));
                sb.Append("(?<h").Append(hole.Groups[1].Value).Append(">[^\\n]+?)");
                i = hole.Index + hole.Length;
            }
            sb.Append(Regex.Escape(template.Substring(i))).Append('$');
            return new Regex(sb.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant);
        }

        /// <summary>Returns the Korean text, or null when nothing matched.</summary>
        public string Translate(string text) => Translate(text, 0);

        private string Translate(string text, int depth)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }
            string hit = literal(text);
            if (hit != null)
            {
                return hit;
            }
            return depth >= MaxDepth ? null : TryPatterns(text, depth);
        }

        private string TryPatterns(string text, int depth)
        {
            List<int> bucket = null;
            if (text.Length >= HeadLength)
            {
                byPrefix.TryGetValue(text.Substring(0, HeadLength), out bucket);
            }
            int a = 0, b = 0;
            // Merge the two candidate lists in global (specificity) order.
            while ((bucket != null && a < bucket.Count) || b < holeFirst.Count)
            {
                int i;
                if (bucket != null && a < bucket.Count && (b >= holeFirst.Count || bucket[a] < holeFirst[b]))
                {
                    i = bucket[a++];
                }
                else
                {
                    i = holeFirst[b++];
                }
                (Regex match, string template) = patterns[i];
                Match m = match.Match(text);
                if (!m.Success)
                {
                    continue;
                }
                return Regex.Replace(template, @"\{(\d+)\}", h =>
                {
                    Group g = m.Groups["h" + h.Groups[1].Value];
                    if (!g.Success)
                    {
                        return h.Value;
                    }
                    return Translate(g.Value, depth + 1) ?? g.Value;
                });
            }
            return null;
        }
    }
}
