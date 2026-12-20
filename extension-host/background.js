const OFFSCREEN_URL = chrome.runtime.getURL('offscreen.html');
const GIF_ASSETS = {
  alarm: 'assets/gem-alarm.gif',
  alert: 'assets/gem-alert.gif',
  art: 'assets/gem-fanart.gif'
};

// Instagram's CSP blocks chrome-extension:// images, so we read the bundled GIFs
// here (the service worker can access them freely) and hand them to the content
// script as data: URLs, which Instagram's img-src allows.
let gifDataUrlsPromise = null;

function arrayBufferToBase64(buffer) {
  const bytes = new Uint8Array(buffer);
  let binary = '';
  const chunkSize = 0x8000;
  for (let i = 0; i < bytes.length; i += chunkSize) {
    binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunkSize));
  }
  return btoa(binary);
}

function loadGifDataUrl(path) {
  return fetch(chrome.runtime.getURL(path))
    .then((r) => {
      if (!r.ok) throw new Error('HTTP ' + r.status);
      return r.arrayBuffer();
    })
    .then((buf) => `data:image/gif;base64,${arrayBufferToBase64(buf)}`);
}

function getProMaxGifDataUrls() {
  if (!gifDataUrlsPromise) {
    gifDataUrlsPromise = Promise.allSettled([
      loadGifDataUrl(GIF_ASSETS.alarm),
      loadGifDataUrl(GIF_ASSETS.alert),
      loadGifDataUrl(GIF_ASSETS.art)
    ]).then(([alarm, alert, art]) => ({
      alarm: alarm.status === 'fulfilled' ? alarm.value : '',
      alert: alert.status === 'fulfilled' ? alert.value : '',
      art: art.status === 'fulfilled' ? art.value : ''
    })).catch(() => ({ alarm: '', alert: '', art: '' }));
  }
  return gifDataUrlsPromise;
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

async function injectOverlayIntoExistingTabs() {
  try {
    const tabs = await chrome.tabs.query({});
    for (const tab of tabs) {
      if (!tab.id || !isInjectableUrl(tab.url)) continue;
      try {
        await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['host-overlay.js'] });
        if (isInstagramUrl(tab.url)) {
          await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['instagram-detector.js'] });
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
      await chrome.scripting.executeScript({ target: { tabId }, files: ['host-overlay.js'] });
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

// Pause opens the real YouTube page in a new tab so the song plays with sound
// (embedded iframes inside the extension overlay were blocked from autoplaying).
const PAUSE_YT_URL = 'https://www.youtube.com/watch?v=q1X43lcU7Ck&t=6s&autoplay=1';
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
    const tab = await chrome.tabs.create({ url: PAUSE_YT_URL, active: true });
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
    skipOnInstagramTab();
    return;
  }

  if (msg?.type === 'GET_PROMAX_GIFS') {
    getProMaxGifDataUrls().then((urls) => sendResponse(urls)).catch(() => sendResponse({ alarm: '', alert: '', art: '' }));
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
