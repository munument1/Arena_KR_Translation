"""Merge translation chunks into the mod's UI string table.

Usage: py -3 -I apply_tr.py <worklist.txt> <tr dir> <out ui json>
  worklist.txt: idx \t kind(l|p) \t english(escaped) \t ref   (from extract step)
  tr/*.tsv:     idx \t korean (escaped \n)
  tr/patterns.tsv (optional): english template \t korean template, for assembled strings.
English strings containing {NAME} become patterns ({NAME} -> {0}).
"""
import glob, json, os, re, sys
from collections import OrderedDict


def unesc(s):
    return s.replace("\\n", "\n").replace("\\t", "\t").replace("\\r", "\r").replace("\\\\", "\\")


def main(worklist, tr_dir, out):
    work = {}
    for line in open(worklist, encoding="utf-8"):
        idx, kind, en, _ = line.rstrip("\n").split("\t", 3)
        work[idx] = (kind, unesc(en))
    table = OrderedDict()
    missing = 0
    for fn in sorted(glob.glob(os.path.join(tr_dir, "*.tsv"))):
        if os.path.basename(fn) == "patterns.tsv":
            continue
        for n, line in enumerate(open(fn, encoding="utf-8"), 1):
            line = line.rstrip("\n")
            if not line or line.startswith("#"):
                continue
            idx, ko = line.split("\t", 1)
            if idx not in work:
                missing += 1
                print(f"{fn}:{n}: unknown idx {idx}")
                continue
            kind, en = work[idx]
            ko = unesc(ko)
            if "{NAME}" in en:
                table["kofmt:" + en.replace("{NAME}", "{0}")] = ko.replace("{NAME}", "{0}")
            else:
                table[("kofmt:" if (kind == "p" or re.search(r"\{\d+\}", en)) else "ko:") + en] = ko
    pfile = os.path.join(tr_dir, "patterns.tsv")
    if os.path.exists(pfile):
        for line in open(pfile, encoding="utf-8"):
            line = line.rstrip("\n")
            if line and not line.startswith("#"):
                en, ko = line.split("\t", 1)
                table["kofmt:" + unesc(en)] = unesc(ko)
    # Sanity: pattern hole sets must match.
    bad = 0
    for k, v in table.items():
        if k.startswith("kofmt:"):
            a = sorted(set(re.findall(r"\{\d+\}", k))); b = sorted(set(re.findall(r"\{\d+\}", v)))
            if not set(b) <= set(a):
                bad += 1
                print("HOLE MISMATCH:", repr(k), "->", repr(v))
    json.dump(table, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(f"{len(table)} entries -> {out}; unknown idx {missing}; hole mismatches {bad}")
    return 1 if (missing or bad) else 0


if __name__ == "__main__":
    sys.exit(main(*sys.argv[1:]))
