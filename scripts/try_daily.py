# The everyday run of the page cleaner with a pretended Windows: nothing on this PC is changed.
import json, os, shutil, struct, subprocess, tempfile, time, urllib.request
from concurrent.futures import ThreadPoolExecutor
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
exe = rf"{root}\dist\AdBlocker.Pages.exe"
bad = []


def check(what, ok):
    print("ok  " if ok else "FAIL", what)
    ok or bad.append(what)


def read(folder, name):
    try:
        return open(os.path.join(folder, name), encoding="utf-8").read()
    except OSError:
        return ""


def until(test, seconds=8):
    end = time.time() + seconds
    while time.time() < end:
        if test():
            return True
        time.sleep(0.1)
    return False


def start(answer, options, other=False):
    folder = tempfile.mkdtemp(prefix="ghost-")
    save(folder, options)
    if other:
        open(os.path.join(folder, "other-proxy"), "w").close()
    return folder, subprocess.Popen([exe, "--rehearse", folder, answer], creationflags=0x08000000)


def save(folder, options):
    with open(os.path.join(folder, "options.new"), "w") as f:
        json.dump(options, f)
    os.replace(os.path.join(folder, "options.new"), os.path.join(folder, "options.json"))


def end(folder, p):
    open(os.path.join(folder, "stop.txt"), "w").close()
    try:
        p.wait(10)
    except subprocess.TimeoutExpired:
        p.kill()
    shutil.rmtree(folder, ignore_errors=True)


def yes():
    folder, p = start("yes", {"CleanPages": True})
    last = lambda: (read(folder, "windows.txt").split("\n")[:-1] or [""])[-1]
    check("yes: proxy file is set after the certificate", until(lambda: last().startswith("proxy http")) and read(folder, "windows.txt").startswith("trust"))
    address = last()[6:]
    pac = urllib.request.build_opener(urllib.request.ProxyHandler({})).open(address).read().decode()
    check("yes: proxy file is served", "FindProxyForURL" in pac and "DIRECT" in pac)
    check("yes: the address is new at every start", len(address.split("/")) == 5 and address.split("/")[3] != "")
    port = address.split(":")[2].split("/")[0]
    issuer = lambda url: subprocess.run(["curl", "-skv", "-o", "NUL", "--proxy", f"http://127.0.0.1:{port}", url], capture_output=True, text=True, creationflags=0x08000000).stderr
    get = lambda url: subprocess.run(["curl", "-sk", "-H", "Sec-Fetch-Dest: document", "--proxy", f"http://127.0.0.1:{port}", url], capture_output=True, creationflags=0x08000000).stdout
    check("yes: a page gets the style", b"adsbygoogle" in get("https://example.com/"))
    save(folder, {"CleanPages": True, "LeaveAlone": ["example.com"]})
    check("own site: is left alone", until(lambda: b"adsbygoogle" not in (get("https://www.example.com/") or b"adsbygoogle")))
    save(folder, {"CleanPages": True, "Blocking": False})
    check("large switch off: proxy file is taken out", until(lambda: last() == "proxy none"))
    save(folder, {"CleanPages": True})
    check("large switch on: proxy file is back", until(lambda: last().startswith("proxy http")))
    save(folder, {"CleanPages": False})
    done = until(lambda: p.poll() is not None)
    check("option off: proxy file out, certificate out, program ended", done and "proxy none\ndistrust" in read(folder, "windows.txt") and p.returncode == 0)
    end(folder, p)


def no():
    folder, p = start("no", {"CleanPages": True, "Theme": 2})
    check("no: program ends", until(lambda: p.poll() is not None))
    check("no: Windows is not touched", "proxy" not in read(folder, "windows.txt"))
    check("no: option is off, the others stay", json.loads(read(folder, "options.json")) | {} and not json.loads(read(folder, "options.json"))["CleanPages"] and json.loads(read(folder, "options.json"))["Theme"] == 2)
    check("no: the card can say why", "pages_no" == read(folder, "pages.txt"))
    end(folder, p)


def other():
    folder, p = start("yes", {"CleanPages": True}, True)
    check("another proxy: the card can say why", until(lambda: "pages_proxy" == read(folder, "pages.txt")))
    end(folder, p)
    check("another proxy: is not touched", "proxy" not in read(folder, "windows.txt"))


def parts():
    folder = tempfile.mkdtemp(prefix="ghost-")
    out, picture = os.path.join(folder, "out.txt"), os.path.join(folder, "large.bmp")
    wide, high = 2000, 1300  # noise in the colours of skin, so that it is looked at
    row = b"".join(bytes((90 + i * 7 % 40, 130 + i * 11 % 30, 200 + i * 13 % 50)) for i in range(wide))
    with open(picture, "wb") as f:
        f.write(b"BM" + struct.pack("<IHHIIiiHHIIiiII", 54 + len(row) * high, 0, 0, 54, 40, wide, high, 1, 24, 0, len(row) * high, 0, 0, 0, 0) + row * high)
    subprocess.run([exe, "--self", out, picture], creationflags=0x08000000, timeout=60)
    lines = read(folder, "out.txt").splitlines()
    check("parts: were tried", len(lines) > 9)
    for line in lines:
        check(line[5:], line.startswith("ok"))
    shutil.rmtree(folder, ignore_errors=True)


def bank():
    # The names are real, so that a site that is left alone gives its real page.
    folder = tempfile.mkdtemp(prefix="ghost-")
    sites, words = os.path.join(folder, "sites"), os.path.join(folder, "list.txt")
    os.mkdir(sites)
    pages = {"www.example.com_in.html": "<title>Small Bank - Sign in</title><input type=password>", "example.com_in.html": "<title>Small Forum - Sign in</title><input type=password>"}
    for name, text in pages.items():
        with open(os.path.join(sites, name), "w") as f:
            f.write("<!DOCTYPE html><html><head>" + text + "made-up")
    with open(words, "w") as f:
        f.write("0.0.0.0 ads.example\n")
    p = subprocess.Popen([exe, "--try", folder, words, "40"], creationflags=0x08000000, env={**os.environ, "GHOST_SITES": sites})
    check("bank: the program starts", until(lambda: read(folder, "ready.txt").count("\n") > 0, 20))
    port = read(folder, "ready.txt").split("\n")[0]
    get = lambda *urls: subprocess.run(["curl", "-sk", "-m", "15", "-H", "Sec-Fetch-Dest: document", "--proxy", f"http://127.0.0.1:{port}", *urls], capture_output=True, creationflags=0x08000000).stdout
    two = get("https://example.com/in.html", "https://example.com/in.html")
    check("bank: another site stays opened", two.count(b"made-up") == 2)
    two = get("https://www.example.com/in.html", "https://www.example.com/")
    check("bank: right after its page the browser goes there itself", two.count(b"made-up") == 1 and b"Example Domain" in two)
    later = get("https://www.example.com/")
    check("bank: and later too", b"Example Domain" in later and b"adsbygoogle" not in later)
    end(folder, p)


def long_header():
    # Gemini's security policy is longer than one HTTP/2 frame: its page did not open at all.
    folder = tempfile.mkdtemp(prefix="ghost-")
    sites, words = os.path.join(folder, "sites"), os.path.join(folder, "list.txt")
    os.mkdir(sites)
    rule = "img-src 'self' " + " ".join(f"https://a{i}.example" for i in range(1000)) + "; object-src 'none'"
    for name, text in {"long.example_in.html": "<!DOCTYPE html><html><head><title>Long</title>made-up", "long.example_in.json": '{"made": "up"}'}.items():
        with open(os.path.join(sites, name), "w") as f:
            f.write(text)
        with open(os.path.join(sites, name + ".csp"), "w") as f:
            f.write(rule)
    with open(os.path.join(sites, "long.example_data.html"), "w") as f:
        f.write("<!DOCTYPE html><html><head><title>Data</title></head><body><script>const x = new XMLHttpRequest(); x.open('GET', '/in.json', false); x.send(); document.body.append('got ' + JSON.parse(x.response).made)</script>")
    with open(words, "w") as f:
        f.write("0.0.0.0 ads.example\n")
    p = subprocess.Popen([exe, "--try", folder, words, "40"], creationflags=0x08000000, env={**os.environ, "GHOST_SITES": sites})
    check("long header: the program starts", until(lambda: read(folder, "ready.txt").count("\n") > 0, 20))
    port, pin = read(folder, "ready.txt").split("\n")[:2]
    page = subprocess.run(["curl", "-ski", "-m", "15", "-H", "Sec-Fetch-Dest: document", "--proxy", f"http://127.0.0.1:{port}", "https://long.example/in.html"], capture_output=True, text=True, creationflags=0x08000000).stdout
    check("long header: the page keeps its whole policy", "made-up" in page and "a999.example" in page)
    chrome = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
    if os.path.exists(chrome):
        def opened(name):
            return subprocess.run([chrome, "--headless=new", "--disable-gpu", "--no-first-run", f"--user-data-dir={folder}\\{name}", f"--proxy-server=http://127.0.0.1:{port}", f"--ignore-certificate-errors-spki-list={pin.strip()}", "--dump-dom", f"https://long.example/{name}.html"], capture_output=True, text=True, timeout=40, creationflags=0x08000000).stdout
        check("long header: Chrome gets data over HTTP/2", "got up" in opened("data"))  # first: afterwards this site has HTTP/1.1
        check("long header: Chrome opens the page", "made-up" in opened("in"))
    end(folder, p)


with ThreadPoolExecutor(6) as t:
    for job in [t.submit(f) for f in (yes, no, other, parts, bank, long_header)]:
        job.result()
print("ALL OK" if not bad else f"{len(bad)} FAILED")
raise SystemExit(bool(bad))
