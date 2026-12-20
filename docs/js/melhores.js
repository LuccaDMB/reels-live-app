(() => {
  const GITHUB_OWNER = 'LuccaDMB';
  const GITHUB_REPO = 'reels-live-app';
  const GITHUB_BRANCH = 'main';
  const DATA_PATH = 'docs/melhores.json';

  const IS_HOST_PAGE = !!window.REELS_HOST_MELHORES;
  const PAGE_SOURCE = 'reels-live-melhores-page';
  const HOST_SOURCE = 'reels-live-melhores-host';

  const el = (id) => document.getElementById(id);
  const loadingEl = el('loading');
  const stageEl = el('stage');
  const emptyEl = el('empty');
  const ratingEl = el('rating');
  const ratingAvg = el('ratingAvg');
  const ratingVotes = el('ratingVotes');
  const proMaxBadge = el('proMaxBadge');
  const prevBtn = el('prevBtn');
  const nextBtn = el('nextBtn');
  const iframe = el('reelIframe');
  const counter = el('counter');
  const authorEl = el('author');
  const openLink = el('openLink');
  const deleteBtn = el('deleteBtn');
  const toastEl = el('toast');

  let reels = [];
  let index = 0;

  function showToast(msg) {
    if (!toastEl) return;
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => toastEl.classList.remove('show'), 3400);
  }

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

  function batchTime(reel) {
    const raw = reel?.liveAt || reel?.updatedAt || reel?.addedAt || '';
    const t = Date.parse(raw);
    return Number.isFinite(t) ? t : 0;
  }

  function sortReels(list) {
    // Newest published live first (appears on the left / first). Inside the same
    // live, keep the order it was published in: top 5 by average, then PRO MAX extras.
    return list
      .map((reel, order) => ({ reel, order }))
      .sort((a, b) => {
        const tb = batchTime(b.reel);
        const ta = batchTime(a.reel);
        if (tb !== ta) return tb - ta;
        const ra = Number.isFinite(a.reel.rank) ? a.reel.rank : Number.MAX_SAFE_INTEGER;
        const rb = Number.isFinite(b.reel.rank) ? b.reel.rank : Number.MAX_SAFE_INTEGER;
        if (ra !== rb) return ra - rb;
        return a.order - b.order;
      })
      .map((x) => x.reel);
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
      const rankNum = raw.rank === undefined || raw.rank === null ? NaN : Number(raw.rank);
      const rawProMaxCount = Math.max(0, parseInt(raw.proMaxCount, 10) || 0);
      const proMaxCount = raw.proMax || rawProMaxCount > 0 ? Math.max(1, rawProMaxCount) : 0;
      out.push({
        code,
        kind,
        url: String(raw.url || '').trim() || `https://www.instagram.com/${kind}/${code}/`,
        author: String(raw.author || '').trim(),
        average: Number(raw.average) || 0,
        votes: Math.max(0, parseInt(raw.votes, 10) || 0),
        proMax: proMaxCount > 0,
        proMaxCount,
        addedAt: raw.addedAt || '',
        updatedAt: raw.updatedAt || '',
        liveAt: raw.liveAt || '',
        rank: Number.isFinite(rankNum) ? rankNum : NaN
      });
    }
    return sortReels(out);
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
    const dataUrl = IS_HOST_PAGE ? '/reels-live-app/melhores.json' : './melhores.json';
    const res = await fetch(`${dataUrl}?t=${ts}`, { cache: 'no-store' });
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

  function showEmpty() {
    stageEl.classList.add('hidden');
    emptyEl.classList.add('show');
    try { history.replaceState(null, '', location.pathname + location.search); } catch {}
  }

  function render() {
    const reel = reels[index];
    if (!reel) {
      showEmpty();
      return;
    }

    const hasVotes = reel.votes > 0;
    const hasProMax = reel.proMax && reel.proMaxCount > 0;
    // No "Sem votos" text: a reel without votes simply shows no rating/votes.
    // PRO MAX reels without votes show only the PRO MAX badge (with count when > 1).
    ratingEl.classList.toggle('hidden', !hasVotes && !hasProMax);
    ratingEl.classList.toggle('no-votes', !hasVotes);
    ratingAvg.classList.toggle('hidden', !hasVotes);
    ratingAvg.textContent = hasVotes ? `★ ${formatAverage(reel.average)} de média` : '';
    ratingVotes.textContent = hasVotes ? (reel.votes === 1 ? '1 voto' : `${reel.votes} votos`) : '';
    ratingVotes.classList.toggle('hidden', !hasVotes);
    proMaxBadge.classList.toggle('hidden', !hasProMax);
    proMaxBadge.textContent = hasProMax
      ? (reel.proMaxCount > 1 ? `⚡ PRO MAX (${reel.proMaxCount})` : '⚡ PRO MAX')
      : '';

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

    if (deleteBtn) {
      deleteBtn.disabled = false;
      deleteBtn.textContent = '🗑 Excluir';
    }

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

  // ---------------------------------------------------------------------------
  // Host page only: delete a reel through the host extension (uses its token).
  // ---------------------------------------------------------------------------
  let bridgeSeq = 0;
  const pendingBridge = new Map();

  window.addEventListener('message', (event) => {
    if (event.source !== window) return;
    if (event.origin !== location.origin) return;
    const data = event.data;
    if (!data || data.source !== HOST_SOURCE) return;
    const pending = pendingBridge.get(String(data.requestId || ''));
    if (!pending) return;
    pendingBridge.delete(String(data.requestId || ''));
    clearTimeout(pending.timer);
    pending.resolve(data);
  });

  function bridgeRequest(payload, timeoutMs) {
    return new Promise((resolve) => {
      const requestId = `${Date.now()}-${++bridgeSeq}-${Math.random().toString(36).slice(2, 8)}`;
      const timer = setTimeout(() => {
        pendingBridge.delete(requestId);
        resolve({
          ok: false,
          timeout: true,
          message: 'Extensão Reels Live HOST não respondeu. Recarregue esta página com a extensão ativa.'
        });
      }, timeoutMs);
      pendingBridge.set(requestId, { resolve, timer });
      try {
        window.postMessage({ source: PAGE_SOURCE, requestId, ...payload }, location.origin);
      } catch {
        pendingBridge.delete(requestId);
        clearTimeout(timer);
        resolve({ ok: false, message: 'Não foi possível pedir a exclusão à extensão.' });
      }
    });
  }

  if (IS_HOST_PAGE && deleteBtn) {
    deleteBtn.addEventListener('click', async () => {
      const reel = reels[index];
      if (!reel || deleteBtn.disabled) return;
      const label = reel.author ? `${reel.author} (${reel.code})` : reel.code;
      const ok = confirm(
        `Excluir o reel ${label} dos Melhores Reels?\n\n` +
        'Ele será removido do arquivo no GitHub e some desta página e da página pública. ' +
        'Se for votado numa live futura, pode entrar de novo.'
      );
      if (!ok) return;

      deleteBtn.disabled = true;
      deleteBtn.textContent = 'Excluindo…';
      // Quick check that the host extension bridge is present before waiting on GitHub.
      const bridgeReady = await bridgeRequest({ type: 'PING' }, 1500);
      if (!bridgeReady?.ok) {
        deleteBtn.disabled = false;
        deleteBtn.textContent = '🗑 Excluir';
        showToast(
          'Extensão Reels Live HOST não detectada. Recarregue a extensão em chrome://extensions e recarregue esta página (Ctrl+F5).'
        );
        return;
      }
      const resp = await bridgeRequest({ type: 'DELETE_TOP_REEL', code: reel.code }, 25000);
      deleteBtn.disabled = false;
      deleteBtn.textContent = '🗑 Excluir';

      if (!resp?.ok) {
        showToast(resp?.message || 'Falha ao excluir o reel.');
        return;
      }

      if (resp.removed !== false) {
        const removedIdx = reels.findIndex((r) => r.code === reel.code);
        if (removedIdx >= 0) reels.splice(removedIdx, 1);
        if (!reels.length) {
          showEmpty();
          showToast(resp.message || 'Reel excluído dos melhores.');
          return;
        }
        if (index >= reels.length) index = reels.length - 1;
        render();
        showToast(resp.message || 'Reel excluído dos melhores.');
        return;
      }

      // The GitHub archive did not contain it anymore: refresh the list.
      showToast(resp.message || 'Esse reel já não está nos melhores.');
      reels = await loadReels();
      if (!reels.length) showEmpty();
      else {
        index = Math.min(index, reels.length - 1);
        render();
      }
    });
  }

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
