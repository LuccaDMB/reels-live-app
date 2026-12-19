const API_BASE = 'http://localhost:5150';
let sseAbort = null;
let sseActive = false;
let lastReel = null;
let connected = false;

async function postJson(path, body) {
  try {
    const res = await fetch(`${API_BASE}${path}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body ?? {})
    });
    connected = res.ok;
    return res.ok;
  } catch {
    connected = false;
    return false;
  }
}

async function forwardSkipToInstagramTab() {
  try {
    const tabs = await chrome.tabs.query({ url: 'https://www.instagram.com/*' });
    if (!tabs.length) return;
    const target = tabs.find((t) => t.active) || tabs.find((t) => (t.url || '').includes('/reel')) || tabs[0];
    if (target?.id) {
      await chrome.tabs.sendMessage(target.id, { type: 'SKIP_REEL' }).catch(() => {});
    }
  } catch {}
}

// Streaming SSE reader (compatible with Manifest V3 Service Workers)
async function startExtensionStream() {
  if (sseActive) return;
  sseActive = true;

  while (sseActive) {
    sseAbort = new AbortController();
    try {
      const res = await fetch(`${API_BASE}/api/events/extension`, {
        signal: sseAbort.signal,
        headers: { Accept: 'text/event-stream' }
      });

      if (!res.ok || !res.body) {
        connected = false;
        await new Promise((r) => setTimeout(r, 3000));
        continue;
      }

      connected = true;
      const reader = res.body.getReader();
      const decoder = new TextDecoder();
      let buffer = '';
      let currentEvent = 'message';

      while (true) {
        const { done, value } = await reader.read();
        if (done) break;
        buffer += decoder.decode(value, { stream: true });

        let idx;
        while ((idx = buffer.indexOf('\n\n')) >= 0) {
          const block = buffer.slice(0, idx);
          buffer = buffer.slice(idx + 2);
          currentEvent = 'message';

          for (const line of block.split('\n')) {
            if (line.startsWith('event:')) {
              currentEvent = line.slice(6).trim();
            } else if (line.startsWith('data:')) {
              const raw = line.slice(5).trim();
              if (currentEvent === 'skip') {
                await forwardSkipToInstagramTab();
              }
              try { JSON.parse(raw); } catch {}
            }
          }
        }
      }
    } catch {
      connected = false;
    }

    await new Promise((r) => setTimeout(r, 2500));
  }
}

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  if (msg?.type === 'REEL_DETECTED' && msg.payload) {
    lastReel = msg.payload;
    chrome.storage.local.set({ lastReel });
    postJson('/api/host/reel', msg.payload);
    sendResponse({ ok: true });
    return true;
  }

  if (msg?.type === 'GET_STATUS') {
    sendResponse({ connected, lastReel });
    return true;
  }
});

// Keep server extension heartbeat fresh
setInterval(() => {
  postJson('/api/host/extension-ping', {});
  startExtensionStream();
}, 10000);

chrome.storage.local.get(['lastReel']).then((d) => {
  if (d.lastReel) lastReel = d.lastReel;
});

postJson('/api/host/extension-ping', {});
startExtensionStream();
