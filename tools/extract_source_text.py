"""Extract translatable text from original Arena data files, normalized the way Arena Rebuilt
normalizes it before drawing (so the strings match the draw-time translation hook).

Usage: py -3 -I extract_source_text.py <ARENA data dir> <out dir>
Writes <out>/src_<name>.tsv with columns: id \t en   (newlines escaped as \\n).
"""
import os, re, sys


def esc(s):
    return s.replace("\\", "\\\\").replace("\t", "\\t").replace("\n", "\\n")


def norm(s):  # ArenaInProcessNarrativeRuntimeV01.NormalizeText
    return " ".join(s.replace("\r", " ").replace("\n", " ").split())


def read(d, name):
    return open(os.path.join(d, name), "rb").read().decode("cp437")


def questions(d):
    # Mirrors ArenaOriginalCharacterDataParserV01.ParseQuestions.
    qs = re.compile(r"^\s*(?P<n>\d+)\.\s*(?P<t>.*)$")
    an = re.compile(r"^\s*(?P<l>[abc])\)\s*(?P<t>.*)$", re.I)
    mark = re.compile(r"\(\s*5[vlc]\s*\)", re.I)
    out, num, prompt, label, ans = [], 0, [], None, []

    def join(lines):
        return " ".join(v.strip() for v in lines if v.strip())

    def finish_answer():
        nonlocal label, ans
        if label:
            out.append((f"q{num:02d}{label}", f"{label}) " + mark.sub("", join(ans)).strip()))
            label, ans = None, []

    def finish_question():
        nonlocal prompt
        if num:
            finish_answer()
            out.append((f"q{num:02d}p", join(prompt)))
            prompt = []

    for line in read(d, "QUESTION.TXT").replace("\r\n", "\n").replace("\r", "\n").split("\n"):
        m = qs.match(line)
        if m:
            finish_question(); num = int(m["n"]); prompt.append(m["t"]); continue
        m = an.match(line)
        if m:
            finish_answer(); label = m["l"].lower(); ans.append(m["t"])
        elif not label:
            prompt.append(line)
        else:
            ans.append(line)
    finish_question()
    return sorted(out)


def dungeons(d):
    out = []
    for i, block in enumerate(read(d, "DUNGEON.TXT").replace("\r", "").split("\n#\n")):
        lines = [v.strip() for v in block.split("\n") if v.strip()]
        if lines:
            out.append((f"d{i}n", lines[0]))
            out.append((f"d{i}t", norm(" ".join(lines[1:]))))
    return out


def spellmkr(d):
    out = []
    for m in re.finditer(r"^#(\d+)\s*\n(.*?)(?=^#\d+|\Z)", read(d, "SPELLMKR.TXT").replace("\r", ""), re.M | re.S):
        out.append((f"s{m[1]}", norm(m[2]).rstrip(" #")))
    return out


def main(d, o):
    os.makedirs(o, exist_ok=True)
    for name, rows in (("question", questions(d)), ("dungeon", dungeons(d)), ("spellmkr", spellmkr(d))):
        with open(os.path.join(o, f"src_{name}.tsv"), "w", encoding="utf-8", newline="\n") as f:
            for k, v in rows:
                f.write(f"{k}\t{esc(v)}\n")
        print(name, len(rows))


if __name__ == "__main__":
    main(*sys.argv[1:])
