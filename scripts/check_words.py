"""Checks the language files: python check_words.py [code ...]. Without codes: all."""
import pathlib, re, sys
folder = pathlib.Path(__file__).parent.parent / "src/AdBlocker.Core/Words"
def read(code): return [l.split(" = ", 1) for l in (folder / f"{code}.txt").read_text(encoding="utf-8").splitlines() if l]
places = lambda t: set(re.findall(r"\{\w+\}", t))
english, bad = read("en"), 0
names = {k for k, _ in english} | {"app"}
short = "update allow leave block undo check open_app popup_open light dark home blocked sites options guide".split()
for code in sys.argv[1:] or sorted(f.stem for f in folder.glob("*.txt")):
    rows, wrong = read(code), []
    if [r[0] for r in rows] != [r[0] for r in english]: wrong.append("keys or their order differ from en.txt")
    texts = dict(r for r in rows if len(r) == 2)
    for key, en in english:
        t = texts.get(key, "")
        if not t.strip() or t != t.strip(): wrong.append(f"{key}: empty or with spaces around it")
        if {p for p in places(t) if p[1].isdigit()} != {p for p in places(en) if p[1].isdigit()}: wrong.append(f"{key}: {{0}} or {{1}}")
        if key != "g_ads_text" and places(t) != places(en): wrong.append(f"{key}: names in braces")
        if any(p[1:-1] not in names for p in places(t) if not p[1].isdigit()): wrong.append(f"{key}: unknown name in braces")
        if code != "en" and t == en and " " in en and key != "version": wrong.append(f"{key}: still English")
        if key in short and len(t) > 26: wrong.append(f"{key}: too long for a button ({len(t)})")
    if (folder / f"{code}.txt").read_bytes()[:3] == b"\xef\xbb\xbf": wrong.append("has a BOM")
    print(code, "ok" if not wrong else "WRONG\n  " + "\n  ".join(wrong)); bad += bool(wrong)
sys.exit(bad)
