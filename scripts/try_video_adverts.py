# Lists of video adverts, from public samples, through the page cleaner; and other files, which must arrive unchanged. Changes nothing in Windows.
import concurrent.futures as cf, hashlib, os, shutil, subprocess, sys, tempfile, time
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
work = tempfile.mkdtemp(prefix="ghost-")
exe = rf"{root}\dist\AdBlocker.Pages.exe"
server = subprocess.Popen([exe, "--try", work, rf"{root}\lists\stevenblack\hosts", "60"], creationflags=0x08000000)
ready = os.path.join(work, "ready.txt")
while not os.path.exists(ready) or not os.path.getsize(ready): time.sleep(.1)
time.sleep(.2)
port = open(ready).read().split()[0]
iab = "https://cdn.jsdelivr.net/gh/InteractiveAdvertisingBureau/VAST_Samples@master/"
more = "https://cdn.jsdelivr.net/gh/dailymotion/vast-client-js@master/spec/samples/"
adverts = [iab + "VAST%201-2.0%20Samples/" + f for f in ("Inline_LinearRegular_VAST2.0.xml", "Tremor-Video-Samples/vast_inline_linear.xml", "Tremor-Video-Samples/vast_wrapper_nonlinear_1.xml", "vast1Nonlinear.xml")] \
    + [iab + "VAST%203.0%20Samples/" + f for f in ("Inline_Companion_Tag-test.xml", "Video_Clicks_and_click_tracking-Inline-test.xml")] + [more + f for f in ("outdated-vast.xml", "wrapper-a.xml")]
others = ["https://feeds.bbci.co.uk/news/rss.xml", "https://www.w3schools.com/xml/note.xml", "https://en.wikipedia.org/sitemap.xml",
          "https://cdn.jsdelivr.net/npm/jquery@3.7.1/package.json", "https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css",
          "https://api.github.com/zen", "https://www.dawn.com/robots.txt", "https://www.w3.org/TR/xml/REC-xml-20081126.xml"]

def get(url, through, packed):
    more = ["-k", "-x", f"http://127.0.0.1:{port}"] if through else []
    r = subprocess.run(["curl", "-s", "-m", "20", *more, *(["--compressed"] if packed else []), "-A", "Mozilla/5.0", "-H", "Sec-Fetch-Dest: empty", "-H", "Origin: https://player.example", "-w", "\n%{http_code}", url], capture_output=True)
    body, _, code = r.stdout.rpartition(b"\n")
    return code.decode(), body

bad = tested = 0
def say(ok, what):
    global bad, tested
    tested += "emptied" in what
    print("ok  " if ok else "FAIL", what); bad += not ok
with cf.ThreadPoolExecutor(8) as pool:
    jobs = [(u, p, pool.submit(get, u, True, p), pool.submit(get, u, False, p)) for u in adverts + others for p in (True, False)]
    for url, packed, a, b in jobs:
        (code, got), (real, body) = a.result(), b.result()
        name = url.split("/", 3)[2] + "/.../" + url.rsplit("/", 1)[1] + (" packed" if packed else "")
        if real != "200": print("info", name, "not there without the app either:", real); continue
        if url in adverts: say(b"<Ad" in body and b"<VAST" in got and b"<Ad" not in got and len(got) < 100, f"advert list emptied: {name} ({len(body)} -> {len(got)} B)")
        else: say(code == real and (got == body or len(got) == len(body) and "rss" in url), f"unchanged: {name} ({len(body)} B)")
say(tested >= 12, f"{tested} advert lists tried")
open(os.path.join(work, "stop.txt"), "w").close(); server.wait(15); shutil.rmtree(work, True)
print("ALL OK" if not bad else f"{bad} FAILED"); sys.exit(bad)
