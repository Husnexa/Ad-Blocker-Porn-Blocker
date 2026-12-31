(() => {
  // Stops tabs that a page opens to a foreign site by itself. Real links a person clicks still work.
  const known = new Set(['google.com', 'facebook.com', 'apple.com', 'microsoft.com', 'microsoftonline.com', 'live.com', 'github.com', 'gitlab.com', 'x.com', 'twitter.com',
    'linkedin.com', 'instagram.com', 'whatsapp.com', 'wa.me', 't.me', 'telegram.org', 'telegram.me', 'reddit.com', 'pinterest.com', 'discord.com', 'slack.com', 'yahoo.com', 'amazon.com',
    'paypal.com', 'stripe.com', 'shopify.com', 'wise.com', 'youtube.com', 'youtu.be', 'spotify.com', 'twitch.tv', 'vk.com', 'okta.com', 'auth0.com', 'dropbox.com', 'zoom.us']);
  const site = host => {
    const parts = host.toLowerCase().split('.');
    if (/^[\d.]+$/.test(host) || parts.length < 3) return host.toLowerCase();
    const two = parts.at(-1).length === 2 && /^(com?|net|org|gov|gob|edu|ac)$/.test(parts.at(-2));
    return parts.slice(two ? -3 : -2).join('.');
  };
  const here = site(location.hostname);
  const foreign = address => {
    try {
      const to = new URL(address, document.baseURI);
      return /^https?:$/.test(to.protocol) && site(to.hostname) !== here && !known.has(site(to.hostname)) ? to : null;
    } catch { return null; }
  };
  // A large advert network changes its addresses every day, but always reads its order from this name.
  Object.defineProperty(window, 'atOptions', { get: () => undefined, set() {} });

  const newTab = name => !!name && !/^_(self|top|parent)$/i.test(name);
  const realOpen = window.open, realClick = HTMLElement.prototype.click;

  let note, count = 0, last, timer;
  const tell = to => {
    last = to; count++;
    if (!document.documentElement) return;
    if (!note) {
      const box = document.createElement('div');
      box.style.cssText = 'all:initial;position:fixed;right:16px;bottom:16px;z-index:2147483647';
      const inside = box.attachShadow({ mode: 'closed' });
      const card = document.createElement('div');
      card.style.cssText = 'display:flex;gap:12px;align-items:center;max-width:min(380px,calc(100vw - 32px));box-sizing:border-box;padding:10px 12px 10px 16px;border-radius:12px;background:#090c12;color:#f2f5f9;border:1px solid #2b3442;font:14px/1.4 "Segoe UI",system-ui,sans-serif';
      card.dir = 'SIDE';
      const text = document.createElement('span');
      text.style.cssText = 'overflow-wrap:anywhere';
      const open = document.createElement('button');
      open.textContent = 'OPEN';
      open.style.cssText = 'flex:none;border:0;border-radius:99px;padding:6px 14px;background:#0b2447;color:#3d9bff;font:600 13px "Segoe UI",system-ui,sans-serif;cursor:pointer';
      open.addEventListener('click', e => { if (e.isTrusted) realOpen.call(window, last.href, '_blank', 'noopener'); box.remove(); });
      for (const kind of ['pointerdown', 'mousedown', 'mouseup', 'click']) box.addEventListener(kind, e => e.stopPropagation());
      card.append(text, open); inside.append(card);
      note = { box, text };
    }
    note.text.textContent = 'NOTE'.replace('{0}', count);
    document.documentElement.append(note.box);
    clearTimeout(timer);
    timer = setTimeout(() => note.box.remove(), 5000);
  };

  // The page believes its tab is open; otherwise many pages would send this tab to the advert instead.
  const pretend = () => {
    const win = { closed: false, opener: null, name: '', length: 0, location: { href: 'about:blank', assign() {}, replace() {}, reload() {} } };
    for (const name of ['focus', 'blur', 'postMessage', 'moveTo', 'resizeTo', 'moveBy', 'resizeBy', 'addEventListener', 'removeEventListener', 'stop', 'print']) win[name] = () => {};
    win.close = () => { win.closed = true; };
    return win;
  };
  // Where a page that is written into an empty tab would send it: an address, true for "somewhere", or nothing.
  const leadsTo = page => {
    const refresh = page.querySelector('meta[http-equiv="refresh" i]')?.content ?? '';
    const moves = [...page.scripts].map(s => s.textContent).filter(s => /location|\.href|\bopen\s*\(/.test(s)).join('\n');
    const addresses = (refresh + '\n' + moves).match(/https?:\/\/[^\s"'<>\\)]+/g) ?? [];
    const frames = [...page.querySelectorAll('iframe,frame')].map(f => f.src);
    const words = page.body?.cloneNode(true);
    words?.querySelectorAll('script,style,noscript').forEach(e => e.remove());
    const shows = !!words && (!!words.textContent.trim() || !!words.querySelector('img,svg,canvas,video,object,embed,form'));
    return addresses.map(foreign).find(Boolean) ?? (shows ? null : frames.map(foreign).find(Boolean))
      ?? (shows || frames.length || (!moves && !refresh && page.querySelector('script[src]')) ? null : true);
  };

  // An empty tab gets its address or its page later. It is opened once that is there and is not a foreign address.
  const later = (name, features) => {
    let real = null, written = '', timer = 0;
    const own = pretend(), paper = document.implementation.createHTMLDocument('');
    const show = () => {
      clearTimeout(timer);
      if (real || own.closed) return real;
      const to = leadsTo(written ? new DOMParser().parseFromString(written, 'text/html') : paper);
      if (to) { if (to !== true) { tell(to); written = ''; } return null; }
      real = realOpen.call(window, '', name, features);
      if (!real) return null;
      guard(real);
      real.document.write(written || paper.documentElement.outerHTML);
      real.document.close();
      for (const key of ['onload', 'onafterprint', 'onbeforeunload', 'name']) if (own[key]) real[key] = own[key];
      return real;
    };
    const soon = () => { clearTimeout(timer); timer = setTimeout(show, 60); };
    const go = address => {
      clearTimeout(timer);
      const to = foreign(address);
      if (to) { real?.close(); real = null; tell(to); }
      else if (real) real.location = address;
      else real = realOpen.call(window, address, name, features);
    };
    const place = new Proxy({ assign: go, replace: go, reload() {}, toString: () => 'about:blank' }, {
      get: (at, key) => key in at ? at[key] : real ? real.location[key] : key === 'href' ? 'about:blank' : '',
      set: (at, key, value) => { if (key === 'href') go(String(value)); return true; },
    });
    const write = (...parts) => { if (real) real.document.write(...parts); else { written += parts.join(''); soon(); } };
    const sheet = new Proxy(paper, {
      get(page, key) {
        if (key === 'location') return place;
        if (key === 'write' || key === 'writeln') return write;
        if (key === 'open') return () => { written = ''; return sheet; };
        if (key === 'close') return () => { show(); };
        if (key === 'defaultView') return win;
        soon();
        const value = page[key];
        return typeof value === 'function' ? value.bind(page) : value;
      },
      set(page, key, value) { if (key === 'location') go(String(value)); else { page[key] = value; soon(); } return true; },
    });
    const win = new Proxy(own, {
      get(at, key) {
        if (key === 'location') return place;
        if (real) { const value = real[key]; return typeof value === 'function' ? value.bind(real) : value; }
        if (key === 'document') return sheet;
        if (key === 'print') return () => show()?.print();
        return at[key];
      },
      set(at, key, value) {
        if (key === 'location') go(String(value)); else if (real) real[key] = value; else at[key] = value;
        return true;
      },
    });
    return win;
  };

  const guard = win => {
    win.open = new Proxy(win.open, {
      apply(open, self, args) {
        const address = args[0] === undefined || args[0] === null ? '' : String(args[0]);
        const name = args[1] === undefined ? '_blank' : String(args[1]);
        if (/^_(self|top|parent)$/i.test(name)) return Reflect.apply(open, self, args);
        if (address === '' || address === 'about:blank') return later(name, args[2]);
        const to = foreign(address);
        if (!to) return Reflect.apply(open, self, args);
        tell(to);
        return pretend();
      },
    });
  };
  guard(window);

  // A page can open its own address that then sends on to a blocked site. That window closes itself (BlockedPage.cs) and says so here.
  window.addEventListener('message', e => {
    const from = e.data?.ghostStopped;
    if (typeof from !== 'string' || from !== e.origin) return;
    e.stopImmediatePropagation();
    if (foreign(from)) tell(new URL(from));
  });

  // Some adverts fetch an untouched "open" out of an empty frame.
  const seen = new WeakSet();
  const frame = Object.getOwnPropertyDescriptor(HTMLIFrameElement.prototype, 'contentWindow');
  Object.defineProperty(HTMLIFrameElement.prototype, 'contentWindow', { ...frame, get: new Proxy(frame.get, {
    apply(get, self, args) {
      const win = Reflect.apply(get, self, args);
      try { if (win && !seen.has(win) && win.location.href === 'about:blank') { seen.add(win); guard(win); } } catch { }
      return win;
    },
  }) });

  const bad = link => link instanceof HTMLAnchorElement && newTab(link.target) ? foreign(link.href) : null;
  HTMLElement.prototype.click = new Proxy(HTMLElement.prototype.click, {
    apply(click, self, args) {
      const to = bad(self);
      if (to) tell(to); else return Reflect.apply(click, self, args);
    },
  });
  EventTarget.prototype.dispatchEvent = new Proxy(EventTarget.prototype.dispatchEvent, {
    apply(send, self, args) {
      const to = args[0]?.type === 'click' ? bad(self) : null;
      if (!to) return Reflect.apply(send, self, args);
      tell(to);
      return true;
    },
  });
  HTMLFormElement.prototype.submit = new Proxy(HTMLFormElement.prototype.submit, {
    apply(submit, self, args) {
      const to = newTab(self.target) ? foreign(self.action) : null;
      if (to) tell(to); else return Reflect.apply(submit, self, args);
    },
  });

  // Some adverts lay an invisible sheet over the page that takes every click until an advert has opened.
  // Once its advert was stopped, the sheet is lifted and the click goes to what the person saw.
  const isSheet = e => {
    if (!(e instanceof HTMLElement) || e === document.body || e === document.documentElement || e.innerText.trim() || e.querySelector('img,video,svg,canvas,iframe,input,button')) return false;
    const r = e.getBoundingClientRect(), look = getComputedStyle(e);
    return r.width * r.height > innerWidth * innerHeight * 0.5 && /^(absolute|fixed)$/.test(look.position) && Number(look.zIndex) >= 100
      && (Number(look.opacity) < 0.05 || (look.backgroundImage === 'none' && /^(transparent|rgba\(.*, 0\))$/.test(look.backgroundColor)));
  };
  let before = 0, sheets = false;
  const lift = e => e.style.setProperty('pointer-events', 'none', 'important');
  window.addEventListener('pointerdown', () => { before = count; }, true);
  window.addEventListener('pointermove', e => { if (sheets && isSheet(e.target)) lift(e.target); }, { capture: true, passive: true });
  window.addEventListener('click', e => {
    const sheet = e.target;
    if (!e.isTrusted || !isSheet(sheet)) return;
    setTimeout(() => {
      if (count === before) return; // an ordinary sheet, such as the one behind a menu
      sheets = true;
      lift(sheet);
      let under = document.elementFromPoint(e.clientX, e.clientY);
      for (let i = 0; i < 5 && isSheet(under); i++) { lift(under); under = document.elementFromPoint(e.clientX, e.clientY); }
      if (!under || under === note?.box || under instanceof HTMLIFrameElement) return; // a frame takes the next click itself
      under.focus?.();
      if (under instanceof HTMLElement) realClick.call(under);
      else under.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, view: window }));
    });
  }, true);

  // A link that is laid invisibly over the page, or that changes its address under the finger.
  const linkAt = e => e.composedPath().find(n => n instanceof HTMLAnchorElement && n.href);
  let pressed, address;
  window.addEventListener('pointerdown', e => { pressed = linkAt(e); address = pressed?.href; }, true);
  window.addEventListener('click', e => {
    const link = e.isTrusted ? linkAt(e) : null;
    if (!link) return;
    const hidden = () => {
      const r = link.getBoundingClientRect();
      const wide = r.width * r.height > innerWidth * innerHeight * 0.35;
      return Number(getComputedStyle(link).opacity) < 0.05 || (wide && !link.innerText.trim() && !link.querySelector('img,video,svg,picture'));
    };
    if (bad(link) && hidden()) { e.preventDefault(); e.stopImmediatePropagation(); tell(foreign(link.href)); link.remove(); }
  }, true);
  window.addEventListener('click', e => {
    const link = e.isTrusted ? linkAt(e) : null;
    if (link && link === pressed && link.href !== address && foreign(link.href) && !foreign(address)) { tell(foreign(link.href)); link.href = address; }
  });

  // Adverts dressed up as "Verify you are human", laid over the page. They are known by their words and their place, not by an
  // address. Real checks come from a few known services or stand in the page itself; where one is on the page, nothing is touched.
  const asks = new RegExp([String.raw`\bcaptcha\b`, String.raw`\b(verify|confirm|prove|check)\b.{0,24}\b(you|you're|you’re)\b.{0,10}\b(human|not a robot)\b`, String.raw`\bnot a robot\b`,
    'no soy un robot', 'no eres un robot', 'eres humano', 'não sou um robô', 'você é humano', 'pas un robot', 'êtes humain', 'kein roboter', 'ein mensch sind', 'non sono un robot', 'bukan robot', 'robot değil',
    'nie jestem robotem', 'geen robot', 'не робот', 'вы человек', 'لست روبوت', 'أنك إنسان', 'ربات نیستم', 'روبوٹ نہیں', 'रोबोट नहीं', 'রোবট নই', 'ロボットではありません', '不是机器人', '不是機器人', '로봇이 아닙니다', 'không phải là (người máy|robot)', 'ไม่ใช่หุ่นยนต์'].join('|'), 'i');
  const service = 'script[src*="captcha" i],iframe[src*="captcha" i],script[src*="challenges.cloudflare.com"],iframe[src*="challenges.cloudflare.com"],script[src*="arkoselabs"],iframe[src*="arkoselabs"],script[src*="geetest"],script[src*="awswaf"],[data-sitekey]';
  const wordsOf = e => {
    let all = '';
    const walk = e.ownerDocument.createTreeWalker(e, NodeFilter.SHOW_TEXT);
    while (walk.nextNode() && all.length < 900) if (!/^(STYLE|SCRIPT|NOSCRIPT)$/.test(walk.currentNode.parentNode?.nodeName)) all += walk.currentNode.data + ' ';
    return all.replace(/\s+/g, ' ');
  };
  const drop = e => {
    if (!asks.test(wordsOf(e)) || document.querySelector(service)) return;
    // The largest part around these words that lies over the page and holds nothing else.
    let cover = null, from = null;
    for (let at = e; at && at !== document.body && at !== document.documentElement; from = at, at = at.parentNode ?? at.host ?? at.defaultView?.frameElement) {
      if (at.nodeType !== 1) continue; // the inside of a component or a frame
      if (at.localName !== 'iframe' && wordsOf(at).length > 700) break;
      if (at.querySelector('video,audio,textarea,input:not([type="checkbox"],[type="hidden"],[type="button"],[type="submit"])') || [...at.querySelectorAll('iframe')].some(f => f !== from && !f.contains(from))) break;
      const look = getComputedStyle(at);
      if (look.position === 'fixed' || (look.position === 'absolute' && Number(look.zIndex) >= 10)) cover = at;
    }
    cover?.style.setProperty('display', 'none', 'important');
  };
  const watched = new WeakSet();
  const watch = root => {
    if (!root || watched.has(root)) return;
    watched.add(root);
    const fresh = new Set();
    let waiting = false;
    const look = () => {
      waiting = false;
      for (const e of fresh) {
        if (e.localName === 'iframe') inside(e); else e.querySelectorAll('iframe').forEach(inside);
        if (e.isConnected) drop(e);
      }
      fresh.clear();
    };
    const add = e => {
      if (e.nodeType !== 1 || /^(html|head|body|script|style|link|meta)$/.test(e.localName) || fresh.size > 500) return;
      fresh.add(e);
      if (!waiting) { waiting = true; setTimeout(look, 80); }
    };
    new MutationObserver(all => { for (const { target, addedNodes } of all) for (const n of addedNodes) add(n.nodeType === 3 ? target : n); }).observe(root, { childList: true, subtree: true });
    for (const e of (root.body ?? root).children) add(e);
  };
  // Frames without an address of their own belong to the page.
  const inside = f => {
    const enter = () => { try { watch(f.contentDocument); if (f.contentDocument?.body) drop(f.contentDocument.body); } catch { } };
    if (!watched.has(f)) { watched.add(f); f.addEventListener('load', enter); }
    enter();
  };
  const attach = Element.prototype.attachShadow;
  Element.prototype.attachShadow = new Proxy(attach, { apply(make, self, args) { const root = Reflect.apply(make, self, args); watch(root); return root; } });
  watch(document);
})();
