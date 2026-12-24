// Videos in blurred posts stay without sound, also when the page or a click turns it on.
(() => {
  const marked = 'MARKED', media = HTMLMediaElement.prototype;
  const isMarked = at => {
    while (at) {
      if (at.closest?.(marked)) return true;
      at = at.getRootNode?.().host; // out of a component, into the page around it
    }
    return false;
  };
  const muted = Object.getOwnPropertyDescriptor(media, 'muted');
  const hush = e => { if (e instanceof HTMLMediaElement && !muted.get.call(e) && isMarked(e)) muted.set.call(e, true); };
  const listen = root => { for (const name of ['play', 'playing', 'volumechange']) root.addEventListener(name, e => hush(e.target), true); };
  // These events do not leave a component, so each one is listened to by itself.
  const attach = Element.prototype.attachShadow;
  Element.prototype.attachShadow = function (how) { const root = attach.call(this, how); listen(root); return root; };
  const own = new WeakSet(), play = media.play;
  media.play = function () {
    if (!own.has(this)) { own.add(this); for (const name of ['playing', 'volumechange']) this.addEventListener(name, () => hush(this)); }
    hush(this);
    return play.call(this);
  };
  Object.defineProperty(media, 'muted', { ...muted, set(on) { muted.set.call(this, on || isMarked(this)); } });
  listen(document);
  // Components that came ready with the page.
  const ready = at => { for (const e of at.querySelectorAll('*')) if (e.shadowRoot) { listen(e.shadowRoot); e.shadowRoot.querySelectorAll('video, audio').forEach(hush); ready(e.shadowRoot); } };
  document.addEventListener('DOMContentLoaded', () => ready(document));
})();
