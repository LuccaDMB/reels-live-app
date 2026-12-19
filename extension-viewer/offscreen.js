(() => {
  const HOST_PEER_ID = 'reelslive-luccadmb-main';
  let viewerId = '';
  let peer = null;
  let conn = null;
  let connected = false;
  let latestState = { isStreaming: false };

  function emitState(st, toast = null) {
    latestState = st || { isStreaming: false };
    chrome.runtime.sendMessage({
      type: 'VIEWER_STATE_UPDATE',
      connected,
      state: latestState,
      toast
    }).catch(() => {});
  }

  function browserTag() {
    const ua = navigator.userAgent || '';
    if (/OPR\//.test(ua)) return 'Opera';
    if (/Edg\//.test(ua)) return 'Edge';
    if (/Chrome\//.test(ua)) return 'Chrome';
    if (/Firefox\//.test(ua)) return 'Firefox';
    if (/Safari\//.test(ua)) return 'Safari';
    return '';
  }

  function sendToHost(payload) {
    if (conn && conn.open) {
      conn.send({ ...payload, viewerId, client: 'extension', platform: navigator.platform || '', browser: browserTag() });
      return true;
    }
    return false;
  }

  function scheduleReconnect(delay = 3500) {
    clearTimeout(scheduleReconnect._t);
    scheduleReconnect._t = setTimeout(connect, delay);
  }

  function connect() {
    if (conn && conn.open) return;
    if (!peer || peer.destroyed) {
      peer = new Peer();
      peer.on('open', () => connectToHost());
      peer.on('error', () => {
        connected = false;
        emitState({ isStreaming: false });
        scheduleReconnect(4000);
      });
      peer.on('disconnected', () => {
        connected = false;
        emitState({ isStreaming: false });
        scheduleReconnect(4000);
      });
      return;
    }
    if (peer.open) connectToHost();
  }

  function connectToHost() {
    if (!peer || !peer.open) return;
    try {
      if (conn) conn.close();
    } catch {}

    conn = peer.connect(HOST_PEER_ID, { reliable: true });
    conn.on('open', () => {
      connected = true;
      sendToHost({ type: 'hello' });
    });
    conn.on('data', (data) => {
      if (data?.type === 'state' && data.payload) {
        emitState(data.payload);
      } else if (data?.type === 'toast' && data.message) {
        emitState(latestState, data.message);
      }
    });
    conn.on('close', () => {
      connected = false;
      emitState({ isStreaming: false });
      scheduleReconnect(3500);
    });
    conn.on('error', () => {
      connected = false;
      emitState({ isStreaming: false });
      scheduleReconnect(4000);
    });
  }

  chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
    if (msg?.target !== 'viewer-offscreen') return;

    if (msg.type === 'INIT_ID' && msg.viewerId) {
      viewerId = msg.viewerId;
      connect();
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'GET_STATE') {
      sendResponse({ connected, state: latestState });
      return true;
    }

    if (msg.type === 'SEND_ACTION') {
      const ok = sendToHost(msg.payload);
      if (!ok) connect();
      sendResponse({ ok });
      return true;
    }
  });

  setInterval(() => {
    if (conn && conn.open) sendToHost({ type: 'ping' });
    else connect();
  }, 4000);

  window.addEventListener('pagehide', () => {
    try { if (conn && conn.open) sendToHost({ type: 'bye' }); } catch {}
  });
})();
