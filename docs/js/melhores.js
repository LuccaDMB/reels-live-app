(() => {
  const GITHUB_OWNER = 'LuccaDMB';
  const GITHUB_REPO = 'reels-live-app';
  const GITHUB_BRANCH = 'main';
  const DATA_PATH = 'docs/melhores.json';

  const el = (id) => document.getElementById(id);
  const loadingEl = el('loading');
  const stageEl = el('stage');
  const emptyEl = el('empty');
  const ratingAvg = el('ratingAvg');
  const ratingVotes = el('ratingVotes');
  const prevBtn = el('prevBtn');
  const nextBtn = el('nextBtn');
  const iframe = el('reelIframe');
  const counter = el('counter');
  const authorEl = el('author');
  const openLink = el('openLink');

  let reels = [];
  let index = 0;

  function normalizeKind(reel) {
    const raw = String(reel?.kind || '').toLowerCase();
    if (raw === 'p' || raw === 'tv') return raw;
    if (raw) return 'reel';
    const m = String(reel?.url || '').match(/instagram\.com\/(p|reel|reels|tv)\//i);
    if (m) {
      const k = m[1].toLowerCase();
      return k === 'p' || k === 'tv' ? k : 'reel';
    }
    return 'reel';
  }

  function normalizeReels(list) {
    const out = [];
    const seen = new Set();
    for (const raw of Array.isArray(list) ? list : []) {
      if (!raw || typeof raw !== 'object') continue;
      const code = String(raw.code || '').trim();
      if (!code || seen.has(code)) continue;
      seen.add(code);
      const kind = normalizeKind(raw);
      out.push({
        code,
        kind,
        url: String(raw.url || '').trim() || `https://www.instagram.com/${kind}/${code}/`,
        author: String(raw.author || '').trim(),
        average: Number(raw.average) || 0,
        votes: Number(raw.votes) || 0
      });
    }
    return out;
  }

  function base64ToUtf8(b64) {
    const binary = atob(String(b64 || '').replace(/\s+/g, ''));
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
    return new TextDecoder().decode(bytes);
  }

  async function fetchFromGitHubApi(ts) {
    const url = `https://api.github.com/repos/${GITHUB_OWNER}/${GITHUB_REPO}/contents/${DATA_PATH}?ref=${GITHUB_BRANCH}&t=${ts}`;
    const res = await fetch(url, {
      cache: 'no-store',
      headers: { Accept: 'application/vnd.github+json' }
    });
    if (!res.ok) return null;
    const file = await res.json();
    if (!file || typeof file.content !== 'string') return null;
    const parsed = JSON.parse(base64ToUtf8(file.content));
    if (!parsed || !Array.isArray(parsed.reels)) return null;
    return parsed.reels;
  }

  async function fetchFromPages(ts) {
    const res = await fetch(`./melhores.json?t=${ts}`, { cache: 'no-store' });
    if (!res.ok) return null;
    const parsed = await res.json();
    if (!parsed || !Array.isArray(parsed.reels)) return null;
    return parsed.reels;
  }

  async function loadReels() {
    const ts = Date.now();
    try {
      const fromApi = await fetchFromGitHubApi(ts);
      if (fromApi) return normalizeReels(fromApi);
    } catch {}
    try {
      const fromPages = await fetchFromPages(ts);
      if (fromPages) return normalizeReels(fromPages);
    } catch {}
    return [];
  }

  function formatAverage(value) {
    const n = Math.max(0, Number(value) || 0);
    return n.toLocaleString('pt-BR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
  }

  function embedUrl(reel) {
    return `https://www.instagram.com/${reel.kind || 'reel'}/${reel.code}/embed/`;
  }

  function render() {
    const reel = reels[index];
    if (!reel) return;

    ratingAvg.textContent = `★ ${formatAverage(reel.average)} de média`;
    ratingVotes.textContent = reel.votes === 1 ? '1 voto' : `${reel.votes} votos`;

    const url = embedUrl(reel);
    if (iframe.dataset.src !== url) {
      iframe.dataset.src = url;
      iframe.src = url;
    }

    counter.textContent = `${index + 1} / ${reels.length}`;
    if (reel.author) {
      authorEl.textContent = reel.author.startsWith('@') ? reel.author : `@${reel.author}`;
      authorEl.classList.remove('hidden');
    } else {
      authorEl.textContent = '';
      authorEl.classList.add('hidden');
    }
    openLink.href = reel.url || `https://www.instagram.com/${reel.kind}/${reel.code}/`;

    const hasPrev = index > 0;
    const hasNext = index < reels.length - 1;
    prevBtn.disabled = !hasPrev;
    nextBtn.disabled = !hasNext;
    prevBtn.setAttribute('aria-hidden', hasPrev ? 'false' : 'true');
    nextBtn.setAttribute('aria-hidden', hasNext ? 'false' : 'true');

    if (!history.replaceState) return;
    try {
      const hash = `#r=${encodeURIComponent(reel.code)}`;
      if (location.hash !== hash) history.replaceState(null, '', hash);
    } catch {}
  }

  function go(delta) {
    if (!reels.length) return;
    const next = Math.max(0, Math.min(reels.length - 1, index + delta));
    if (next === index) return;
    index = next;
    render();
  }

  prevBtn.addEventListener('click', () => go(-1));
  nextBtn.addEventListener('click', () => go(1));

  document.addEventListener('keydown', (e) => {
    if (e.altKey || e.ctrlKey || e.metaKey) return;
    if (e.key === 'ArrowLeft') { e.preventDefault(); go(-1); }
    else if (e.key === 'ArrowRight') { e.preventDefault(); go(1); }
  });

  let touchX = null;
  let touchY = null;
  stageEl.addEventListener('touchstart', (e) => {
    const t = e.changedTouches && e.changedTouches[0];
    if (!t) return;
    touchX = t.clientX;
    touchY = t.clientY;
  }, { passive: true });
  stageEl.addEventListener('touchend', (e) => {
    if (touchX == null) return;
    const t = e.changedTouches && e.changedTouches[0];
    if (!t) return;
    const dx = t.clientX - touchX;
    const dy = t.clientY - touchY;
    touchX = null;
    touchY = null;
    if (Math.abs(dx) < 56 || Math.abs(dx) < Math.abs(dy) * 1.4) return;
    go(dx < 0 ? 1 : -1);
  }, { passive: true });

  (async () => {
    reels = await loadReels();
    loadingEl.classList.add('hidden');
    if (!reels.length) {
      emptyEl.classList.add('show');
      return;
    }
    const wanted = new URLSearchParams(location.hash.replace(/^#/, '')).get('r');
    const wantedIdx = wanted ? reels.findIndex((r) => r.code === wanted) : -1;
    index = wantedIdx >= 0 ? wantedIdx : 0;
    stageEl.classList.remove('hidden');
    render();
  })();
})();
