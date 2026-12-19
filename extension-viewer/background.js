const OFFSCREEN_URL = chrome.runtime.getURL('offscreen.html');
let viewerId = '';
let lastConnected = false;
let lastState = { isStreaming: false };

async function getViewerId() {
  if (viewerId) return viewerId;
  const stored = await chrome.storage.local.get(['viewerId']);
  if (stored.viewerId) {
    viewerId = stored.viewerId;
    return viewerId;
  }
  viewerId = (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(16).slice(2)).slice(0, 14);
  await chrome.storage.local.set({ viewerId });
  return viewerId;
}

async function ensureOffscreen() {
  try {
    const existing = await chrome.runtime.getContexts({
      contextTypes: ['OFFSCREEN_DOCUMENT'],
      documentUrls: [OFFSCREEN_URL]
    });
    if (existing.length === 0) {
      await chrome.offscreen.createDocument({
        url: 'offscreen.html',
        reasons: ['BLOBS'],
        justification: 'Mantem conexao PeerJS com o host para mostrar os botoes apenas durante a live.'
      });
    }
    const id = await getViewerId();
    chrome.runtime.sendMessage({ target: 'viewer-offscreen', type: 'INIT_ID', viewerId: id }).catch(() => {});
  } catch {}
}

async function broadcastToTabs(state, toast = null) {
  try {
    const tabs = await chrome.tabs.query({});
    for (const tab of tabs) {
      if (!tab.id || !tab.url || tab.url.startsWith('chrome://') || tab.url.startsWith('brave://') || tab.url.startsWith('edge://')) continue;
      chrome.tabs.sendMessage(tab.id, { type: 'VIEWER_STATE', connected: lastConnected, state, toast }).catch(() => {});
    }
  } catch {}
}

function updateBadge() {
  if (lastConnected && lastState?.isStreaming) {
    chrome.action.setBadgeText({ text: 'ON' });
    chrome.action.setBadgeBackgroundColor({ color: '#22c55e' });
  } else {
    chrome.action.setBadgeText({ text: '' });
  }
}

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  if (msg?.type === 'VIEWER_STATE_UPDATE') {
    lastConnected = !!msg.connected;
    lastState = msg.state || { isStreaming: false };
    updateBadge();
    broadcastToTabs(lastState, msg.toast || null);
    return;
  }

  if (msg?.type === 'GET_VIEWER_STATE') {
    ensureOffscreen().then(() => {
      sendResponse({ connected: lastConnected, state: lastState });
    });
    return true;
  }

  if (msg?.type === 'VIEWER_ACTION') {
    ensureOffscreen().then(() => {
      chrome.runtime.sendMessage({ target: 'viewer-offscreen', type: 'SEND_ACTION', payload: msg.payload }, (r) => {
        sendResponse(r || { ok: false });
      });
    });
    return true;
  }
});

chrome.runtime.onStartup.addListener(() => ensureOffscreen());
chrome.runtime.onInstalled.addListener(() => ensureOffscreen());
chrome.alarms.create('viewer-keepalive', { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(() => ensureOffscreen());

ensureOffscreen();
