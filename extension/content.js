(() => {
  const REEL_REGEX = /instagram\.com\/(?:([A-Za-z0-9._-]+)\/)?reels?\/([A-Za-z0-9_-]{5,30})/i;
  let lastKey = '';

  function findActiveReelMetadata() {
    const url = location.href;
    const match = url.match(REEL_REGEX);
    if (!match) return null;

    const code = match[2];
    let author = '';
    if (match[1] && !['p', 'reel', 'reels', 'stories', 'explore'].includes(match[1].toLowerCase())) {
      author = match[1];
    }

    // Try extracting author/caption near the most visible video element
    let caption = '';
    const videos = Array.from(document.querySelectorAll('video'));
    let bestVideo = null;
    let bestArea = 0;

    for (const v of videos) {
      const r = v.getBoundingClientRect();
      const visW = Math.max(0, Math.min(r.right, window.innerWidth) - Math.max(r.left, 0));
      const visH = Math.max(0, Math.min(r.bottom, window.innerHeight) - Math.max(r.top, 0));
      const area = visW * visH;
      if (area > bestArea) {
        bestArea = area;
        bestVideo = v;
      }
    }

    const scope = bestVideo ? (bestVideo.closest('article') || bestVideo.parentElement?.parentElement?.parentElement || document) : document;

    if (!author) {
      const links = scope.querySelectorAll('a[href^="/"]');
      for (const a of links) {
        const href = a.getAttribute('href') || '';
        const userMatch = href.match(/^\/([A-Za-z0-9._-]{2,30})\/?$/);
        if (userMatch && !['reels', 'explore', 'direct', 'stories', 'accounts', 'notifications', 'p'].includes(userMatch[1].toLowerCase())) {
          author = userMatch[1];
          break;
        }
      }
    }

    const h1 = scope.querySelector('h1');
    if (h1 && h1.innerText) {
      caption = h1.innerText.trim().slice(0, 180);
    }

    return {
      code,
      url: `https://www.instagram.com/reel/${code}/`,
      author,
      caption,
      source: 'extension'
    };
  }

  function reportCurrentReel(force = false) {
    const info = findActiveReelMetadata();
    if (!info) return;

    const key = `${info.code}|${info.author}|${info.caption}`;
    if (!force && key === lastKey) return;
    lastKey = key;

    chrome.runtime.sendMessage({ type: 'REEL_DETECTED', payload: info }).catch(() => {});
  }

  function skipToNextReel() {
    // 1. Try clicking explicit "Next" / "Avançar" button if Instagram provides one
    const buttons = Array.from(document.querySelectorAll('button, [role="button"]'));
    const nextBtn = buttons.find((b) => {
      const label = (b.getAttribute('aria-label') || b.innerText || '').toLowerCase();
      return label === 'next' || label === 'avançar' || label.includes('next reel') || label.includes('próximo');
    });
    if (nextBtn) {
      nextBtn.click();
      setTimeout(() => reportCurrentReel(true), 600);
      return true;
    }

    // 2. Dispatch ArrowDown key event (Instagram Reels native shortcut)
    const keyOpts = { key: 'ArrowDown', code: 'ArrowDown', keyCode: 40, which: 40, bubbles: true, cancelable: true };
    document.dispatchEvent(new KeyboardEvent('keydown', keyOpts));
    document.dispatchEvent(new KeyboardEvent('keyup', keyOpts));

    // 3. Fallback: scroll viewport by ~1 screen height
    const scrollContainer = Array.from(document.querySelectorAll('main, div')).find((el) => {
      const style = getComputedStyle(el);
      return (style.overflowY === 'scroll' || style.overflowY === 'auto') && el.scrollHeight > el.clientHeight + 200;
    });
    if (scrollContainer) {
      scrollContainer.scrollBy({ top: Math.round(window.innerHeight * 0.9), behavior: 'smooth' });
    } else {
      window.scrollBy({ top: Math.round(window.innerHeight * 0.9), behavior: 'smooth' });
    }

    setTimeout(() => reportCurrentReel(true), 700);
    return true;
  }

  // Hook SPA navigation
  const origPush = history.pushState;
  history.pushState = function (...args) {
    origPush.apply(this, args);
    setTimeout(() => reportCurrentReel(false), 180);
  };
  const origReplace = history.replaceState;
  history.replaceState = function (...args) {
    origReplace.apply(this, args);
    setTimeout(() => reportCurrentReel(false), 180);
  };
  window.addEventListener('popstate', () => setTimeout(() => reportCurrentReel(false), 180));

  chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
    if (msg?.type === 'SKIP_REEL') {
      const ok = skipToNextReel();
      sendResponse({ ok });
    } else if (msg?.type === 'GET_REEL_NOW') {
      reportCurrentReel(true);
      sendResponse({ ok: true });
    }
  });

  // Periodic check for SPA / feed scrolling
  reportCurrentReel(true);
  setInterval(() => reportCurrentReel(false), 450);
})();
