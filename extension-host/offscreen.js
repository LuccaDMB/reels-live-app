(() => {
  const HOST_PARTICIPANT_ID = '__host__';
  const PRO_MAX_DURATION_MS = 10000;
  const PRO_MAX_COOLDOWN_MS = 8000;
  const VIEWER_STALE_MS = 95000;
  const HOST_HEARTBEAT_MS = 40000;

  let relay = null;
  let peerOnline = false; // relay connected (kept as peerOnline for popup/state compat)
  let isStreaming = false;
  let currentReel = null;
  let lastSkipSeq = 0;

  const viewers = new Map(); // viewerId -> lastSeen timestamp
  const skipVotes = new Set(); // viewerId (or '__host__')
  const pauseRequests = []; // HOST ONLY - reasons never sent to viewers

  let proMaxActive = false;
  let proMaxEndsAt = 0;
  let proMaxSeq = 0;
  let lastProMaxAt = 0;

  let pauseActive = false;
  let pauseEndsAt = 0;

  function pruneViewers() {
    const cutoff = Date.now() - VIEWER_STALE_MS;
    let removed = false;
    for (const [id, seen] of viewers) {
      if (seen < cutoff) {
        viewers.delete(id);
        skipVotes.delete(id);
        removed = true;
      }
    }
    return removed;
  }

  function getActiveViewerIds() {
    pruneViewers();
    return new Set(viewers.keys());
  }

  // Host counts as 1 equal participant alongside connected viewers
  function getTotalParticipantCount(viewerIds) {
    return viewerIds.size + 1;
  }

  // Strict majority of all participants (host counts as 1): 5 watching -> 3, 7 -> 4.
  function getThreshold(totalCount) {
    return Math.max(1, Math.floor(totalCount / 2) + 1);
  }

  function getCooldownRemaining() {
    return Math.max(0, Math.ceil((lastProMaxAt + PRO_MAX_COOLDOWN_MS - Date.now()) / 1000));
  }

  function getHostSnapshot() {
    const viewersSet = getActiveViewerIds();
    const totalCount = getTotalParticipantCount(viewersSet);
    return {
      peerOnline,
      isStreaming,
      viewerCount: totalCount,
      remoteViewerCount: viewersSet.size,
      currentReel,
      skipVotes: skipVotes.size,
      skipThreshold: getThreshold(totalCount),
      mySkipVote: skipVotes.has(HOST_PARTICIPANT_ID),
      lastSkipSeq,
      proMaxActive,
      proMaxCooldownRemaining: getCooldownRemaining(),
      proMaxEndsAt,
      proMaxSeq,
      pauseActive,
      pauseEndsAt,
      pauseRequests: pauseRequests.filter((r) => r.status === 'pending'),
      recentPauseCount: pauseRequests.length
    };
  }

  function buildViewerStatePayload() {
    const viewersSet = getActiveViewerIds();
    const totalCount = getTotalParticipantCount(viewersSet);
    const pauseStatuses = {};
    for (let i = pauseRequests.length - 1; i >= 0; i--) {
      pauseStatuses[pauseRequests[i].viewerId] = pauseRequests[i].status;
    }
    return {
      kind: 'state',
      isStreaming,
      currentReel,
      viewerCount: totalCount,
      skipVotes: skipVotes.size,
      skipThreshold: getThreshold(totalCount),
      skipVoterIds: [...skipVotes],
      lastSkipSeq,
      proMaxActive,
      proMaxCooldownRemaining: getCooldownRemaining(),
      pauseActive,
      pauseEndsAt: pauseActive ? pauseEndsAt : null,
      pauseStatuses
    };
  }

  function notifyBackground() {
    chrome.runtime.sendMessage({
      type: 'HOST_STATE_UPDATE',
      state: getHostSnapshot()
    }).catch(() => {});
  }

  let stateDirty = false;
  let statePublishing = false;

  async function flushViewerState() {
    if (statePublishing) return;
    statePublishing = true;
    try {
      while (stateDirty) {
        if (!relay || !relay.isConnected()) break;
        const payload = buildViewerStatePayload();
        stateDirty = false;
        const ok = await relay.publish(payload);
        if (!ok) {
          stateDirty = true;
          break;
        }
      }
    } finally {
      statePublishing = false;
    }
  }

  function broadcastViewers() {
    stateDirty = true;
    flushViewerState();
  }

  function syncAll() {
    broadcastViewers();
    notifyBackground();
  }

  function sendToastTo(viewerId, message) {
    if (!relay || !relay.isConnected()) return;
    relay.publish({ kind: 'toast', to: viewerId, message }).catch(() => {});
  }

  function triggerSkip() {
    lastSkipSeq++;
    skipVotes.clear();
    chrome.runtime.sendMessage({ type: 'DO_SKIP_REEL' }).catch(() => {});
    syncAll();
  }

  function triggerProMax(bypassCooldown = false) {
    const now = Date.now();
    if (!bypassCooldown && lastProMaxAt && now < lastProMaxAt + PRO_MAX_COOLDOWN_MS) {
      return false;
    }
    lastProMaxAt = now;
    proMaxSeq++;
    proMaxActive = true;
    proMaxEndsAt = now + PRO_MAX_DURATION_MS;
    syncAll();
    try { window.ReelsAudio?.playAtomicSiren(10); } catch {}
    return true;
  }

  function stopProMax() {
    proMaxActive = false;
    proMaxEndsAt = 0;
    try { window.ReelsAudio?.stopSiren(); } catch {}
    syncAll();
  }

  function startPause(durationSeconds) {
    const sec = Math.max(10, Math.min(3600, parseInt(durationSeconds, 10) || 60));
    pauseActive = true;
    pauseEndsAt = Date.now() + sec * 1000;
    syncAll();
  }

  function stopPause() {
    pauseActive = false;
    pauseEndsAt = 0;
    syncAll();
  }

  function handleRelayMessage(data) {
    if (!data || typeof data !== 'object' || !data.type) return;
    if (data.kind !== 'action') return;
    const viewerId = String(data.from || '').slice(0, 32);
    if (!viewerId || viewerId === HOST_PARTICIPANT_ID) return;

    const now = Date.now();
    const known = viewers.has(viewerId);
    viewers.set(viewerId, now);

    if (data.type === 'hello') {
      syncAll();
      return;
    }
    if (data.type === 'ping') {
      if (!known) syncAll();
      return;
    }

    if (!isStreaming) {
      sendToastTo(viewerId, 'O host ainda não iniciou os Reels.');
      return;
    }

    if (data.type === 'skip_vote') {
      if (skipVotes.has(viewerId)) skipVotes.delete(viewerId);
      else skipVotes.add(viewerId);
      const totalCount = getTotalParticipantCount(getActiveViewerIds());
      if (skipVotes.size >= getThreshold(totalCount)) {
        triggerSkip();
      } else {
        syncAll();
      }
    } else if (data.type === 'pro_max') {
      const ok = triggerProMax(false);
      if (!ok) {
        sendToastTo(viewerId, 'PRO MAX em recarga! Aguarde uns segundos.');
      }
    } else if (data.type === 'pause_request') {
      // Reason is optional: viewers can request a pause without writing anything.
      const reason = String(data.reason || '').trim().slice(0, 280);
      const durationSeconds = Math.max(10, Math.min(3600, parseInt(data.durationSeconds, 10) || 60));
      for (const old of pauseRequests) {
        if (old.viewerId === viewerId && old.status === 'pending') old.status = 'cancelled';
      }
      pauseRequests.unshift({
        id: Math.random().toString(36).slice(2, 10),
        viewerId,
        reason,
        durationSeconds,
        status: 'pending',
        createdAt: Date.now()
      });
      try { window.ReelsAudio?.playHostChime(); } catch {}
      syncAll();
    }
  }

  function startRelay() {
    if (!window.ReelsRelay) return;
    const { TOPICS, createRelay } = window.ReelsRelay;
    relay = createRelay({
      subscribeTopic: TOPICS.inbox,
      publishTopic: TOPICS.state,
      onMessage: handleRelayMessage,
      onStatus: (connected) => {
        peerOnline = connected;
        if (connected) {
          broadcastViewers();
        } else {
          stateDirty = true;
        }
        notifyBackground();
      }
    });
    relay.start();
  }

  chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
    if (!msg?.target || msg.target !== 'host-offscreen') return;

    if (msg.type === 'GET_STATE') {
      sendResponse(getHostSnapshot());
      return true;
    }

    if (msg.type === 'SET_STREAMING') {
      isStreaming = !!msg.value;
      if (!isStreaming) {
        skipVotes.clear();
        stopProMax();
        stopPause();
      }
      syncAll();
      sendResponse({ ok: true, isStreaming });
      return true;
    }

    if (msg.type === 'REEL_DETECTED' && msg.payload) {
      const changed = !currentReel || currentReel.code !== msg.payload.code;
      currentReel = msg.payload;
      if (changed) skipVotes.clear();
      syncAll();
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'HOST_SKIP_VOTE') {
      if (!isStreaming) {
        sendResponse({ ok: false, reason: 'not_streaming' });
        return true;
      }
      if (skipVotes.has(HOST_PARTICIPANT_ID)) skipVotes.delete(HOST_PARTICIPANT_ID);
      else skipVotes.add(HOST_PARTICIPANT_ID);
      const totalCount = getTotalParticipantCount(getActiveViewerIds());
      if (skipVotes.size >= getThreshold(totalCount)) {
        triggerSkip();
      } else {
        syncAll();
      }
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'FORCE_SKIP') {
      triggerSkip();
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'TRIGGER_PRO_MAX') {
      triggerProMax(true);
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'STOP_PRO_MAX') {
      stopProMax();
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'START_PAUSE') {
      startPause(msg.durationSeconds || 90);
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'EXTEND_PAUSE') {
      if (pauseActive) pauseEndsAt += (msg.seconds || 30) * 1000;
      syncAll();
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'STOP_PAUSE') {
      stopPause();
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'DECIDE_PAUSE') {
      const req = pauseRequests.find((r) => r.id === msg.id);
      if (req) {
        req.status = msg.approve ? 'approved' : 'rejected';
        if (msg.approve) startPause(req.durationSeconds);
        else syncAll();
      }
      sendResponse({ ok: true });
      return true;
    }
  });

  let lastCooldownRemaining = 0;
  setInterval(() => {
    const now = Date.now();
    let changed = false;
    if (proMaxActive && now >= proMaxEndsAt) {
      proMaxActive = false;
      proMaxEndsAt = 0;
      try { window.ReelsAudio?.stopSiren(); } catch {}
      changed = true;
    }
    if (pauseActive && now >= pauseEndsAt) {
      pauseActive = false;
      pauseEndsAt = 0;
      changed = true;
    }
    const cdRemaining = getCooldownRemaining();
    if (cdRemaining !== lastCooldownRemaining) {
      lastCooldownRemaining = cdRemaining;
      changed = true;
    }
    if (changed) syncAll();
  }, 500);

  setInterval(() => {
    if (pruneViewers()) syncAll();
  }, 5000);

  // Heartbeat state so viewers know the host is still alive across networks.
  setInterval(() => {
    broadcastViewers();
  }, HOST_HEARTBEAT_MS);

  startRelay();
})();
