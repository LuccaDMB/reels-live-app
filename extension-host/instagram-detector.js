(() => {
  if (window.__reelsInstagramDetectorLoaded) return;
  window.__reelsInstagramDetectorLoaded = true;

  const REEL_REGEX = /instagram\.com\/(?:([A-Za-z0-9._-]+)\/)?reels?\/([A-Za-z0-9_-]{5,30})/i;
  let lastKey = '';

  function findActiveReel() {
    const match = location.href.match(REEL_REGEX);
    if (!match) return null;
    const code = match[2];
    let author = '';
    if (match[1] && !['p', 'reel', 'reels', 'stories', 'explore'].includes(match[1].toLowerCase())) {
      author = match[1];
    }
    return {
      code,
      author,
      url: `https://www.instagram.com/reel/${code}/`
    };
  }

  function report(force = false) {
    const info = findActiveReel();
    if (!info) return;
    const key = `${info.code}|${info.author}`;
    if (!force && key === lastKey) return;
    lastKey = key;
    chrome.runtime.sendMessage({ type: 'REEL_DETECTED', payload: info }).catch(() => {});
  }

  function skipToNext() {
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
