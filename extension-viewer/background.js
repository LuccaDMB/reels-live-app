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

async function hasOffscreenDocument() {
  try {
    if (!chrome.runtime.getContexts) return false;
    const existing = await chrome.runtime.getContexts({
      contextTypes: ['OFFSCREEN_DOCUMENT'],
      documentUrls: [OFFSCREEN_URL]
    });
    return existing.length > 0;
  } catch {
    return false;
  }
}

async function ensureOffscreen() {
  try {
    if (!(await hasOffscreenDocument())) {
      try {
        await chrome.offscreen.createDocument({
          url: 'offscreen.html',
          reasons: ['BLOBS'],
          justification: 'Mantem a conexao com o relay (ntfy) para mostrar os botoes apenas durante a live.'
        });
      } catch {
        // Already exists (or getContexts is unavailable on older Chromium/Opera builds).
      }
    }
    const id = await getViewerId();
    chrome.runtime.sendMessage({ target: 'viewer-offscreen', type: 'INIT_ID', viewerId: id }).catch(() => {});
  } catch {}
}

function isInjectableUrl(url) {
  return !!url && (/^https?:\/\//i.test(url) || url.startsWith('file://'));
}

async function injectWidgetIntoExistingTabs() {
  try {
    const tabs = await chrome.tabs.query({});
    for (const tab of tabs) {
      if (!tab.id || !isInjectableUrl(tab.url)) continue;
      try {
        await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['viewer-widget.js'] });
      } catch {}
    }
  } catch {}
}

async function sendViewerStateToTab(tabId, state, toast) {
  try {
    await chrome.tabs.sendMessage(tabId, { type: 'VIEWER_STATE', connected: lastConnected, state, toast });
  } catch {
    // Tab was open before the extension loaded/reloaded: inject automatically, no F5 needed.
    try {
      await chrome.scripting.executeScript({ target: { tabId }, files: ['viewer-widget.js'] });
      await chrome.tabs.sendMessage(tabId, { type: 'VIEWER_STATE', connected: lastConnected, state, toast });
    } catch {}
  }
}

let pendingBroadcast = null;
let broadcastRunning = false;

async function broadcastToTabs(state, toast = null) {
  // Always deliver the newest state last, even if several updates arrive while
  // widgets are still being auto-injected into existing tabs.
  pendingBroadcast = { state, toast };
  if (broadcastRunning) return;
  broadcastRunning = true;
  try {
    while (pendingBroadcast) {
      const { state: st, toast: t } = pendingBroadcast;
      pendingBroadcast = null;
      const tabs = await chrome.tabs.query({});
      for (const tab of tabs) {
        if (!tab.id || !isInjectableUrl(tab.url)) continue;
        await sendViewerStateToTab(tab.id, st, t);
        if (pendingBroadcast) break;
      }
    }
  } catch {
  } finally {
    broadcastRunning = false;
  }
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

  if (msg?.type === 'VIEWER_NEED_ID') {
    getViewerId().then((id) => {
      chrome.runtime.sendMessage({ target: 'viewer-offscreen', type: 'INIT_ID', viewerId: id }).catch(() => {});
    }).catch(() => {});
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

chrome.runtime.onStartup.addListener(() => {
  ensureOffscreen();
  injectWidgetIntoExistingTabs();
});
chrome.runtime.onInstalled.addListener(() => {
  ensureOffscreen();
  injectWidgetIntoExistingTabs();
});
chrome.alarms.create('viewer-keepalive', { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(() => ensureOffscreen());

ensureOffscreen();
injectWidgetIntoExistingTabs();
