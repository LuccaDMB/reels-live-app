(() => {
  if (window.__reelsInstagramDetectorLoaded) return;
  window.__reelsInstagramDetectorLoaded = true;

  // Accepts /reel/<code>/, /reels/<code>/, /tv/<code>/ and /p/<code>/ (with or without the author prefix).
  const REEL_REGEX = /instagram\.com\/(?:([A-Za-z0-9._-]+)\/)?(p|reels?|tv)\/([A-Za-z0-9_-]{5,30})/i;
  const POST_REGEX = /instagram\.com\/(?:[A-Za-z0-9._-]+\/)?p\//i;
  let lastKey = '';

  function findActiveReel() {
    const match = location.href.match(REEL_REGEX);
    if (!match) return null;
    const kind = match[2].toLowerCase();
    const code = match[3];
    let author = '';
    if (match[1] && !['p', 'reel', 'reels', 'tv', 'stories', 'explore'].includes(match[1].toLowerCase())) {
      author = match[1];
    }
    const urlKind = kind === 'p' || kind === 'tv' ? kind : 'reel';
    return {
      code,
      author,
      kind,
      url: `https://www.instagram.com/${urlKind}/${code}/`
    };
  }

  function report(force = false) {
    const info = findActiveReel();
    if (!info) return;
    const key = `${info.code}|${info.author}|${info.kind}`;
    if (!force && key === lastKey) return;
    lastKey = key;
    chrome.runtime.sendMessage({ type: 'REEL_DETECTED', payload: info }).catch(() => {});
  }

  function simulateEscape() {
    const init = { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true };
    for (const type of ['keydown', 'keyup']) {
      const ev = new KeyboardEvent(type, init);
      try {
        Object.defineProperty(ev, 'keyCode', { get: () => 27 });
        Object.defineProperty(ev, 'which', { get: () => 27 });
      } catch {}
      const target = document.activeElement && document.activeElement !== document.body ? document.activeElement : document;
      target.dispatchEvent(ev);
    }
  }

  function skipToNext() {
    // /p/ posts advance with ESC (closes the post view / moves to the next one).
    if (POST_REGEX.test(location.href)) {
      simulateEscape();
      setTimeout(() => report(true), 700);
      return;
    }

    const buttons = Array.from(document.querySelectorAll('button, [role="button"]'));
    const nextBtn = buttons.find((b) => {
      const label = (b.getAttribute('aria-label') || b.innerText || '').toLowerCase();
      return label === 'next' || label === 'avançar' || label.includes('next reel') || label.includes('próximo');
    });
    if (nextBtn) {
      nextBtn.click();
      setTimeout(() => report(true), 600);
      return;
    }

    const opts = { key: 'ArrowDown', code: 'ArrowDown', keyCode: 40, which: 40, bubbles: true, cancelable: true };
    document.dispatchEvent(new KeyboardEvent('keydown', opts));
    document.dispatchEvent(new KeyboardEvent('keyup', opts));

    const scroller = Array.from(document.querySelectorAll('main, div')).find((el) => {
      const st = getComputedStyle(el);
      return (st.overflowY === 'scroll' || st.overflowY === 'auto') && el.scrollHeight > el.clientHeight + 200;
    });
    if (scroller) scroller.scrollBy({ top: Math.round(window.innerHeight * 0.9), behavior: 'smooth' });
    else window.scrollBy({ top: Math.round(window.innerHeight * 0.9), behavior: 'smooth' });

    setTimeout(() => report(true), 700);
  }

  const origPush = history.pushState;
  history.pushState = function (...a) { origPush.apply(this, a); setTimeout(() => report(false), 180); };
  const origReplace = history.replaceState;
  history.replaceState = function (...a) { origReplace.apply(this, a); setTimeout(() => report(false), 180); };
  window.addEventListener('popstate', () => setTimeout(() => report(false), 180));

  chrome.runtime.onMessage.addListener((msg, _s, sendResponse) => {
    if (msg?.type === 'SKIP_REEL') {
      skipToNext();
      sendResponse({ ok: true });
    }
  });

  report(true);
  setInterval(() => report(false), 450);
})();
