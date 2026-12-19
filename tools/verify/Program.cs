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

    /// <summary>Override name of a classic UI route key: MENU, OUTPROV_002 (frame), ... Same rule as the mod.</summary>
    static string OverrideName(string key)
    {
        string leaf = Path.GetFileNameWithoutExtension(key);
        string name = leaf.Split(new[] { "__" }, StringSplitOptions.None)[0];
        var fm = Regex.Match(leaf, @"__frame_(\d+)$");
        return fm.Success ? name + "_" + fm.Groups[1].Value : name;
    }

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
        if (args[0] == "--inf")
        {
            // Dump the text records of every dungeon .INF (GLOBAL.BSA + loose files) with the game's own parser.
            // Output: file \t label \t kind \t field \t text (\n escaped). Local scratch only.
            string arena = args[1], outFile = args[2];
            var bsa = TesArenaRemake.Foundation.BsaArchive.Load(Path.Combine(arena, "GLOBAL.BSA"));
            Type rt = typeof(TesArenaRemake.Foundation.BsaArchive).Assembly.GetType("TesArenaRemake.Foundation.GameStart.ArenaInProcessNarrativeRuntimeV01", true);
            var parse = rt.GetMethod("ParseInf", Any);
            var infNames = bsa.EnumerateEntries().Select(e => e.Name).Where(n => n.EndsWith(".INF", StringComparison.OrdinalIgnoreCase))
                .Concat(Directory.GetFiles(arena, "*.INF").Select(Path.GetFileName)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToList();
            var lines = new List<string>();
            int files = 0, infFailed = 0;
            foreach (string n in infNames)
            {
                byte[] bytes = File.Exists(Path.Combine(arena, n)) ? File.ReadAllBytes(Path.Combine(arena, n)) : bsa.TryRead(n, out var b) ? b.Bytes : null;
                if (bytes == null) { infFailed++; continue; }
                System.Collections.IEnumerable recs;
                try { recs = (System.Collections.IEnumerable)parse.Invoke(null, new object[] { bytes, n }); }
                catch (Exception ex) { infFailed++; Console.WriteLine("fail " + n + ": " + (ex.InnerException ?? ex).Message); continue; }
                files++;
                foreach (object r in recs)
                {
                    Type t = r.GetType();
                    string Get(string f) => t.GetProperty(f)?.GetValue(r) as string ?? "";
                    string label = t.GetProperty("Label").GetValue(r).ToString(), kind = Get("TriggerKind");
                    foreach (string f in new[] { "Text", "CorrectResponse", "WrongResponse" })
                    {
                        string v = Get(f);
                        if (v.Length > 0) lines.Add(string.Join("\t", n, label, kind, f, v.Replace("\r", "").Replace("\n", "\\n")));
                    }
                    if (t.GetProperty("AcceptedAnswers")?.GetValue(r) is IEnumerable<string> ans && ans.Any())
                        lines.Add(string.Join("\t", n, label, kind, "AcceptedAnswers", string.Join("|", ans)));
                }
            }
            File.WriteAllLines(outFile, lines);
            Console.WriteLine($"inf files {files}, infFailed {infFailed}, records {lines.Count}");
            return 0;
        }
        if (args[0] == "--ui-exact")
        {
            // Reproduce the game's own UI PNGs (same palette and transparency choice, checked against the routing
            // index's normalized RGBA hash). Writes <OverrideName>.rgba + .txt (w h) to a local scratch folder; the
            // Korean image script edits these. Never commit or ship the extracted originals.
            string arena = args[1], index = args[2], outDir = args[3];
            var only = new HashSet<string>(args.Skip(4), StringComparer.OrdinalIgnoreCase);
            Directory.CreateDirectory(outDir);
            var bsa = TesArenaRemake.Foundation.BsaArchive.Load(Path.Combine(arena, "GLOBAL.BSA"));
            Type prov = typeof(TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01).Assembly.GetType("TesArenaRemake.Foundation.ArenaRuntimeVisualContentProviderV01", true);
            var shared = (IReadOnlyDictionary<string, string>)prov.GetField("SharedEmbeddedPalettes", Any).GetValue(null);
            var charPrefixes = (string[])prov.GetField("CharacterPalettePrefixes", Any).GetValue(null);
            var expand = prov.GetMethod("ExpandLegacyVgaDacPalette", Any);
            var compose = prov.GetMethod("ComposeRgba", Any);
            var transp = prov.GetMethod("TransparencyCandidates", Any);
            var frameIx = prov.GetMethod("ResolveFrameIndex", Any);
            // Loose files in the ARENA folder win over GLOBAL.BSA (TAMRIEL.MNU, STARTGAM.MNU, SCROLL03.IMG, TITLE.IMG).
            byte[] Read(string m) => File.Exists(Path.Combine(arena, m)) ? File.ReadAllBytes(Path.Combine(arena, m)) : bsa.TryRead(m, out var b) ? b.Bytes : null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(index));
            int okImg = 0, bad = 0;
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateObject())
            {
                if (!a.Name.Contains("ArenaClassicUI/") || !a.Name.EndsWith(".png")) continue;
                string name = OverrideName(a.Name);
                if (only.Count > 0 && !only.Contains(name) && !only.Contains(name.Split('_')[0])) continue;
                var members = a.Value.GetProperty("source_members").EnumerateArray().Select(x => x.GetString().Split('#').Last()).ToList();
                // SCROLL03 lists the BSA copy and the loose override; the loose one is what the game shows.
                string member = members.FirstOrDefault(m => File.Exists(Path.Combine(arena, m))) ?? members[0];
                // An .IMG route may be served by a loose .MNU twin (same picture with its own palette).
                string twinMnu = Path.ChangeExtension(member, ".MNU");
                if (member.EndsWith(".IMG", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(arena, twinMnu))) member = twinMnu;
                byte[] bytes = Read(member);
                if (bytes == null) continue;
                var m2 = Regex.Match(a.Value.GetProperty("normalization_rules")[0].GetString(), @"(\d+)x(\d+)");
                if (!m2.Success) continue;
                int w = int.Parse(m2.Groups[1].Value), h = int.Parse(m2.Groups[2].Value);
                string want = a.Value.GetProperty("normalized_hashes")[0].GetString();
                try
                {
                    var src = TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.Decode(member, bytes);
                    int fi = (int)frameIx.Invoke(null, new object[] { a.Name, src.Format, src.Frames.Count });
                    var fr = src.Frames[fi];
                    var pals = new List<byte[]>();
                    if (fr.PaletteRgb != null && fr.PaletteRgb.Length == 768) pals.Add(fr.PaletteRgb);
                    if (shared.TryGetValue(src.SourceMember, out string sp) && Read(sp) is byte[] spb)
                    {
                        var p = TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.Decode(sp, spb).Frames.FirstOrDefault(f => f.PaletteRgb?.Length == 768)?.PaletteRgb;
                        if (p != null) pals.Add(p);
                    }
                    bool charFirst = charPrefixes.Any(pr => src.SourceMember.StartsWith(pr, StringComparison.OrdinalIgnoreCase));
                    foreach (string col in charFirst ? new[] { "CHARSHT.COL", "PAL.COL" } : new[] { "PAL.COL", "CHARSHT.COL" })
                    {
                        byte[] cp = TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.DecodeColPalette(Read(col));
                        pals.Add(cp);
                        pals.Add((byte[])expand.Invoke(null, new object[] { cp }));
                    }
                    foreach (string col in new[] { "DAYTIME.COL", "DREARY.COL" })
                    {
                        if (Read(col) is byte[] extra) pals.Add(TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.DecodeColPalette(extra));
                    }
                    // Some menus ship a loose .MNU twin of the BSA image (TAMRIEL.MNU) whose embedded palette is the real one.
                    string twin = Path.ChangeExtension(member, ".MNU");
                    if (File.Exists(Path.Combine(arena, twin)))
                    {
                        var tf = TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.Decode(twin, File.ReadAllBytes(Path.Combine(arena, twin))).Frames[0];
                        if (tf.PaletteRgb?.Length == 768) pals.Add(tf.PaletteRgb);
                    }
                    byte[] found = null;
                    foreach (var pal in pals)
                    foreach (bool t in (IEnumerable<bool>)transp.Invoke(null, new object[] { a.Name, fr.DefaultIndexZeroTransparent }))
                    {
                        if (found != null) break;
                        var rgba = (byte[])compose.Invoke(null, new object[] { fr, pal, w, h, a.Name, t });
                        if (TesArenaRemake.Foundation.ArenaRuntimeVisualContentProviderV01.ComputeNormalizedRgbaHash(w, h, rgba) == want) found = rgba;
                    }
                    if (found == null) { bad++; Console.WriteLine("hash mismatch " + name); continue; }
                    File.WriteAllBytes(Path.Combine(outDir, name + ".rgba"), found);
                    File.WriteAllText(Path.Combine(outDir, name + ".txt"), $"{w} {h}");
                    okImg++;
                }
                catch (Exception e) { bad++; Console.WriteLine($"fail {name}: {e.GetBaseException().Message}"); }
            }
            Console.WriteLine($"exact UI images {okImg}, failed {bad} -> {outDir}");
            return bad == 0 ? 0 : 1;
        }
        if (args[0] == "--ui-images")
        {
            // Render the original UI images (GLOBAL.BSA) with the game's own decoder, to find text that needs a
            // Korean image. Output stays local (scratch); never ship or commit these files.
            string arena = args[1], index = args[2], outDir = args[3];
            Directory.CreateDirectory(outDir);
            var bsa = TesArenaRemake.Foundation.BsaArchive.Load(Path.Combine(arena, "GLOBAL.BSA"));
            byte[] defaultPal = TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.DecodeColPalette(File.ReadAllBytes(Path.Combine(arena, "PAL.COL")));
            byte[] charPal = TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.DecodeColPalette(File.ReadAllBytes(Path.Combine(arena, "CHARSHT.COL")));
            // INTRO01-09 and SCROLL01-02 borrow SCROLL03's embedded palette (ArenaRuntimeVisualContentProviderV01).
            var scrollPal = new Lazy<byte[]>(() => bsa.TryRead("SCROLL03.IMG", out var sb)
                ? TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.Decode("SCROLL03.IMG", sb.Bytes).Frames[0].PaletteRgb : null);
            using var doc = JsonDocument.Parse(File.ReadAllBytes(index));
            var done = new HashSet<string>();
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateObject())
            {
                if (!a.Name.Contains("ArenaClassicUI/") || !a.Name.EndsWith(".png")) continue;
                foreach (var m in a.Value.GetProperty("source_members").EnumerateArray())
                {
                    string member = m.GetString().Split('#').Last();
                    if (!done.Add(member)) continue;
                    try
                    {
                        byte[] bytes;
                        if (bsa.TryRead(member, out var blob)) bytes = blob.Bytes;
                        else if (File.Exists(Path.Combine(arena, member))) bytes = File.ReadAllBytes(Path.Combine(arena, member));
                        else { Console.WriteLine("missing " + member); continue; }
                        var src = TesArenaRemake.Foundation.ArenaRuntimeVisualCodecsV01.Decode(member, bytes);
                        for (int fi = 0; fi < Math.Min(src.Frames.Count, 4); fi++)
                        {
                            var fr = src.Frames[fi];
                            byte[] pal = fr.PaletteRgb
                                ?? (member.StartsWith("INTRO0") || member.StartsWith("SCROLL0") ? scrollPal.Value : null)
                                ?? (member.StartsWith("CHAR") || member.StartsWith("FACES") ? charPal : defaultPal);
                            using var f = File.Create(Path.Combine(outDir, $"{member}_{fi}.ppm"));
                            byte[] head = System.Text.Encoding.ASCII.GetBytes($"P6\n{fr.Width} {fr.Height}\n255\n");
                            f.Write(head);
                            foreach (byte ix in fr.Indices) { f.WriteByte(pal[ix * 3]); f.WriteByte(pal[ix * 3 + 1]); f.WriteByte(pal[ix * 3 + 2]); }
                        }
                    }
                    catch (Exception e) { Console.WriteLine($"fail {member}: {e.GetBaseException().Message}"); }
                }
            }
            Console.WriteLine($"rendered {done.Count} source members -> {outDir}");
            return 0;
        }
        if (args[0] == "--items")
        {
            // Item definition registry exactly as the game builds it from the unpacked ACD module.
            byte[] module = File.ReadAllBytes(args[1]);
            Type t = typeof(ArenaCitizenDialogueResolverV01).Assembly.GetType("TesArenaRemake.Foundation.GameStart.ArenaInProcessRegistryContentProviderV01", true);
            var bytes = (byte[])t.GetMethod("BuildItemDefinitionRegistry", Any).Invoke(null, new object[] { module });
            File.WriteAllBytes(args[2], bytes);
            Console.WriteLine($"item registry {bytes.Length} bytes -> {args[2]}");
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
        // [3] Composed names, built from the game's own word lists.
        int names = 0, namesBad = 0;
        void CheckName(string kind, string en)
        {
            names++;
            string ko = matcher.Translate(en);
            // Random proper names (shop owners, procedural dungeons) stay as generated; only the words around them must change.
            bool randomName = kind == "dungeon" || Regex.IsMatch(en, "^[A-Z][a-z]+'s ");
            if (ko == null || ko == en || (!randomName && Regex.IsMatch(ko, "[A-Za-z]{3,}")))
            {
                namesBad++;
                report.Add($"NAME_UNTRANSLATED\t{kind}\t{en}\t{ko}");
            }
        }
        Type pres = foundation.GetType("TesArenaRemake.Foundation.ItemRuntime.ArenaSourceItemPresentationV01", true);
        string[] F(Type t, string n) => (string[])t.GetField(n, Any).GetValue(null);
        var materials = F(pres, "MaterialNames");
        var suffixes = ((string[][])pres.GetField("ChargedEffectSuffixes", Any).GetValue(null)).SelectMany(x => x)
            .Concat(F(pres, "ConstantEffectSuffixes")).Concat(F(pres, "WeaponEffectSuffixes")).Concat(F(pres, "AlternateEffectSuffixes")).Distinct().ToList();
        var bases = new List<(string Name, int Category, bool Artifact)>();
        if (args.Contains("--items-json"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(args[Array.IndexOf(args, "--items-json") + 1]));
            foreach (var r in doc.RootElement.GetProperty("records").EnumerateArray())
            {
                var q = r.GetProperty("magical_quality_reference");
                bases.Add((r.GetProperty("source_name").GetString(), r.GetProperty("original_category").GetInt32(),
                    q.ValueKind == JsonValueKind.String && q.GetString() == "ARENA_ARTIFACT_REGISTRY_V01"));
            }
        }
        foreach (var (b, cat, artifact) in bases.Distinct())
        {
            CheckName("item", b);
            bool equipment = cat == 0 || cat == 1;        // armor, weapons: material quality applies
            bool enchantable = equipment || (cat == 2 && !artifact);
            if (equipment)
            {
                foreach (string m in materials)
                {
                    CheckName("item", m + " " + b);
                    CheckName("item", m + " " + b + " " + suffixes[(m.Length + b.Length) % suffixes.Count]);
                }
            }
            if (enchantable)
            {
                foreach (string sfx in suffixes)
                {
                    CheckName("item", b + " " + sfx);
                }
            }
        }
        Type bn = foundation.GetType("TesArenaRemake.Foundation.ArenaSettlementBuildingNameAuthorityV01", true);
        var fmt = bn.GetMethod("FormatTemplate", Any);
        var res = bn.GetMethod("ResolveDisplayName", Any);
        foreach (var (family, n1, n2) in new[] { ("TAVERN", 23, 23), ("EQUIP", 20, 10), ("TEMPLE", 3, 10) })
        {
            foreach (int sel in new[] { 0, 3 }) // maritime / land location selectors
            foreach (string cls in new[] { "CITYSTATE", "TOWN", "VILLAGE" })
            for (int a = 0; a < n1; a++)
            for (int b = 0; b < n2; b++)
            {
                string tpl;
                try { tpl = (string)fmt.Invoke(null, new object[] { family, a, b, sel, cls }); }
                catch (TargetInvocationException) { continue; }
                CheckName(family, (string)res.Invoke(null, new object[] { tpl, "Hadrach Belen", "city" }));
            }
        }
        if (args.Contains("--places"))
        {
            // One source_name per line (location registry dump); plus procedural quest dungeon shapes.
            foreach (string pl in File.ReadAllLines(args[Array.IndexOf(args, "--places") + 1]).Where(l => l.Trim().Length > 0))
            {
                CheckName("place", pl.Trim());
            }
            foreach (string kind in new[] { "Mines", "Dungeon", "Cavern", "Labyrinth", "Catacombs", "Hole", "Crypt", "Fortress" })
            {
                CheckName("dungeon", kind + " of Vulkhar");
                CheckName("dungeon", "Vulkhar's " + kind);
            }
            CheckName("dungeon", "Grimgor's Lair");
        }
        Console.WriteLine($"[3] composed names {names}: untranslated {namesBad}");
        if (reportPath != null)
        {
            File.WriteAllLines(reportPath, report);
            Console.WriteLine($"report -> {reportPath}");
        }
        foreach (string r in report.Where(r => !r.StartsWith("ENGLISH_INSIDE")).Take(40))
        {
            Console.WriteLine("  " + (r.Length > 240 ? r.Substring(0, 240) + "…" : r));
        }
        return english + wrong + keyMissing + failed + namesBad == 0 ? 0 : 1;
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
