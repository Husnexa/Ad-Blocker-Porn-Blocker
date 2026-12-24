# Plays YouTube videos in a hidden, muted Chrome with a new profile: once through the page cleaner, once without.
# Reports whether the video runs and whether an advert was shown. try_youtube.py [video id ...]
import asyncio, json, os, shutil, subprocess, sys, tempfile, time, urllib.request
import websockets

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
more = [a for a in sys.argv[1:] if a.startswith("--")]
videos = [a for a in sys.argv[1:] if not a.startswith("--")] or ["jNQXAC9IVRw", "kJQP7kiw5Fk", "9bZkp7q19f0"]
hidden = 0x08000000
work = tempfile.mkdtemp(prefix="ghost-")
server = subprocess.Popen([rf"{root}\dist\AdBlocker.Pages.exe", "--try", work, os.environ.get("GHOST_LIST", rf"{root}\lists\stevenblack\hosts"), "80", *more], creationflags=hidden)
LOOK = """(()=>{const v=document.querySelector('video'),p=document.querySelector('#movie_player');
const e=document.querySelector('ytd-enforcement-message-view-model,.yt-playability-error-supported-renderers');
return JSON.stringify({t:v?+v.currentTime.toFixed(1):-1,d:v?Math.round(v.duration||0):0,ad:!!(p&&p.classList.contains('ad-showing')),
boxes:[...document.querySelectorAll('ytd-ad-slot-renderer,#player-ads')].filter(x=>x.offsetHeight>0).length,wall:e?e.innerText.slice(0,90):''})})()"""


async def play(video, port, pin):
    name = f"{video}-{'with' if port else 'without'}"
    folder = os.path.join(work, name)
    args = ["C:/Program Files/Google/Chrome/Application/chrome.exe", "--headless=new", "--mute-audio", "--no-first-run", "--autoplay-policy=no-user-gesture-required",
            "--window-size=1280,900", "--remote-debugging-port=0", f"--user-data-dir={folder}", "about:blank"]
    if not port and os.environ.get("GHOST_NO_QUIC"):
        args[1:1] = ["--disable-quic"]
    if port:
        args[1:1] = [f"--proxy-pac-url=http://127.0.0.1:{port}/ad-blocker-ghost.pac", f"--ignore-certificate-errors-spki-list={pin}"]
    chrome = subprocess.Popen(args, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=hidden)
    try:
        note = os.path.join(folder, "DevToolsActivePort")
        for _ in range(100):
            if os.path.exists(note) and os.path.getsize(note):
                break
            await asyncio.sleep(0.1)
        dev = open(note).read().split()[0]
        tabs = json.load(urllib.request.urlopen(f"http://127.0.0.1:{dev}/json"))
        async with websockets.connect(next(t for t in tabs if t["type"] == "page")["webSocketDebuggerUrl"], max_size=None) as ws:
            async def ask(n, method, **params):
                await ws.send(json.dumps({"id": n, "method": method, "params": params}))
                while (m := json.loads(await ws.recv())).get("id") != n:
                    pass
                return m
            await ask(1, "Page.navigate", url=f"https://www.youtube.com/watch?v={video}")
            seen, adverts, begin = [], 0, time.time()
            for n in range(2, 16):
                await asyncio.sleep(1)
                state = json.loads((await ask(n, "Runtime.evaluate", expression=LOOK))["result"]["result"].get("value") or "{}")
                seen.append(state.get("t"))
                adverts += state.get("ad", False)
            return f"{name:22} times {seen} length {state['d']} s, advert seen {adverts}x, boxes {state['boxes']} {state['wall']}"
    except Exception as e:
        return f"{name:22} error {type(e).__name__}: {e}"
    finally:
        subprocess.run(["taskkill", "/T", "/F", "/PID", str(chrome.pid)], capture_output=True, creationflags=hidden)


async def main():
    ready = os.path.join(work, "ready.txt")
    while not (os.path.exists(ready) and os.path.getsize(ready)):
        await asyncio.sleep(0.1)
    port, pin = open(ready).read().split()
    for line in await asyncio.gather(*[play(v, p, pin) for v in videos for p in ((None,) if os.environ.get("GHOST_NO_QUIC") else (port,) if more else (port, None))]):
        print(line)

try:
    asyncio.run(asyncio.wait_for(main(), 60))
finally:
    open(os.path.join(work, "stop.txt"), "w").close()
    try:
        server.wait(8)
    except subprocess.TimeoutExpired:
        server.kill()
    time.sleep(0.5)
    shutil.rmtree(work, ignore_errors=True)
