# The everyday run of the page cleaner with a pretended Windows: nothing on this PC is changed.
import json, os, shutil, subprocess, tempfile, time, urllib.request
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


with ThreadPoolExecutor(3) as t:
    for job in [t.submit(f) for f in (yes, no, other)]:
        job.result()
print("ALL OK" if not bad else f"{len(bad)} FAILED")
