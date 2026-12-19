"""Extract candidate player-facing English strings from the decompiled Arena Rebuilt assemblies.

Usage: py -3 -I extract_ui_strings.py <decomp dir> <out dir> [existing ko.json]
Writes ui_strings.tsv (review table) and ko_draft.json (keys for package/ui/ko.json).
Interpolated strings become patterns: $"MODS ({count})" -> "MODS ({0})" (key prefix "kofmt:").
"""
import json, os, re, sys
from collections import OrderedDict

ASSEMBLIES = [
    "TesArenaRemake.UnityPrototype.GameStart",
    "TesArenaRemake.UnityPrototype.DevRoom.MapImport",
    "TesArenaRemake.Foundation",
]

SKIP_LINE = re.compile(
    r"throw new|Exception\(|Debug\.Log|LogWarning|LogError|Diagnostic|\[Json|nameof\(|GetType\(|"
    r"GetMethod\(|GetField\(|GetProperty\(|Resources\.Load|Path\.Combine|Environment\.|\bcase \"|"
    r"Shader\.Find|PlayerPrefs|Regex\(|\.Equals\(|StartsWith\(|EndsWith\(|Contains\(|IndexOf\(|"
    r"\bfailures\.Add|\bReason\b|Assert|Sha256|schema|Schema|Telemetry|telemetry|Fingerprint|Receipt")
FILE_EXT = re.compile(r"\.(png|dat|txt|inf|mif|rmd|img|cif|set|bsa|json|wav|voc|xmi|exe|dll|bytes|col|mnu|lgt|cfa|dfa|xfm|zip|armod)\b", re.I)
CODE_LIKE = re.compile(r"^[A-Z0-9_]+[_:][A-Z0-9_:\-\.]*$|^[a-z0-9_.\-]+$|^[A-Za-z]+[A-Z][a-z]+[A-Za-z]*$|^[\W\d_]+$|^#|^\{|^</|^[A-Za-z0-9_]+\.[A-Za-z0-9_.]+$")

# Source files that hold build/data plumbing rather than player-facing text.
SKIP_FILE = re.compile(r"BindingPlan|Compiler|Importer|Graybox|Normalized|Validator|Planner|Manifest|Codec|"
                       r"Fingerprint|Hydrat|Persistence|Migration|Analyzer|Parser|Extractor|Resolver|Catalog|"
                       r"Bootstrap|Telemetry|Diagnostic|Receipt|Cache|Route|Routing|Benchmark|Proving|Review|"
                       r"DevRoom\b|SaveConverter|Packag|Store|Materializ|Streaming|Persist")
ID_LIKE = re.compile(r"^%\w+$|@0x|\.bin\b|^[^\s]*[:\-][^\s]*$|^[A-Z0-9\-]+(:[^ ]+)+|\w+\[\d|[;=]\s|\bthe source\b|\bsource-|\bderived\b", re.I)

# C# literal: optional $ / @ / $@ / @$ prefix
LITERAL = re.compile(r'(\$@|@\$|\$|@)?"((?:[^"\\\n]|\\.|"")*)"')


def interp_to_pattern(body):
    """$"A {x} B {y:N0}" -> ("A {0} B {1}", 2); returns None if a hole contains a nested literal."""
    out, n, i, depth = [], 0, 0, 0
    while i < len(body):
        c = body[i]
        if c == "{" and i + 1 < len(body) and body[i + 1] == "{":
            out.append("{{"); i += 2; continue
        if c == "}" and i + 1 < len(body) and body[i + 1] == "}":
            out.append("}}"); i += 2; continue
        if c == "{":
            j, depth = i + 1, 1
            while j < len(body) and depth:
                depth += {"{": 1, "}": -1}.get(body[j], 0); j += 1
            out.append("{%d}" % n); n += 1; i = j; continue
        out.append(c); i += 1
    return "".join(out), n


def unescape(s):
    return s.replace('\\"', '"').replace("\\n", "\n").replace("\\t", "\t").replace("\\\\", "\\")


def looks_like_text(s):
    t = s.strip()
    letters = re.sub(r"\{\d+\}", "", t)
    if len(re.findall(r"[A-Za-z]", letters)) < 2:
        return False
    if FILE_EXT.search(t) or "/" in t and " " not in t or "\\" in t:
        return False
    if CODE_LIKE.match(t) or ID_LIKE.search(t):
        return False
    if re.search(r"[A-Z]{2,}_[A-Z]", t):  # SOME_CODE inside
        return False
    return True


def main(decomp, out_dir, existing=None):
    os.makedirs(out_dir, exist_ok=True)
    done = set()
    if existing and os.path.exists(existing):
        done = set(json.load(open(existing, encoding="utf-8")).keys())
    found = OrderedDict()
    for asm in ASSEMBLIES:
        root = os.path.join(decomp, asm)
        for dp, _, fns in os.walk(root):
            for fn in sorted(fns):
                if not fn.endswith(".cs") or SKIP_FILE.search(fn):
                    continue
                path = os.path.join(dp, fn)
                rel = os.path.relpath(path, decomp).replace("\\", "/")
                short = rel.split("/")[0].replace("TesArenaRemake.", "").replace("UnityPrototype.", "")
                for ln, line in enumerate(open(path, encoding="utf-8", errors="replace"), 1):
                    if SKIP_LINE.search(line) or line.lstrip().startswith(("//", "using ", "[")):
                        continue
                    for m in LITERAL.finditer(line):
                        prefix, body = m.group(1) or "", m.group(2)
                        if "$" in prefix:
                            text, holes = interp_to_pattern(body)
                            kind = "pattern" if holes else "literal"
                        else:
                            text, kind = body, "literal"
                        text = unescape(text)
                        if not looks_like_text(text):
                            continue
                        key = ("kofmt:" if kind == "pattern" else "ko:") + text
                        e = found.setdefault(key, {"kind": kind, "en": text, "refs": [], "asm": short})
                        if len(e["refs"]) < 3:
                            e["refs"].append(f"{fn[:-3]}:{ln}")
    with open(os.path.join(out_dir, "ui_strings.tsv"), "w", encoding="utf-8", newline="") as f:
        f.write("key\tkind\tassembly\tstatus\ten\tko\trefs\n")
        esc = lambda s: s.replace("\\", "\\\\").replace("\n", "\\n").replace("\r", "\\r").replace("\t", "\\t")
        for k, e in found.items():
            f.write("\t".join([esc(k), e["kind"], e["asm"], "done" if k in done else "todo",
                               esc(e["en"]), "", " ".join(e["refs"])]) + "\n")
    draft = OrderedDict((k, "") for k in found if k not in done)
    json.dump(draft, open(os.path.join(out_dir, "ko_draft.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    by = {}
    for e in found.values():
        by[(e["asm"], e["kind"])] = by.get((e["asm"], e["kind"]), 0) + 1
    print(len(found), "strings;", sum(1 for k in found if k in done), "already translated")
    for k, v in sorted(by.items()):
        print(" ", k, v)


if __name__ == "__main__":
    main(*sys.argv[1:])
