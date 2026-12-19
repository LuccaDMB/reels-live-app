(() => {
  const PING_INTERVAL_MS = 30000;
  const STATE_STALE_MS = 100000;

  let viewerId = '';
  let relay = null;
  let connected = false;
  let latestState = { isStreaming: false };
  let lastStateAt = 0;

  function emitState(st, toast = null) {
    latestState = st || { isStreaming: false };
    chrome.runtime.sendMessage({
      type: 'VIEWER_STATE_UPDATE',
      connected,
      state: latestState,
      toast
    }).catch(() => {});
  }

  function sendToHost(payload) {
    if (!relay || !relay.isConnected() || !viewerId) return false;
    relay.publish({ ...payload, kind: 'action', from: viewerId }).catch(() => {});
    return true;
  }

  function personalize(data) {
    const st = { ...data };
    st.mySkipVote = Array.isArray(data.skipVoterIds) ? data.skipVoterIds.includes(viewerId) : false;
    st.myPauseStatus = data.pauseStatuses && viewerId ? (data.pauseStatuses[viewerId] || null) : null;
    delete st.kind;
    delete st.id;
    delete st.skipVoterIds;
    delete st.pauseStatuses;
    return st;
  }

  function handleRelayMessage(data) {
    if (!data || typeof data !== 'object') return;
    if (data.kind === 'toast') {
      if (data.to === viewerId && data.message) emitState(latestState, data.message);
      return;
    }
    if (data.kind === 'state') {
      lastStateAt = Date.now();
      emitState(personalize(data));
    }
  }

  function startRelay() {
    if (relay || !window.ReelsRelay) return;
    const { TOPICS, createRelay } = window.ReelsRelay;
    relay = createRelay({
      subscribeTopic: TOPICS.state,
      publishTopic: TOPICS.inbox,
      onMessage: handleRelayMessage,
      onStatus: (ok) => {
        connected = !!ok;
        if (connected) {
          sendToHost({ type: 'hello' });
        } else {
          lastStateAt = 0;
          emitState({ isStreaming: false });
        }
      }
    });
    relay.start();
  }

  chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
    if (msg?.target !== 'viewer-offscreen') return;

    if (msg.type === 'INIT_ID' && msg.viewerId) {
      viewerId = msg.viewerId;
      startRelay();
      if (relay?.isConnected()) sendToHost({ type: 'hello' });
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'GET_STATE') {
      sendResponse({ connected, state: latestState });
      return true;
    }

    if (msg.type === 'SEND_ACTION') {
      const ok = sendToHost(msg.payload);
      sendResponse({ ok });
      return true;
    }
  });

  setInterval(() => {
    if (relay?.isConnected()) {
      if (viewerId) sendToHost({ type: 'ping' });
    }
  }, PING_INTERVAL_MS);

  // If the host disappears without sending a stop state, hide the buttons.
  setInterval(() => {
    if (lastStateAt && latestState?.isStreaming && Date.now() - lastStateAt > STATE_STALE_MS) {
      lastStateAt = 0;
      emitState({ isStreaming: false });
    }
  }, 5000);

  // Robust startup: the background may have sent INIT_ID before this document
  // finished loading, so read the persisted id ourselves (or ask for one).
  try {
    chrome.storage.local.get(['viewerId']).then((stored) => {
      if (viewerId) return;
      if (stored && stored.viewerId) {
        viewerId = stored.viewerId;
        startRelay();
      } else {
        chrome.runtime.sendMessage({ type: 'VIEWER_NEED_ID' }).catch(() => {});
      }
    }).catch(() => {});
  } catch {}
})();
