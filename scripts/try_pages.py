# Opens pages through the page cleaner in a hidden Chrome with a profile of its own. Changes nothing in Windows.
# try_pages.py <folder for results> [url ...]
import concurrent.futures as cf, os, re, shutil, subprocess, sys, tempfile, time

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = sys.argv[1]
urls = sys.argv[2:] or ["https://example.com/", "https://en.wikipedia.org/wiki/Ghost"]
os.makedirs(out, exist_ok=True)
work = tempfile.mkdtemp(prefix="ghost-")
hidden = 0x08000000
exe = rf"{root}\dist\AdBlocker.Pages.exe"
server = subprocess.Popen([exe, "--try", work, rf"{root}\lists\stevenblack\hosts", "90"], creationflags=hidden)
ready = os.path.join(work, "ready.txt")


def curl(url):
    r = subprocess.run(["curl", "-sSk", "--max-time", "12", "--proxy", f"http://127.0.0.1:{port}", "-o", "NUL", "-H", "Sec-Fetch-Dest: document",
                        "-w", "%{http_code} http/%{http_version} %{size_download} B %{time_total} s", url], capture_output=True, text=True, creationflags=hidden)
    return f"curl   {url}: {r.stdout} {r.stderr.strip()}"


def chrome(n, url):
    page = os.path.join(out, f"{n}.html")
    with open(page, "wb") as f, open(os.path.join(out, f"{n}.err"), "wb") as e:
        p = subprocess.Popen([r"C:\Program Files\Google\Chrome\Application\chrome.exe", "--headless=new", "--disable-gpu", "--no-first-run", "--mute-audio",
                              "--window-size=1280,900", f"--user-data-dir={work}\\c{n}", f"--proxy-pac-url=http://127.0.0.1:{port}/ad-blocker-ghost.pac",
                              f"--ignore-certificate-errors-spki-list={pin}", "--timeout=9000", "--dump-dom", url], stdout=f, stderr=e, creationflags=hidden)
        try:
            p.wait(25)
            note = ""
        except subprocess.TimeoutExpired:
            subprocess.run(["taskkill", "/T", "/F", "/PID", str(p.pid)], capture_output=True, creationflags=hidden)
            note = " (stopped after 25 s)"
    html = open(page, encoding="utf-8", errors="replace").read()
    title = re.search(r"<title[^>]*>([^<]*)", html)
    return f"chrome {url}: {len(html) // 1024} KB, style: {'.adsbygoogle:not(.adsbox' in html}, title: {title.group(1).strip() if title else '-'}{note}"


try:
    for _ in range(50):
        if os.path.exists(ready) and os.path.getsize(ready):
            break
        time.sleep(0.1)
    port, pin = open(ready).read().split()
    with cf.ThreadPoolExecutor(6) as pool:
        for line in list(pool.map(curl, urls)) + list(pool.map(lambda a: chrome(*a), enumerate(urls, 1))):
            print(line)
finally:
    open(os.path.join(work, "stop.txt"), "w").close()
    try:
        server.wait(8)
    except subprocess.TimeoutExpired:
        server.kill()
    done = os.path.join(work, "cleaned.txt")
    print("page cleaner:", open(done).read() if os.path.exists(done) else "no report")
    shutil.rmtree(work, ignore_errors=True)
