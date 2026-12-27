importScripts('reactions-data.js');

const OFFSCREEN_URL = chrome.runtime.getURL('offscreen.html');
const DEFAULT_PROMAX_ASSETS = {
  alarm: { path: 'assets/gem-alarm.gif', mime: 'image/gif' },
  alert: { path: 'assets/gem-alert.gif', mime: 'image/gif' },
  art: { path: 'assets/gem-fanart.gif', mime: 'image/gif' }
};

// REELS DO GUSTAVO: same fullscreen show/cooldown as PRO MAX (own sound from
// the YouTube Short MBomkzK4amI), with two muted media slots + the flip art.
// Purely visual: no vote, no Melhores/archive entry.
const DEFAULT_GUSTAVO_ASSETS = {
  vid1: { path: 'assets/gustavo/1.mp4', mime: 'video/mp4' },
  vid2: { path: 'assets/gustavo/2.mp4', mime: 'video/mp4' },
  art: { path: 'assets/gustavo/dog.gif', mime: 'image/gif' }
};

function inferMime(path, fallback) {
  const p = String(path || '');
  if (/\.gif$/i.test(p)) return 'image/gif';
  if (/\.png$/i.test(p)) return 'image/png';
  if (/\.jpe?g$/i.test(p)) return 'image/jpeg';
  if (/\.webp$/i.test(p)) return 'image/webp';
  if (/\.bmp$/i.test(p)) return 'image/bmp';
  if (/\.webm$/i.test(p)) return 'video/webm';
  if (/\.mov$/i.test(p)) return 'video/quicktime';
  if (/\.m4v$/i.test(p)) return 'video/x-m4v';
  if (/\.mp4$/i.test(p)) return 'video/mp4';
  return fallback || 'application/octet-stream';
}

function isVideoMedia(path, mime) {
  return /^video\//i.test(String(mime || '')) || /\.(mp4|webm|mov|m4v)(?:[?#].*)?$/i.test(String(path || ''));
}

function normalizeSlot(slot, fallback) {
  const rawPath = typeof slot?.path === 'string' ? slot.path.trim().replace(/\\/g, '/') : '';
  if (!rawPath) return { path: fallback.path, mime: fallback.mime };
  const mime = String(slot?.mime || '').trim() || inferMime(rawPath, fallback.mime);
  return { path: rawPath, mime };
}

// Reactions: triggered by the host or any spectator, displayed ONLY on the host
// screen (the host extension overlay). Data comes from reactions-data.js, which
// reaction-manager generates from reactions.json.
// MP3 reactions always play through the offscreen audio engine so the page can
// never block the sound; `audioDurationMs` caps the MP3 playback (legacy
// `durationMs` fallback). The image/video duration is handled separately by
// host-overlay.js, so the audio may keep playing after the visual fades.
const REACTION_CONFIG = globalThis.REELS_REACTIONS_CONFIG || { version: 1, overlay: null, reactions: [] };
const PRO_MAX_ASSETS = {
  alarm: normalizeSlot(REACTION_CONFIG.proMax?.alarm, DEFAULT_PROMAX_ASSETS.alarm),
  alert: normalizeSlot(REACTION_CONFIG.proMax?.alert, DEFAULT_PROMAX_ASSETS.alert),
  art: normalizeSlot(REACTION_CONFIG.proMax?.art, DEFAULT_PROMAX_ASSETS.art)
};
const GUSTAVO_ASSETS = {
  vid1: normalizeSlot(REACTION_CONFIG.gustavo?.vid1, DEFAULT_GUSTAVO_ASSETS.vid1),
  vid2: normalizeSlot(REACTION_CONFIG.gustavo?.vid2, DEFAULT_GUSTAVO_ASSETS.vid2),
  art: normalizeSlot(REACTION_CONFIG.gustavo?.art, DEFAULT_GUSTAVO_ASSETS.art)
};
const SPECIAL_ASSETS = { promax: PRO_MAX_ASSETS, gustavo: GUSTAVO_ASSETS };
const REACTION_ASSETS = {};
for (const entry of Array.isArray(REACTION_CONFIG.reactions) ? REACTION_CONFIG.reactions : []) {
  if (!entry || typeof entry.id !== 'string' || !entry.id) continue;
  const audioDurationMs = Number(entry.audioDurationMs ?? entry.durationMs);
  const volumeRaw = entry.mp3VolumePct;
  const volumeNum = volumeRaw === undefined || volumeRaw === null || volumeRaw === '' ? 100 : Number(volumeRaw);
  const mp3VolumePct = Number.isFinite(volumeNum) ? Math.min(100, Math.max(0, volumeNum)) : 100;
  const media = [];
  if (Array.isArray(entry.media)) {
    for (const m of entry.media) {
      if (!m || typeof m.path !== 'string' || !m.path.trim()) continue;
      const path = m.path.trim().replace(/\\/g, '/');
      const mime = String(m.mime || '').trim() || inferMime(path, 'image/png');
      media.push({ path, mime, isVideo: m.isVideo === true || isVideoMedia(path, mime) });
    }
  }
  if (!media.length) {
    // Legacy single `image` / `video` config (same order the manager migrates).
    if (entry.image?.path) {
      const path = String(entry.image.path).trim();
      media.push({ path, mime: entry.image.mime || inferMime(path, 'image/png'), isVideo: false });
    }
    if (entry.video?.path) {
      const path = String(entry.video.path).trim();
      media.push({ path, mime: entry.video.mime || inferMime(path, 'video/mp4'), isVideo: true });
    }
  }
  REACTION_ASSETS[entry.id] = {
    label: String(entry.label || entry.id),
    media,
    image: media.find((m) => !m.isVideo) || null,
    video: media.find((m) => m.isVideo) || null,
    audio: entry.audio?.path || null,
    maxMs: Number.isFinite(audioDurationMs) && audioDurationMs > 0 ? audioDurationMs : 5000,
    mp3VolumePct,
    volume: mp3VolumePct / 100
  };
}
const GLOBAL_OVERLAY_MEDIA = REACTION_CONFIG.overlay?.image?.path
  ? { path: REACTION_CONFIG.overlay.image.path, mime: REACTION_CONFIG.overlay.image.mime || 'image/png' }
  : null;
let reactionSeq = 0;

const GITHUB_REPO = 'LuccaDMB/reels-live-app';
const GITHUB_BRANCH = 'main';
const TOP_REELS_PATH = 'docs/melhores.json';

// Instagram's CSP blocks chrome-extension:// images, so we read the bundled GIFs
// here (the service worker can access them freely) and hand them to the content
// script as data: URLs, which Instagram's img-src allows.
function arrayBufferToBase64(buffer) {
  const bytes = new Uint8Array(buffer);
  let binary = '';
  const chunkSize = 0x8000;
  for (let i = 0; i < bytes.length; i += chunkSize) {
    binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunkSize));
  }
  return btoa(binary);
}

// Any bundled asset (reaction media, PRO MAX/GUSTAVO slots, global overlay)
// handed to the content script as a data: URL, because Instagram's CSP blocks
// chrome-extension:// URLs. Cached per path + mime.
const assetDataUrlPromises = new Map();
function loadAssetDataUrl(path, mime) {
  const safePath = String(path || '').trim();
  const safeMime = String(mime || '').trim() || inferMime(safePath, 'application/octet-stream');
  if (!safePath) return Promise.resolve('');
  const key = safePath + '|' + safeMime;
  if (!assetDataUrlPromises.has(key)) {
    assetDataUrlPromises.set(key, fetch(chrome.runtime.getURL(safePath))
      .then((r) => {
        if (!r.ok) throw new Error('HTTP ' + r.status);
        return r.arrayBuffer();
      })
      .then((buf) => `data:${safeMime};base64,${arrayBufferToBase64(buf)}`)
      .catch(() => ''));
  }
  return assetDataUrlPromises.get(key);
}

// PRO MAX / GUSTAVO slot (image/GIF or video) as a data: URL.
function getSpecialMedia(group, key) {
  const assets = SPECIAL_ASSETS[group];
  const spec = assets && Object.prototype.hasOwnProperty.call(assets, key) ? assets[key] : null;
  if (!spec) return Promise.resolve({ src: '', path: '', mime: '', isVideo: false });
  const isVideo = isVideoMedia(spec.path, spec.mime);
  return loadAssetDataUrl(spec.path, spec.mime).then((src) => ({ src, path: spec.path, mime: spec.mime, isVideo }));
}

function getProMaxGifDataUrls() {
  const keys = ['alarm', 'alert', 'art'];
  return Promise.all(keys.map((k) => getSpecialMedia('promax', k).then((r) => r.src).catch(() => '')))
    .then(([alarm, alert, art]) => ({ alarm, alert, art }))
    .catch(() => ({ alarm: '', alert: '', art: '' }));
}

function getGustavoMediaDataUrl(key) {
  return getSpecialMedia('gustavo', key).then((r) => r.src).catch(() => '');
}

// Reaction media item (`media[index]`) as a data: URL; legacy single-media
// configs fall back to image/video at index 0.
function getReactionMedia(reaction, index) {
  const spec = REACTION_ASSETS[reaction];
  const idx = Number.isInteger(index) && index >= 0 ? index : 0;
  const item = spec && Array.isArray(spec.media) ? spec.media[idx] : null;
  if (!item) return Promise.resolve({ src: '', path: '', mime: '', isVideo: false });
  return loadAssetDataUrl(item.path, item.mime).then((src) => ({
    src, path: item.path, mime: item.mime, isVideo: item.isVideo
  }));
}

function getReactionImageDataUrl(reaction) {
  return getReactionMedia(reaction, 0).then((r) => r.src).catch(() => '');
}

function getReactionVideoDataUrl(reaction, index) {
  const spec = REACTION_ASSETS[reaction];
  if (!spec || !spec.media.length) return Promise.resolve('');
  let idx = Number.isInteger(index) && index >= 0 && spec.media[index]?.isVideo ? index : -1;
  if (idx < 0) idx = spec.media.findIndex((m) => m.isVideo);
  if (idx < 0) return Promise.resolve('');
  return getReactionMedia(reaction, idx).then((r) => r.src).catch(() => '');
}

// Global overlay artwork (shown over reactions, PRO MAX and GUSTAVO) handed to
// the content script as a data: URL, same CSP workaround as the reactions above.
let globalOverlayPromise = null;
function getGlobalOverlayDataUrl() {
  if (!GLOBAL_OVERLAY_MEDIA) return Promise.resolve('');
  if (!globalOverlayPromise) {
    globalOverlayPromise = fetch(chrome.runtime.getURL(GLOBAL_OVERLAY_MEDIA.path))
      .then((r) => {
        if (!r.ok) throw new Error('HTTP ' + r.status);
        return r.arrayBuffer();
      })
      .then((buf) => `data:${GLOBAL_OVERLAY_MEDIA.mime};base64,${arrayBufferToBase64(buf)}`)
      .catch(() => {
        globalOverlayPromise = null;
        return '';
      });
  }
  return globalOverlayPromise;
}

function utf8ToBase64(str) {
  const bytes = new TextEncoder().encode(str);
  let binary = '';
  const chunkSize = 0x8000;
  for (let i = 0; i < bytes.length; i += chunkSize) {
    binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunkSize));
  }
  return btoa(binary);
}

function base64ToUtf8(b64) {
  const binary = atob(String(b64 || '').replace(/\s+/g, ''));
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return new TextDecoder().decode(bytes);
}

function normalizeReelKind(reel) {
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

let rankingWriteQueue = Promise.resolve();

function enqueueRankingWrite(task) {
  const run = rankingWriteQueue.catch(() => {}).then(task);
  rankingWriteQueue = run.catch(() => {});
  return run;
}

function publishTopReels(items) {
  return enqueueRankingWrite(() => doPublishTopReels(items || []));
}

function deleteTopReel(code) {
  return enqueueRankingWrite(() => doDeleteTopReel(code || ''));
}

function githubApiBase() {
  return `https://api.github.com/repos/${GITHUB_REPO}/contents/${TOP_REELS_PATH}`;
}

function githubHeaders(token) {
  return {
    Authorization: `Bearer ${token}`,
    Accept: 'application/vnd.github+json',
    'X-GitHub-Api-Version': '2022-11-28'
  };
}

async function getGithubError(res, action) {
  if (res.status === 401) return 'Token do GitHub inválido ou expirado.';
  if (res.status === 403) return 'Token sem permissão (precisa de Contents: Read and write).';
  if (res.status === 409) return `Conflito ao ${action} o JSON no GitHub (tente de novo).`;
  if (res.status === 404) return `${TOP_REELS_PATH} não encontrado no GitHub.`;
  let detail = '';
  try {
    const j = await res.json();
    if (j?.message) detail = `: ${j.message}`;
  } catch {}
  return `Falha ao ${action} no GitHub (HTTP ${res.status})${detail}`;
}

async function doPublishTopReels(items) {
  const stamp = Date.now();
  const recordResult = async (ok, message, extra = {}) => {
    const result = { ok, message, at: stamp, ...extra };
    try { await chrome.storage.local.set({ lastTopReelsPublish: result }); } catch {}
    return result;
  };
  try {
    if (!items.length) return await recordResult(true, 'Nenhum reel adicionado nesta live.');
    const stored = await chrome.storage.local.get(['githubToken']);
    const token = String(stored.githubToken || '').trim();
    if (!token) return await recordResult(false, 'Token do GitHub não configurado no popup do host.');

    const apiBase = githubApiBase();
    const authHeaders = githubHeaders(token);

    let sha = '';
    let data = { reels: [] };
    const getRes = await fetch(`${apiBase}?ref=${GITHUB_BRANCH}&t=${Date.now()}`, {
      headers: authHeaders,
      cache: 'no-store'
    });
    if (getRes.status === 401) return await recordResult(false, 'Token do GitHub inválido ou expirado.');
    if (getRes.status === 403) return await recordResult(false, 'Token sem permissão (precisa de Contents: Read and write).');
    if (getRes.ok) {
      const file = await getRes.json();
      sha = file.sha || '';
      try {
        const parsed = JSON.parse(base64ToUtf8(file.content || ''));
        if (parsed && Array.isArray(parsed.reels)) data = { reels: parsed.reels };
      } catch {}
    } else if (getRes.status !== 404) {
      return await recordResult(false, `Falha ao ler ${TOP_REELS_PATH} no GitHub (HTTP ${getRes.status}).`);
    }

    const nowIso = new Date().toISOString();
    let rank = 0;
    let processed = 0;
    for (const item of items) {
      const reel = item?.reel || item || {};
      const code = String(reel.code || '').trim();
      const url = String(reel.url || '').trim();
      if (!code || !url) continue;
      const kind = normalizeReelKind(reel);
      const proMax = !!item?.proMax;
      const liveProMaxCount = proMax ? Math.max(1, parseInt(item?.proMaxCount, 10) || 1) : 0;
      const votes = Math.max(0, parseInt(item?.votes, 10) || 0);
      const average = votes > 0 ? Math.round((Number(item.average) || 0) * 100) / 100 : 0;
      const existingIdx = data.reels.findIndex((r) => r && r.code === code);
      if (existingIdx >= 0) {
        const prev = data.reels[existingIdx] || {};
        const prevVotes = Math.max(0, parseInt(prev.votes, 10) || 0);
        const prevProMaxCount = Math.max(0, parseInt(prev.proMaxCount, 10) || (prev.proMax ? 1 : 0));
        // PRO MAX-only reel from this live has no new votes: keep the rating it
        // already had instead of wiping it with an empty average.
        const hasNewVotes = votes > 0;
        data.reels[existingIdx] = {
          ...prev,
          code,
          kind,
          url,
          author: String(reel.author || prev.author || ''),
          average: hasNewVotes ? average : (prevVotes > 0 ? Number(prev.average) || 0 : 0),
          votes: hasNewVotes ? votes : prevVotes,
          proMax: !!(prev.proMax || proMax),
          proMaxCount: prevProMaxCount + liveProMaxCount,
          addedAt: prev.addedAt || nowIso,
          updatedAt: nowIso,
          liveAt: nowIso,
          rank
        };
      } else {
        data.reels.push({
          code,
          kind,
          url,
          author: String(reel.author || ''),
          average,
          votes,
          proMax,
          proMaxCount: liveProMaxCount,
          addedAt: nowIso,
          updatedAt: nowIso,
          liveAt: nowIso,
          rank
        });
      }
      rank++;
      processed++;
    }

    if (!processed) return await recordResult(false, 'Nenhum reel válido para publicar.');

    const content = `${JSON.stringify(data, null, 2)}\n`;
    const putBody = {
      message: `Atualizar melhores reels (${processed} da live)`,
      content: utf8ToBase64(content),
      branch: GITHUB_BRANCH,
      ...(sha ? { sha } : {})
    };
    const putRes = await fetch(apiBase, {
      method: 'PUT',
      headers: { ...authHeaders, 'Content-Type': 'application/json' },
      body: JSON.stringify(putBody)
    });
    if (!putRes.ok) {
      const msg = putRes.status === 409
        ? 'Conflito ao commitar o JSON no GitHub (tente de novo).'
        : await getGithubError(putRes, 'commitar');
      return await recordResult(false, msg);
    }

    const result = await recordResult(true, `${processed} reel(s) publicado(s) em ${TOP_REELS_PATH}.`, { count: processed });
    return result;
  } catch (err) {
    return await recordResult(false, `Erro de rede ao publicar no GitHub: ${err?.message || err}`);
  }
}

async function doDeleteTopReel(code) {
  const cleanCode = String(code || '').trim();
  if (!cleanCode) return { ok: false, message: 'Código do reel inválido.' };
  try {
    const stored = await chrome.storage.local.get(['githubToken']);
    const token = String(stored.githubToken || '').trim();
    if (!token) return { ok: false, message: 'Token do GitHub não configurado no popup do host.' };
    const apiBase = githubApiBase();
    const authHeaders = githubHeaders(token);

    for (let attempt = 0; attempt < 2; attempt++) {
      const getRes = await fetch(`${apiBase}?ref=${GITHUB_BRANCH}&t=${Date.now()}`, {
        headers: authHeaders,
        cache: 'no-store'
      });
      if (!getRes.ok) return { ok: false, message: await getGithubError(getRes, 'ler') };
      const file = await getRes.json();
      const sha = file.sha || '';
      let data = { reels: [] };
      try {
        const parsed = JSON.parse(base64ToUtf8(file.content || ''));
        if (parsed && Array.isArray(parsed.reels)) data = { reels: parsed.reels };
      } catch {}
      const idx = data.reels.findIndex((r) => r && r.code === cleanCode);
      if (idx < 0) return { ok: true, removed: false, message: 'Esse reel já não está nos melhores.' };
      data.reels.splice(idx, 1);

      const content = `${JSON.stringify(data, null, 2)}\n`;
      const putBody = {
        message: `Excluir reel ${cleanCode} dos melhores`,
        content: utf8ToBase64(content),
        branch: GITHUB_BRANCH,
        ...(sha ? { sha } : {})
      };
      const putRes = await fetch(apiBase, {
        method: 'PUT',
        headers: { ...authHeaders, 'Content-Type': 'application/json' },
        body: JSON.stringify(putBody)
      });
      if (putRes.status === 409 && attempt === 0) continue;
      if (!putRes.ok) return { ok: false, message: await getGithubError(putRes, 'commitar') };
      return { ok: true, removed: true, message: 'Reel excluído dos melhores no GitHub.', remaining: data.reels.length };
    }
    return { ok: false, message: 'Conflito ao commitar o JSON no GitHub (tente de novo).' };
  } catch (err) {
    return { ok: false, message: `Erro de rede ao excluir no GitHub: ${err?.message || err}` };
  }
}

let latestState = {
  peerOnline: false,
  isStreaming: false,
  viewerCount: 0,
  currentReel: null,
  skipVotes: 0,
  skipThreshold: 1,
  proMaxActive: false,
  proMaxSeq: 0,
  gustavoActive: false,
  gustavoSeq: 0,
  pauseActive: false,
  pauseEndsAt: 0,
  pauseRequests: []
};

async function ensureOffscreen() {
  try {
    const existing = await chrome.runtime.getContexts({
      contextTypes: ['OFFSCREEN_DOCUMENT'],
      documentUrls: [OFFSCREEN_URL]
    });
    if (existing.length > 0) return;
    await chrome.offscreen.createDocument({
      url: 'offscreen.html',
      reasons: ['AUDIO_PLAYBACK', 'BLOBS'],
      justification: 'Mantem conexao PeerJS P2P e reproduz a sirene atomica do PRO MAX.'
    });
  } catch {
    // Already exists
  }
}

function updateBadge(state) {
  const pending = (state.pauseRequests || []).length;
  if (pending > 0) {
    chrome.action.setBadgeText({ text: String(pending) });
    chrome.action.setBadgeBackgroundColor({ color: '#eab308' });
  } else if (state.isStreaming) {
    chrome.action.setBadgeText({ text: 'ON' });
    chrome.action.setBadgeBackgroundColor({ color: '#22c55e' });
  } else {
    chrome.action.setBadgeText({ text: '' });
  }
}

function isInjectableUrl(url) {
  return !!url && (/^https?:\/\//i.test(url) || url.startsWith('file://'));
}

function isInstagramUrl(url) {
  return !!url && /^https:\/\/(www\.)?instagram\.com\//i.test(url);
}

function isHostRankingUrl(url) {
  return !!url && /^https:\/\/luccadmb\.github\.io\/reels-live-app\/host(\/|$)/i.test(url);
}

async function injectOverlayIntoExistingTabs() {
  try {
    const tabs = await chrome.tabs.query({});
    for (const tab of tabs) {
      if (!tab.id || !isInjectableUrl(tab.url)) continue;
      try {
        await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['reactions-data.js', 'host-overlay.js'] });
        if (isInstagramUrl(tab.url)) {
          await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['instagram-detector.js'] });
        }
        if (isHostRankingUrl(tab.url)) {
          await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['ranking-bridge.js'] });
        }
      } catch {}
    }
  } catch {}
}

async function sendOverlayStateToTab(tabId, state) {
  try {
    await chrome.tabs.sendMessage(tabId, { type: 'HOST_OVERLAY_STATE', state });
  } catch {
    // Tab was open before the extension loaded/reloaded: inject automatically, no F5 needed.
    try {
      await chrome.scripting.executeScript({ target: { tabId }, files: ['reactions-data.js', 'host-overlay.js'] });
      await chrome.tabs.sendMessage(tabId, { type: 'HOST_OVERLAY_STATE', state });
    } catch {}
  }
}

let pendingOverlayState = null;
let overlayBroadcastRunning = false;

async function broadcastOverlayToActiveTabs(state) {
  // Coalesce rapid updates so the newest state is always the last one applied,
  // even while scripts are being auto-injected into tabs open before install.
  pendingOverlayState = state;
  if (overlayBroadcastRunning) return;
  overlayBroadcastRunning = true;
  try {
    while (pendingOverlayState) {
      const st = pendingOverlayState;
      pendingOverlayState = null;
      const tabs = await chrome.tabs.query({});
      for (const tab of tabs) {
        if (!tab.id || !isInjectableUrl(tab.url)) continue;
        await sendOverlayStateToTab(tab.id, st);
        if (pendingOverlayState) break;
      }
    }
  } catch {
  } finally {
    overlayBroadcastRunning = false;
  }
}

let lastReelTabId = null;

// One-off broadcasts (reactions) — same tab coverage + auto-inject as the state sync.
async function broadcastToOverlayTabs(message) {
  try {
    const tabs = await chrome.tabs.query({});
    for (const tab of tabs) {
      if (!tab.id || !isInjectableUrl(tab.url)) continue;
      try {
        await chrome.tabs.sendMessage(tab.id, message);
      } catch {
        try {
          await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['reactions-data.js', 'host-overlay.js'] });
          await chrome.tabs.sendMessage(tab.id, message);
        } catch {}
      }
    }
  } catch {}
}

// Pause opens the real YouTube page in a new tab so the song plays with sound
// (embedded iframes inside the extension overlay were blocked from autoplaying).
// Each pause starts at a random point of the video, between 6s and 93s.
const PAUSE_YT_VIDEO_URL = 'https://www.youtube.com/watch?v=q1X43lcU7Ck';
const PAUSE_YT_START_MIN_SEC = 6;
const PAUSE_YT_START_MAX_SEC = 93;

function randomPauseStartSec() {
  const span = PAUSE_YT_START_MAX_SEC - PAUSE_YT_START_MIN_SEC + 1;
  return PAUSE_YT_START_MIN_SEC + Math.floor(Math.random() * span);
}

function pauseYouTubeUrl() {
  return `${PAUSE_YT_VIDEO_URL}&t=${randomPauseStartSec()}s&autoplay=1`;
}

let pauseYouTubeTabId = null;
let wasPauseActive = false;

async function openPauseYouTubeTab() {
  try {
    if (pauseYouTubeTabId != null) {
      const existing = await chrome.tabs.get(pauseYouTubeTabId).catch(() => null);
      if (existing?.id) {
        await chrome.tabs.update(existing.id, { active: true }).catch(() => {});
        return;
      }
      pauseYouTubeTabId = null;
    }
    const tab = await chrome.tabs.create({ url: pauseYouTubeUrl(), active: true });
    pauseYouTubeTabId = tab?.id ?? null;
  } catch {}
}

async function closePauseYouTubeTab() {
  if (pauseYouTubeTabId == null) return;
  const id = pauseYouTubeTabId;
  pauseYouTubeTabId = null;
  try {
    const tab = await chrome.tabs.get(id);
    if (tab?.url && /youtube\.com\/watch/i.test(tab.url)) {
      await chrome.tabs.remove(id);
    }
  } catch {}
}

function syncPauseTabWithState(state) {
  const active = !!state?.pauseActive;
  if (active && !wasPauseActive) openPauseYouTubeTab();
  else if (!active && wasPauseActive) closePauseYouTubeTab();
  wasPauseActive = active;
}

async function requestSkipInTab(tabId) {
  try {
    await chrome.tabs.sendMessage(tabId, { type: 'SKIP_REEL' });
    return true;
  } catch {
    try {
      await chrome.scripting.executeScript({ target: { tabId }, files: ['instagram-detector.js'] });
      await chrome.tabs.sendMessage(tabId, { type: 'SKIP_REEL' });
      return true;
    } catch {
      return false;
    }
  }
}

async function skipOnInstagramTab() {
  try {
    // Prefer the tab that actually reported the Reel being watched.
    if (lastReelTabId != null) {
      try {
        const tab = await chrome.tabs.get(lastReelTabId);
        if (tab?.id) {
          if (await requestSkipInTab(tab.id)) return;
        }
      } catch {
        lastReelTabId = null;
      }
    }

    const tabs = await chrome.tabs.query({ url: 'https://www.instagram.com/*' });
    if (!tabs.length) return;
    const target = tabs.find((t) => t.active)
      || tabs.find((t) => (t.url || '').includes('/reel') || /instagram\.com\/(?:[^/]+\/)?p\//i.test(t.url || ''))
      || tabs[0];
    if (target?.id) await requestSkipInTab(target.id);
  } catch {}
}

// A passed skip vote: when the active tab of the last-focused window is a
// regular website (http/https and NOT Instagram, e.g. YouTube opened by Pausa),
// close that tab. On Instagram (or anything else) keep the normal Reel skip.
async function skipReelOrCloseWebsite() {
  try {
    const tabs = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
    const tab = Array.isArray(tabs) ? tabs[0] : null;
    const url = tab?.url || '';
    if (tab?.id != null && /^https?:\/\//i.test(url) && !isInstagramUrl(url)) {
      if (tab.id === lastReelTabId) lastReelTabId = null;
      if (tab.id === pauseYouTubeTabId) pauseYouTubeTabId = null;
      await chrome.tabs.remove(tab.id);
      return;
    }
  } catch {}
  skipOnInstagramTab();
}

chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  if (msg?.type === 'HOST_STATE_UPDATE' && msg.state) {
    latestState = msg.state;
    updateBadge(latestState);
    chrome.storage.local.set({ hostState: latestState });
    syncPauseTabWithState(latestState);
    broadcastOverlayToActiveTabs(latestState);
    return;
  }

  if (msg?.type === 'DO_SKIP_REEL') {
    skipReelOrCloseWebsite();
    return;
  }

  if (msg?.type === 'GET_PROMAX_GIFS') {
    getProMaxGifDataUrls().then((urls) => sendResponse(urls)).catch(() => sendResponse({ alarm: '', alert: '', art: '' }));
    return true;
  }

  if (msg?.type === 'GET_GUSTAVO_MEDIA') {
    getGustavoMediaDataUrl(String(msg.key || '')).then((src) => sendResponse({ src })).catch(() => sendResponse({ src: '' }));
    return true;
  }

  if (msg?.type === 'GET_SPECIAL_MEDIA') {
    const group = msg.group === 'gustavo' ? 'gustavo' : 'promax';
    getSpecialMedia(group, String(msg.key || ''))
      .then((res) => sendResponse(res))
      .catch(() => sendResponse({ src: '', path: '', mime: '', isVideo: false }));
    return true;
  }

  if (msg?.type === 'GET_REACTION_MEDIA') {
    const indexRaw = Number(msg.index);
    const index = Number.isInteger(indexRaw) && indexRaw >= 0 ? indexRaw : 0;
    getReactionMedia(String(msg.reaction || ''), index)
      .then((res) => sendResponse({ ...res, image: res.src }))
      .catch(() => sendResponse({ src: '', image: '', path: '', mime: '', isVideo: false }));
    return true;
  }

  if (msg?.type === 'GET_REACTION_VIDEO') {
    const indexRaw = Number(msg.index);
    const index = Number.isInteger(indexRaw) && indexRaw >= 0 ? indexRaw : -1;
    getReactionVideoDataUrl(String(msg.reaction || ''), index)
      .then((video) => sendResponse({ src: video, video }))
      .catch(() => sendResponse({ src: '', video: '' }));
    return true;
  }

  if (msg?.type === 'GET_GLOBAL_OVERLAY_MEDIA') {
    getGlobalOverlayDataUrl().then((src) => sendResponse({ src })).catch(() => sendResponse({ src: '' }));
    return true;
  }

  if (msg?.type === 'STOP_REACTION_AUDIO') {
    // Host overlay finished/hid a reaction: cut its audio in the offscreen engine.
    // `seq` scopes the stop so an older reaction's fade never silences a newer one.
    const payload = { target: 'host-offscreen', type: 'STOP_REACTION_AUDIO' };
    if (msg.seq != null) payload.seq = msg.seq;
    chrome.runtime.sendMessage(payload).catch(() => {});
    return;
  }

  if (msg?.type === 'TRIGGER_REACTION') {
    const reaction = String(msg.reaction || '');
    const entry = REACTION_ASSETS[reaction];
    if (!entry) {
      sendResponse({ ok: false, reason: 'unknown_reaction' });
      return true;
    }
    reactionSeq++;
    const seq = reactionSeq;
    broadcastToOverlayTabs({ type: 'SHOW_REACTION', reaction, seq });
    ensureOffscreen().then(() => {
      if (entry.audio) {
        chrome.runtime.sendMessage({ target: 'host-offscreen', type: 'PLAY_REACTION_AUDIO', reaction, seq, maxMs: entry.maxMs || 0, volume: entry.volume }).catch(() => {});
      } else {
        chrome.runtime.sendMessage({ target: 'host-offscreen', type: 'STOP_REACTION_AUDIO' }).catch(() => {});
      }
    });
    sendResponse({ ok: true, seq });
    return true;
  }

  if (msg?.type === 'REACTION_AUDIO_ENDED') {
    broadcastToOverlayTabs({ type: 'REACTION_ENDED', reaction: String(msg.reaction || ''), seq: msg.seq });
    return;
  }

  if (msg?.type === 'PUBLISH_TOP_REELS') {
    publishTopReels(msg.items || []);
    sendResponse({ ok: true });
    return;
  }

  if (msg?.type === 'DELETE_TOP_REEL') {
    const senderUrl = sender?.url || sender?.tab?.url || '';
    if (!isHostRankingUrl(senderUrl)) {
      sendResponse({ ok: false, message: 'Origem não autorizada.' });
      return;
    }
    deleteTopReel(msg.code).then((resp) => sendResponse(resp)).catch((err) => {
      sendResponse({ ok: false, message: `Erro ao excluir: ${err?.message || err}` });
    });
    return true;
  }

  if (msg?.type === 'REEL_DETECTED' && msg.payload) {
    if (sender?.tab?.id) lastReelTabId = sender.tab.id;
    ensureOffscreen().then(() => {
      chrome.runtime.sendMessage({ target: 'host-offscreen', type: 'REEL_DETECTED', payload: msg.payload }).catch(() => {});
    });
    sendResponse({ ok: true });
    return true;
  }

  if (msg?.type === 'GET_HOST_STATE') {
    ensureOffscreen().then(() => {
      chrome.runtime.sendMessage({ target: 'host-offscreen', type: 'GET_STATE' }, (resp) => {
        if (resp) latestState = resp;
        sendResponse(latestState);
      });
    });
    return true;
  }

  if (msg?.type === 'HOST_CMD') {
    ensureOffscreen().then(() => {
      chrome.runtime.sendMessage({ target: 'host-offscreen', ...msg.payload }, (resp) => {
        sendResponse(resp || { ok: true });
      });
    });
    return true;
  }
});

chrome.runtime.onStartup.addListener(() => {
  ensureOffscreen();
  injectOverlayIntoExistingTabs();
});
chrome.runtime.onInstalled.addListener(() => {
  ensureOffscreen();
  injectOverlayIntoExistingTabs();
});
chrome.tabs.onRemoved.addListener((tabId) => {
  if (tabId === lastReelTabId) lastReelTabId = null;
  if (tabId === pauseYouTubeTabId) pauseYouTubeTabId = null;
});
chrome.alarms.create('host-keepalive', { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(() => ensureOffscreen());

ensureOffscreen();
injectOverlayIntoExistingTabs();
