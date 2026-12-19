// Offline check of the TEMPLATE.DAT translation without playing.
//   dotnet run --project tools/verify -- <ArenaDataDir> <ui json>... [--report out.tsv]
// 1. Calls the game's two private TEMPLATE parsers (quest narrative + citizen dialogue) and checks that
//    every parsed paragraph has a translation key (literal or pattern).
// 2. Resolves every paragraph with the game's own dialogue resolver (sample values for each token,
//    real occupation descriptions / oaths / jokes / holiday fragments for the nested tokens) and runs the
//    mod's TextMatcher on the result, checking it yields exactly the paragraph's own Korean template.
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArenaKR;
using TesArenaRemake.Foundation.Population;

string managed = @"C:\Users\seung\Desktop\Arena-Rebuilt-1.0\Arena Rebuilt Game_Data\Managed";
AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
{
    string p = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
    return File.Exists(p) ? Assembly.LoadFrom(p) : null;
};
Console.OutputEncoding = Encoding.UTF8;
return Checker.Run(args);

static class Checker
{
    static readonly BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static readonly Regex Token = new Regex(@"%%|%[a-z]+\d?");
    static readonly Regex InlineRecord = new Regex(@"^#[0-9]{4}[a-z]?\s+", RegexOptions.IgnoreCase);
    static readonly Regex Hangul = new Regex(@"[\uAC00-\uD7A3]");

    public static int Run(string[] args)
    {
        if (args[0] == "--unpack-acd")
        {
            // Unpacked ACD.EXE (in memory only; never shipped) for reading original names such as holidays.
            byte[] packed = File.ReadAllBytes(Path.Combine(args[1], "ACD.EXE"));
            byte[] module = TesArenaRemake.Foundation.PkliteExecutableUnpacker.Unpack(packed).DecompressedBytes.ToArray();
            File.WriteAllBytes(args[2], module);
            Console.WriteLine($"unpacked {module.Length} bytes -> {args[2]}");
            return 0;
        }
        string dataDir = args[0];
        var jsons = args.Skip(1).TakeWhile(a => !a.StartsWith("--")).ToList();
        int ri = Array.IndexOf(args, "--report");
        string reportPath = ri >= 0 ? args[ri + 1] : null;

        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string j in jsons)
        {
            foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(j)))
            {
                table[kv.Key] = kv.Value;
            }
        }
        var matcher = new TextMatcher(s => table.TryGetValue(TextMatcher.LiteralPrefix + s, out string v) && v.Length > 0 ? v : null);
        matcher.AddPatterns(table, Console.WriteLine);
        Console.WriteLine($"table {table.Count} entries, {matcher.PatternCount} patterns");

        byte[] template = File.ReadAllBytes(Path.Combine(dataDir, "TEMPLATE.DAT"));
        Assembly foundation = typeof(ArenaCitizenDialogueResolverV01).Assembly;
        var narrative = Parse(foundation, "TesArenaRemake.Foundation.GameStart.ArenaInProcessNarrativeRuntimeV01", template);
        // Quest code strips inline record ids ("#0001a ") before use (ProjectQuestEntry).
        var projected = narrative.ToDictionary(kv => kv.Key, kv => kv.Value.Select(v => InlineRecord.Replace(v, "", 1).Trim()).ToList());
        var citizen = Parse(foundation, "TesArenaRemake.Foundation.GameStart.ArenaInProcessCitizenDialogueCompilerV01", template);
        Console.WriteLine($"parsers: narrative {narrative.Count} sections, citizen {citizen.Count} sections");

        var report = new List<string>();
        int keyMissing = 0, parserDiff = 0;
        foreach (var (sec, list) in narrative)
        {
            citizen.TryGetValue(sec, out var other);
            for (int i = 0; i < list.Count; i++)
            {
                if (other == null || i >= other.Count || other[i] != list[i])
                {
                    parserDiff++;
                    report.Add($"PARSER_DIFF\t{Id(sec, i)}\t{list[i]}\t{(other != null && i < other.Count ? other[i] : "")}");
                }
                if (ExpectedTemplate(table, projected[sec][i]) == null)
                {
                    keyMissing++;
                    report.Add($"KEY_MISSING\t{Id(sec, i)}\t{projected[sec][i]}");
                }
            }
        }
        Console.WriteLine($"[1] parser differences {parserDiff}, paragraphs without a translation key {keyMissing}");

        // Nested values the game resolves first and splices in.
        List<string> Sec(int n) => narrative.TryGetValue(n.ToString("D4"), out var l) ? l.ToList() : new List<string>();
        var occupations = Sec(262);
        var docs = Enumerable.Range(263, 100).SelectMany(Sec).ToList();
        var jokes = Sec(363);
        var oaths = Enumerable.Range(364, 8).SelectMany(Sec).ToList();
        var holidays = Enumerable.Range(169, 16).SelectMany(Sec).ToList();

        var resolver = new ArenaCitizenDialogueResolverV01();
        int total = 0, ok = 0, english = 0, wrong = 0, failed = 0;
        foreach (var (sec, list) in projected)
        {
            for (int i = 0; i < list.Count; i++)
            {
                string src = list[i];
                if (!src.Contains('%'))
                {
                    continue; // literal keys were covered by [1]
                }
                total++;
                int k = total;
                string Res(string s) => s.Contains('%') ? resolver.Resolve(s, Context(k, null)).Text : s;
                string resolved;
                try
                {
                    var nested = new Dictionary<string, string>
                    {
                        ["%oc"] = Pick(occupations, k),
                        ["%doc"] = Res(Pick(docs, k)),
                        ["%jok"] = Res(Pick(jokes, k)),
                        ["%oth"] = Res(Pick(oaths, k)),
                        ["%hod"] = Res(Pick(holidays, k)),
                    };
                    resolved = resolver.Resolve(src, Context(k, nested)).Text;
                    if (resolved.Contains("  ") && !src.Contains("  "))
                    {
                        // Single-letter tokens (%s %i %u ...) are dropped by the citizen resolver; the shop/repair
                        // code that owns these paragraphs fills them itself. Substitute plainly instead.
                        var map = Samples.ToDictionary(x => x.Item1, x => x.Item2);
                        resolved = Token.Replace(src, m => m.Value == "%%" ? "%" : map.TryGetValue(m.Value, out string v) ? v : "X");
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    report.Add($"RESOLVE_FAILED\t{Id(sec, i)}\t{ex.GetType().Name}: {ex.Message}\t{src}");
                    continue;
                }
                string ko = matcher.Translate(resolved);
                if (ko == null || !Hangul.IsMatch(ko))
                {
                    english++;
                    report.Add($"STAYS_ENGLISH\t{Id(sec, i)}\t{resolved}");
                    continue;
                }
                string own = ExpectedTemplate(table, src);
                if (own != null && !SameShape(own, ko))
                {
                    wrong++;
                    report.Add($"OTHER_PATTERN\t{Id(sec, i)}\t{resolved}\t{ko}");
                    continue;
                }
                if (Regex.IsMatch(ko, @"\b[A-Za-z]{4,}\b(\s+[A-Za-z]{3,}\b){3,}"))
                {
                    report.Add($"ENGLISH_INSIDE\t{Id(sec, i)}\t{ko}");
                }
                ok++;
            }
        }
        Console.WriteLine($"[2] resolved {total} templated paragraphs: ok {ok}, stays English {english}, matched another paragraph's pattern {wrong}, resolver failed {failed}");
        Console.WriteLine($"    english fragments left inside Korean: {report.Count(r => r.StartsWith("ENGLISH_INSIDE"))}");
        if (reportPath != null)
        {
            File.WriteAllLines(reportPath, report);
            Console.WriteLine($"report -> {reportPath}");
        }
        foreach (string r in report.Where(r => !r.StartsWith("ENGLISH_INSIDE")).Take(25))
        {
            Console.WriteLine("  " + (r.Length > 240 ? r.Substring(0, 240) + "…" : r));
        }
        return english + wrong + keyMissing + failed == 0 ? 0 : 1;
    }

    static string Id(string sec, int i) => $"t{sec}_{i:D2}";

    static string Pick(List<string> l, int k) => l.Count == 0 ? "" : l[k % l.Count];

    // The Korean template this paragraph should produce (holes numbered as tools/apply_tr.py numbers them).
    static string ExpectedTemplate(Dictionary<string, string> table, string en)
    {
        var holes = new Dictionary<string, int>();
        string en2 = Token.Replace(en, m => m.Value == "%%" ? "%" : "{" + (holes.TryAdd(m.Value, holes.Count) ? holes.Count - 1 : holes[m.Value]) + "}");
        string key = (holes.Count > 0 ? TextMatcher.PatternPrefix : TextMatcher.LiteralPrefix) + en2;
        return table.TryGetValue(key, out string v) && v.Length > 0 ? v : null;
    }

    // The produced Korean must contain every literal run of its own template, in order.
    static bool SameShape(string template, string produced)
    {
        int at = 0;
        foreach (string run in Regex.Split(template, @"\{\d+\}").Where(r => r.Trim().Length > 1))
        {
            int f = produced.IndexOf(run, at, StringComparison.Ordinal);
            if (f < 0)
            {
                return false;
            }
            at = f + run.Length;
        }
        return true;
    }

    static ArenaCitizenDialogueContextV01 Context(int k, Dictionary<string, string> nested)
    {
        var c = new ArenaCitizenDialogueContextV01("Kelmen Tor", k % 2 == 0 ? ArenaCitizenDialogueGenderV01.Male : ArenaCitizenDialogueGenderV01.Female, new ArenaCitizenRngV01((uint)(k * 7919 + 1)))
        {
            InitialDialogueGender = k % 3 == 0 ? ArenaCitizenDialogueGenderV01.Female : ArenaCitizenDialogueGenderV01.Male,
            CurrentCitySeed = (uint)k * 2654435761u,
            CurrentCityQuarter = 0,
            WeatherByQuarter = new byte[] { (byte)(k & 7), 1, 2, 3 },
        };
        foreach (var (tok, val) in Samples)
        {
            c.Set(tok, val);
        }
        if (nested != null)
        {
            foreach (var (tok, val) in nested)
            {
                if (!string.IsNullOrWhiteSpace(val))
                {
                    c.Set(tok, val);
                }
            }
        }
        return c;
    }

    // Plausible values for every dispatch spelling; names stay English in game, as here.
    static readonly (string, string)[] Samples =
    {
        ("%n", "Hadrach Belen"), ("%fn", "Hadrach"), ("%cn", "Sentinel"), ("%ct", "city"), ("%ra", "Redguard"),
        ("%lp", "Hammerfell"), ("%hc", "Rihad"), ("%en", "The Iron Anvil"), ("%t", "Queen"), ("%rf", "Lhotun"),
        ("%tem", "Temple of Stendarr"), ("%nt", "The Dancing Griffin"), ("%oc", "scribe"), ("%sn", "Sstheth"),
        ("%pcf", "Kelmen"), ("%pcn", "Kelmen Tor"), ("%di", "north"), ("%ds", "merchant"), ("%dit", "3"),
        ("%qt", "delivery"), ("%nc", "Krug the Vile"), ("%tt", "bandit"), ("%mn", "Grim Maw"), ("%mt", "wyvern"),
        ("%r", "nephew"), ("%an", "Oran"), ("%amn", "Fortress of Ice"), ("%art", "the Staff of Magnus"),
        ("%oap", "1200"), ("%nap", "900"), ("%nh", "Merchants' Festival"), ("%nhd", "the 10th of Hearthfire"),
        ("%st", "peace"), ("%mi", "temple"), ("%opp", "Queen Lhotun"), ("%a", "an amulet"), ("%adj", "lovely"),
        ("%adn", "Ingot"), ("%adv", "kindly"), ("%apr", "300"), ("%arc", "Archmage"), ("%at", "afternoon"),
        ("%b", "Hamid"), ("%ba", "Bal"), ("%c", "Stros M'Kai"), ("%ccs", "Wayrest"), ("%cll", "Gnisis"),
        ("%cp", "Daggerfall"), ("%d", "4"), ("%da", "Sundas"), ("%de", "3"), ("%des", "the north"),
        ("%dnl", "Evermor"), ("%du", "5"), ("%e", "Skyrim"), ("%ef", "Elsweyr"), ("%f", "Ferro"), ("%fq", "Ferro"),
        ("%h", "Hasim"), ("%i", "a ring"), ("%j", "Jara"), ("%k", "Kirne"), ("%l", "Lith"), ("%m", "Mara"),
        ("%mpr", "250"), ("%mqt", "rescue"), ("%ne", "Nedra"), ("%ncl", "Corinth"), ("%nr", "Nirren"),
        ("%o", "Oren"), ("%omq", "Oran"), ("%p", "Paldo"), ("%pre", "Sir"), ("%q", "Qara"), ("%qc", "Rimmen"),
        ("%qf", "Rimmen"), ("%qmn", "Thorn"), ("%rcn", "Rimmen"), ("%rpn", "Torvan"), ("%s", "Sela"),
        ("%suf", "the Bold"), ("%tan", "Tamar"), ("%tc", "Tear"), ("%tg", "Taran"), ("%ti", "12"),
        ("%tl", "Lilmoth"), ("%tq", "Torval"), ("%u", "Uriel"), ("%v", "Vela"), ("%w", "Wren"), ("%x", "Xan"),
        ("%y", "Yara"), ("%z", "Zed"), ("%doc", "I write letters for people"), ("%jok", "A joke."),
        ("%oth", "By Stendarr"), ("%hod", "a day of rest."),
    };

    static Dictionary<string, List<string>> Parse(Assembly asm, string typeName, byte[] data)
    {
        Type t = asm.GetType(typeName, true);
        MethodInfo m = t.GetMethods(Any).First(x => x.Name == "ParseTemplate" && x.GetParameters().Length == 1);
        object r = m.Invoke(null, new object[] { data });
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (dynamic kv in (System.Collections.IEnumerable)r)
        {
            result[(string)kv.Key] = ((IEnumerable<string>)kv.Value).ToList();
        }
        return result;
    }
}
