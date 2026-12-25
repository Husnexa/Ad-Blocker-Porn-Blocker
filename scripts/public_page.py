# Copies the public page (never code) into the folder of the public repository.
# python scripts/public_page.py <folder>
import os, re, shutil, sys
root, to = os.path.dirname(os.path.dirname(os.path.abspath(__file__))), sys.argv[1]
files = ["README.md", "LICENSE", "THIRD-PARTY.md", "docs/GUIDE.md", *("docs/images/" + f for f in os.listdir(os.path.join(root, "docs/images")))]
pairs = [(f, f) for f in files] + [("src/AdBlocker.Pages/Eye/LICENSE-Marqo", "licenses/LICENSE-Marqo")]
for old in os.listdir(to):
    if old != ".git":
        path = os.path.join(to, old)
        shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
for here, there in pairs:
    os.makedirs(os.path.dirname(os.path.join(to, there)), exist_ok=True)
    shutil.copyfile(os.path.join(root, here), os.path.join(to, there))
for page in ("README.md", "docs/GUIDE.md", "THIRD-PARTY.md"):
    text = open(os.path.join(to, page), encoding="utf-8").read()
    for link in re.findall(r"\]\(([^)#:]+)\)|(?:src|srcset)=\"([^\":]+)\"", text):
        link = link[0] or link[1]
        if not os.path.exists(os.path.join(to, os.path.dirname(page), link)):
            raise SystemExit(f"{page}: {link} is missing")
    if re.search(r"\bsrc/|scripts/|\.cs\b|-Code\b", text):
        raise SystemExit(f"{page} speaks of the code")
print(len(pairs), "files")
