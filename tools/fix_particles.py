"""Turn bare Korean particles right after %tokens into dual forms (가->이(가), 를->을(를) ...)."""
import re, sys, glob
pairs = {"가": "이(가)", "이": "이(가)", "는": "은(는)", "은": "은(는)", "를": "을(를)", "을": "을(를)", "와": "과(와)", "과": "과(와)", "로": "(으)로", "으로": "(으)로"}
rx = re.compile(r"(?!%di)(%[a-z]+\d?)(으로|가|이|는|은|를|을|와|과|로)(?=[\s.,!?\"'…]|$)")
for fn in sys.argv[1:]:
    s = open(fn, encoding="utf-8").read()
    n = rx.sub(lambda m: m.group(1) + pairs[m.group(2)], s)
    if n != s:
        open(fn, "w", encoding="utf-8", newline="\n").write(n)
        print(fn, sum(1 for _ in rx.finditer(s)))
# copula after a token: %n이라고 -> %n(이)라고, %n이오 -> %n(이)오 ...
cop = re.compile(r"(?!%di)(%[a-z]+\d?)이(라고|라는|라|야|에요|오|로군|군요|군|지|었|란|나)")
for fn in sys.argv[1:]:
    s = open(fn, encoding="utf-8").read()
    n = cop.sub(lambda m: m.group(1) + "(이)" + m.group(2), s)
    if n != s:
        open(fn, "w", encoding="utf-8", newline="\n").write(n)
        print(fn, "copula", len(cop.findall(s)))
