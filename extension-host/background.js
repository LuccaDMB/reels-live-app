const OFFSCREEN_URL = chrome.runtime.getURL('offscreen.html');
const GIF_ASSETS = {
  alarm: 'assets/gem-alarm.gif',
  alert: 'assets/gem-alert.gif'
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
      loadGifDataUrl(GIF_ASSETS.alert)
    ]).then(([alarm, alert]) => ({
      alarm: alarm.status === 'fulfilled' ? alarm.value : '',
      alert: alert.status === 'fulfilled' ? alert.value : ''
    })).catch(() => ({ alarm: '', alert: '' }));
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

async function broadcastOverlayToActiveTabs(state) {
  try {
    const tabs = await chrome.tabs.query({});
    for (const tab of tabs) {
      if (!tab.id || !tab.url || tab.url.startsWith('chrome://') || tab.url.startsWith('brave://') || tab.url.startsWith('edge://')) continue;
      chrome.tabs.sendMessage(tab.id, { type: 'HOST_OVERLAY_STATE', state }).catch(() => {});
    }
  } catch {}
}

async function skipOnInstagramTab() {
  try {
    const tabs = await chrome.tabs.query({ url: 'https://www.instagram.com/*' });
    if (!tabs.length) return;
    const target = tabs.find((t) => t.active) || tabs.find((t) => (t.url || '').includes('/reel')) || tabs[0];
    if (target?.id) {
      await chrome.tabs.sendMessage(target.id, { type: 'SKIP_REEL' }).catch(() => {});
    }
  } catch {}
}

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  if (msg?.type === 'HOST_STATE_UPDATE' && msg.state) {
    latestState = msg.state;
    updateBadge(latestState);
    chrome.storage.local.set({ hostState: latestState });
    broadcastOverlayToActiveTabs(latestState);
    return;
  }

  if (msg?.type === 'DO_SKIP_REEL') {
    skipOnInstagramTab();
    return;
  }

  if (msg?.type === 'GET_PROMAX_GIFS') {
    getProMaxGifDataUrls().then((urls) => sendResponse(urls)).catch(() => sendResponse({ alarm: '', alert: '' }));
    return true;
  }

  if (msg?.type === 'REEL_DETECTED' && msg.payload) {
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

chrome.runtime.onStartup.addListener(() => ensureOffscreen());
chrome.runtime.onInstalled.addListener(() => ensureOffscreen());
chrome.alarms.create('host-keepalive', { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(() => ensureOffscreen());

ensureOffscreen();
