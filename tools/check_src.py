"""Report untranslated ids and token mismatches for tools/tr/src_<name>.tsv vs extract/src_<name>.tsv."""
import re, sys
name = sys.argv[1]
tok = re.compile(r"%[0-9a-f]" if name == "spellmkr" else r"%[a-z]+\d?")
en = dict(l.rstrip("\n").split("\t", 1) for l in open(f"extract/src_{name}.tsv", encoding="utf-8"))
import glob
files = sorted(set(glob.glob(f"tools/tr/src_{name}.tsv") + glob.glob(f"tools/tr/src_{name}_*.tsv")))
ko = dict(l.rstrip("\n").split("\t", 1) for f in files for l in open(f, encoding="utf-8") if "\t" in l)
missing = [k for k in en if k not in ko]
print(f"{name}: {len(ko)}/{len(en)} translated; missing {len(missing)}: {' '.join(missing[:40])}")
for k, v in ko.items():
    a, b = set(tok.findall(en.get(k, ""))), set(tok.findall(v))
    if b - a or (a - b) - {"%g", "%g2", "%g3"}:
        print("TOKENS", k, "en-only", sorted(a - b), "ko-only", sorted(b - a))
