// Videos, and pictures that a page makes by itself: now and then one small frame is looked at by the app on this PC.
// Blurred and without sound while it shows a naked person or sex.
(() => {
  const path = 'LOOK?' + location.hostname, send = window.fetch, side = 384;
  let gone = false;
  const fresh = () => Object.assign(document.createElement('canvas'), { width: side, height: side });
  let paper = fresh();
  // true or false, or nothing if it cannot be known
  const ask = async e => {
    const draw = paper.getContext('2d', { willReadFrequently: true });
    let file;
    try {
      draw.drawImage(e, 0, 0, side, side);
      const text = atob(paper.toDataURL('image/jpeg', 0.85).split(',')[1]);
      file = Uint8Array.from(text, c => c.charCodeAt(0));
    } catch { paper = fresh(); return; } // the page itself may not read this one; the paper is spoiled by it
    try {
      const said = await (await send.call(window, path, { method: 'POST', body: file, credentials: 'omit', cache: 'no-store' })).text();
      if (said === '1' || said === '0') return said === '1';
    } catch { }
    gone = true; // the app does not listen here
  };
  const large = e => { const r = e.getBoundingClientRect(); return r.width >= 100 && r.height >= 100 && r.bottom > 0 && r.top < innerHeight; };
  const blur = (e, on) => on ? e.style.setProperty('filter', 'blur(40px)', 'important') : e.style.removeProperty('filter');

  const state = new WeakMap();
  const wait = ms => new Promise(a => setTimeout(a, ms));
  // The next frame that is shown, or a moment if there is none
  const frame = v => new Promise(a => { const t = setTimeout(a, 400); v.requestVideoFrameCallback?.(() => { clearTimeout(t); a(); }); });
  const tiny = Object.assign(document.createElement('canvas'), { width: 12, height: 12 });
  let small = tiny.getContext('2d', { willReadFrequently: true });
  // How much the picture has changed since the last look, from 0 to 255
  const changed = (v, s) => {
    small.drawImage(v, 0, 0, 12, 12);
    const now = small.getImageData(0, 0, 12, 12).data;
    let sum = 0;
    if (s.last) for (let i = 0; i < now.length; i++) sum += Math.abs(now[i] - s.last[i]);
    s.now = now;
    return s.last ? sum / 432 : 255;
  };
  const show = (v, s) => {
    const hide = s.covered || s.unsure;
    if (hide !== s.hidden) { s.hidden = hide; blur(v, hide); }
  };
  const follow = async v => {
    if (gone || !(v instanceof HTMLVideoElement) || v.srcObject || v.readyState < 2 || state.get(v)?.runs) return; // a call with somebody is private
    let s = state.get(v);
    if (!s || s.from !== v.currentSrc) {
      if (s?.covered) v.muted = s.muted;
      s = { from: v.currentSrc, hidden: !!s?.hidden, covered: false, unsure: true, clean: 0, muted: false, last: null, at: 0 };
      state.set(v, s);
    }
    s.runs = true;
    // Blurred until its first frame has been looked at
    show(v, s);
    const cover = on => {
      if (on !== s.covered) {
        s.covered = on;
        if (on) { s.muted = v.muted; v.muted = true; s.met = true; } else v.muted = s.muted;
      }
      s.unsure = false;
      show(v, s);
    };
    const same = () => v.isConnected && s.from === v.currentSrc;
    while (!gone && same()) {
      if (!document.hidden && large(v)) {
        let difference;
        try { difference = changed(v, s); } catch { small = Object.assign(document.createElement('canvas'), { width: 12, height: 12 }).getContext('2d', { willReadFrequently: true }); }
        const late = performance.now() - s.at;
        // At once when the scene changes, and otherwise once a second
        if (difference === undefined || difference > 14 || late > 1000) {
          // In a video that has shown such a thing, a new scene is blurred until it is known.
          if (s.met && difference > 14) { s.unsure = true; show(v, s); }
          const adult = await ask(v);
          if (!same()) break;
          s.last = s.now; s.at = performance.now();
          if (adult === undefined) {
            // Its picture has been looked at on the way here. The cover is known by its size.
            let known = false;
            if (v.poster && !gone) { const i = new Image(); i.src = v.poster; try { await i.decode(); known = i.naturalWidth === 1200 && i.naturalHeight === 901; } catch { } }
            cover(known);
            break;
          }
          if (adult) { s.clean = 0; cover(true); }
          else if (!s.covered) cover(false);
          else { s.unsure = false; if (++s.clean >= (s.sure ? 3 : 1)) cover(false); }
          if (adult && s.before) s.sure = true; else if (!s.covered) s.sure = false;
          s.before = adult;
        }
      }
      if (s.covered && !v.muted) v.muted = true;
      if (v.paused || v.ended) break;
      await wait(100);
      await frame(v);
    }
    if (gone) cover(false);
    s.runs = false;
    if (!same() && v.isConnected) follow(v);
  };
  const picture = async i => {
    if (gone || !(i instanceof HTMLImageElement) || !/^(blob|data):/.test(i.currentSrc) || i.naturalWidth < 100 || i.naturalHeight < 100) return;
    const from = i.currentSrc;
    if (await ask(i)) { if (i.currentSrc === from) { blur(i, true); state.set(i, true); } }
    else if (state.has(i)) { blur(i, false); state.delete(i); }
  };
  const listen = root => {
    for (const name of ['loadeddata', 'playing', 'seeked']) root.addEventListener(name, e => follow(e.target), true);
    root.addEventListener('volumechange', e => { if (state.get(e.target)?.covered && !e.target.muted) e.target.muted = true; }, true);
    root.addEventListener('load', e => picture(e.target), true);
  };
  const attach = Element.prototype.attachShadow;
  Element.prototype.attachShadow = new Proxy(attach, { apply(make, self, args) { const root = Reflect.apply(make, self, args); listen(root); return root; } });
  listen(document);
  const ready = at => { for (const e of at.querySelectorAll('*')) if (e.shadowRoot) { listen(e.shadowRoot); e.shadowRoot.querySelectorAll('video').forEach(follow); ready(e.shadowRoot); } };
  document.addEventListener('DOMContentLoaded', () => { ready(document); document.querySelectorAll('video').forEach(follow); });
})();
