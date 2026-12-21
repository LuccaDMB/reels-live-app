(() => {
  const HOST_PARTICIPANT_ID = '__host__';
  const HOST_PEER_ID = 'reelslive-luccadmb-main';
  const PRO_MAX_DURATION_MS = 10000;
  const PRO_MAX_COOLDOWN_MS = 8000;
  const GUSTAVO_SOUND_FILE = 'assets/gustavo/gustavo-sound.webm';
  const REACTION_IDS = new Set(['arthur', 'showdebola', 'ficacaladinha', 'jadealert', 'anoes', 'tuesarna']);
  const REACTION_AUDIO_FILES = {
    arthur: 'assets/reactions/arthur-esvael.mp3',
    ficacaladinha: 'assets/reactions/fica-caladinha.mp3',
    jadealert: 'assets/reactions/jade-alert.mp3',
    tuesarna: 'assets/reactions/tu-e-sarna.mp3'
  };

  const VIEWER_STALE_MS = 15000; // drop viewers that stop pinging (closed tab / lost network)

  let peer = null;
  let peerOnline = false;
  let isStreaming = false;
  let currentReel = null;
  let lastSkipSeq = 0;

  const connections = new Map(); // peerId -> { conn, viewerId }
  const lastSeen = new Map(); // peerId -> timestamp of last message
  const skipVotes = new Set(); // viewerId
  const pauseRequests = []; // HOST ONLY — never sent to viewers!

  let proMaxActive = false;
  let proMaxEndsAt = 0;
  let proMaxSeq = 0;
  let lastProMaxAt = 0;

  // REELS DO GUSTAVO: mirrors PRO MAX (same duration/cooldown) but uses the
  // audio from the YouTube Short MBomkzK4amI instead of the siren and never
  // writes to liveProMax/liveRatings, so it grants no vote and enters no archive.
  let gustavoActive = false;
  let gustavoEndsAt = 0;
  let gustavoSeq = 0;
  let lastGustavoAt = 0;

  let pauseActive = false;
  let pauseEndsAt = 0;

  // Ratings given during the current live: key -> { reel, votes: Map(viewerId -> 1..5) }
  const liveRatings = new Map();
  // Reels that received PRO MAX during the current live: key -> { reel, at, count }
  const liveProMax = new Map();

  function reelKey(reel) {
    const raw = String(reel?.kind || '').toLowerCase();
    const kind = raw === 'p' || raw === 'tv' ? raw : 'reel';
    return `${kind}:${reel?.code || reel?.url || ''}`;
  }

  function getMyRating(viewerId) {
    if (!currentReel) return 0;
    const entry = liveRatings.get(reelKey(currentReel));
    return entry?.votes.get(viewerId) || 0;
  }

  function getRatedLiveItems() {
    const items = [];
    for (const [key, entry] of liveRatings.entries()) {
      if (!entry.reel || !entry.votes.size) continue;
      let sum = 0;
      for (const value of entry.votes.values()) sum += value;
      items.push({
        key,
        reel: entry.reel,
        average: Math.round((sum / entry.votes.size) * 100) / 100,
        votes: entry.votes.size
      });
    }
    items.sort((a, b) => b.average - a.average || b.votes - a.votes);
    return items;
  }

  // Top rated reels of the live, plus every reel that got PRO MAX during the live
  // (even when they fall outside the top 5 or got no votes at all).
  function getLiveArchiveItems(limit = 5) {
    const rated = getRatedLiveItems();
    const top = rated.slice(0, limit);
    const topKeys = new Set(top.map((it) => it.key));
    const extras = [];
    for (const [key, entry] of liveProMax.entries()) {
      if (topKeys.has(key) || !entry.reel) continue;
      const ratedItem = rated.find((it) => it.key === key);
      extras.push({
        key,
        reel: entry.reel,
        average: ratedItem ? ratedItem.average : 0,
        votes: ratedItem ? ratedItem.votes : 0
      });
    }
    extras.sort((a, b) => b.average - a.average || b.votes - a.votes);
    return [...top, ...extras].map((it) => {
      const pm = liveProMax.get(it.key);
      return {
        reel: it.reel,
        average: it.average,
        votes: it.votes,
        proMax: !!pm,
        proMaxCount: pm ? Math.max(1, pm.count || 1) : 0
      };
    });
  }

  function isAlive(peerId, entry) {
    if (!entry || !entry.conn || !entry.conn.open) return false;
    const seen = lastSeen.get(peerId) || 0;
    return Date.now() - seen <= VIEWER_STALE_MS;
  }

  function getActiveViewerIds() {
    const ids = new Set();
    for (const [peerId, entry] of connections) {
      if (isAlive(peerId, entry) && entry.viewerId && entry.viewerId !== '__overlay_display__') {
        ids.add(entry.viewerId);
      }
    }
    return ids;
  }

  function getActiveViewerDetails() {
    const out = [];
    const seenIds = new Set();
    for (const [peerId, entry] of connections) {
      if (!isAlive(peerId, entry) || !entry.viewerId || entry.viewerId === '__overlay_display__') continue;
      if (seenIds.has(entry.viewerId)) continue;
      seenIds.add(entry.viewerId);
      out.push({
        id: entry.viewerId.slice(0, 6),
        client: entry.client || '?',
        platform: entry.platform || '',
        browser: entry.browser || ''
      });
    }
    return out;
  }

  function removeConnection(peerId, expectedConn = null) {
    const entry = connections.get(peerId);
    if (!entry) {
      lastSeen.delete(peerId);
      return false;
    }
    if (expectedConn && entry.conn !== expectedConn) return false;
    connections.delete(peerId);
    lastSeen.delete(peerId);
    const stillActive = Array.from(connections.values()).some(
      (e) => e.viewerId === entry.viewerId && e.conn && e.conn.open
    );
    if (!stillActive) skipVotes.delete(entry.viewerId);
    try { entry.conn.close(); } catch {}
    return true;
  }

  // Host counts as 1 equal participant alongside connected viewers
  function getTotalParticipantCount(viewerIds) {
    return viewerIds.size + 1;
  }

  function getThreshold(totalCount) {
    return totalCount <= 1 ? 1 : Math.ceil(totalCount / 2);
  }

  function getHostSnapshot() {
    const viewers = getActiveViewerIds();
    const totalCount = getTotalParticipantCount(viewers);
    const cdRemaining = Math.max(0, Math.ceil((lastProMaxAt + PRO_MAX_COOLDOWN_MS - Date.now()) / 1000));
    const gustavoCdRemaining = Math.max(0, Math.ceil((lastGustavoAt + PRO_MAX_COOLDOWN_MS - Date.now()) / 1000));
    return {
      peerOnline,
      isStreaming,
      viewerCount: viewers.size,
      participantCount: totalCount,
      remoteViewerCount: viewers.size,
      viewers: getActiveViewerDetails(),
      currentReel,
      skipVotes: skipVotes.size,
      skipThreshold: getThreshold(totalCount),
      mySkipVote: skipVotes.has(HOST_PARTICIPANT_ID),
      lastSkipSeq,
      proMaxActive,
      proMaxCooldownRemaining: cdRemaining,
      proMaxEndsAt,
      proMaxSeq,
      gustavoActive,
      gustavoCooldownRemaining: gustavoCdRemaining,
      gustavoEndsAt,
      gustavoSeq,
      pauseActive,
      pauseEndsAt,
      pauseRequests: pauseRequests.filter((r) => r.status === 'pending'),
      recentPauseCount: pauseRequests.length
    };
  }

  function notifyBackground() {
    chrome.runtime.sendMessage({
      type: 'HOST_STATE_UPDATE',
      state: getHostSnapshot()
    }).catch(() => {});
  }

  function broadcastViewers() {
    const viewers = getActiveViewerIds();
    const totalCount = getTotalParticipantCount(viewers);
    const threshold = getThreshold(totalCount);
    const cdRemaining = Math.max(0, Math.ceil((lastProMaxAt + PRO_MAX_COOLDOWN_MS - Date.now()) / 1000));

    for (const entry of connections.values()) {
      if (!entry.conn.open) continue;
      const myReq = pauseRequests.find((r) => r.viewerId === entry.viewerId);
      entry.conn.send({
        type: 'state',
        payload: {
          isStreaming,
          currentReel,
          viewerCount: viewers.size,
          skipVotes: skipVotes.size,
          skipThreshold: threshold,
          mySkipVote: skipVotes.has(entry.viewerId),
          lastSkipSeq,
          proMaxActive,
          proMaxCooldownRemaining: cdRemaining,
          pauseActive,
          pauseEndsAt: pauseActive ? pauseEndsAt : null,
          myPauseStatus: myReq ? myReq.status : null,
          myRating: getMyRating(entry.viewerId)
        }
      });
    }
  }

  function syncAll() {
    broadcastViewers();
    notifyBackground();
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
    if (gustavoActive) { gustavoActive = false; gustavoEndsAt = 0; }
    if (isStreaming && currentReel) {
      const key = reelKey(currentReel);
      const prev = liveProMax.get(key);
      liveProMax.set(key, { reel: currentReel, at: now, count: (prev?.count || 0) + 1 });
    }
    syncAll();
    try { window.ReelsAudio?.stopGustavoSound(); } catch {}
    try { window.ReelsAudio?.playAtomicSiren(10); } catch {}
    return true;
  }

  function stopProMax() {
    proMaxActive = false;
    proMaxEndsAt = 0;
    gustavoActive = false;
    gustavoEndsAt = 0;
    try { window.ReelsAudio?.stopSiren(); } catch {}
    try { window.ReelsAudio?.stopGustavoSound(); } catch {}
    syncAll();
  }

  // Mirrors PRO MAX (10s, same cooldown) but uses its own sound (YouTube Short
  // MBomkzK4amI) and has NO liveProMax entry: no vote, nothing extra in Melhores.
  function triggerGustavo(bypassCooldown = false) {
    const now = Date.now();
    if (!bypassCooldown && lastGustavoAt && now < lastGustavoAt + PRO_MAX_COOLDOWN_MS) {
      return false;
    }
    lastGustavoAt = now;
    gustavoSeq++;
    gustavoActive = true;
    gustavoEndsAt = now + PRO_MAX_DURATION_MS;
    if (proMaxActive) { proMaxActive = false; proMaxEndsAt = 0; }
    syncAll();
    try { window.ReelsAudio?.stopSiren(); } catch {}
    try {
      window.ReelsAudio?.playGustavoSound(chrome.runtime.getURL(GUSTAVO_SOUND_FILE));
    } catch {}
    return true;
  }

  function stopGustavo() {
    gustavoActive = false;
    gustavoEndsAt = 0;
    try { window.ReelsAudio?.stopGustavoSound(); } catch {}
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

  function handleViewerMessage(conn, data) {
    if (!data || !data.type) return;
    lastSeen.set(conn.peer, Date.now());
    if (data.type === 'bye') {
      if (removeConnection(conn.peer, conn)) syncAll();
      return;
    }
    const viewerId = String(data.viewerId || conn.peer).slice(0, 24);
    const prev = connections.get(conn.peer);
    connections.set(conn.peer, {
      conn,
      viewerId,
      client: data.client || prev?.client || '',
      platform: data.platform || prev?.platform || '',
      browser: data.browser || prev?.browser || ''
    });

    if (data.type === 'hello') {
      syncAll();
      return;
    }
    if (data.type === 'ping') {
      // Heartbeat: keeps the viewer counted as alive, no need to re-broadcast every ping.
      return;
    }

    if (!isStreaming) {
      conn.send({ type: 'toast', message: 'O host ainda não iniciou os Reels.' });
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
        conn.send({ type: 'toast', message: 'PRO MAX em recarga! Aguarde uns segundos.' });
      }
    } else if (data.type === 'pause_request') {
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
      window.ReelsAudio.playHostChime();
      syncAll();
    } else if (data.type === 'rate_reel') {
      const score = parseInt(data.score, 10);
      if (!currentReel || !(score >= 1 && score <= 5)) return;
      const key = reelKey(currentReel);
      let entry = liveRatings.get(key);
      if (!entry) {
        entry = { reel: currentReel, votes: new Map() };
        liveRatings.set(key, entry);
      }
      entry.reel = currentReel;
      entry.votes.set(viewerId, score);
      conn.send({ type: 'toast', message: `⭐ Nota ${score}/5 enviada!` });
      syncAll();
    } else if (data.type === 'reaction') {
      const reaction = String(data.reaction || '');
      if (!REACTION_IDS.has(reaction)) return;
      chrome.runtime.sendMessage({ type: 'TRIGGER_REACTION', reaction }).catch(() => {});
      conn.send({ type: 'toast', message: '📢 Reação enviada!' });
    }
  }

  function startPeer() {
    if (peer && !peer.destroyed) return;
    peer = new Peer(HOST_PEER_ID);

    peer.on('open', () => {
      peerOnline = true;
      notifyBackground();
    });

    peer.on('connection', (conn) => {
      conn.on('data', (data) => handleViewerMessage(conn, data));
      conn.on('close', () => {
        if (removeConnection(conn.peer, conn)) syncAll();
      });
    });

    peer.on('disconnected', () => {
      peerOnline = false;
      notifyBackground();
      setTimeout(() => {
        try { if (peer && !peer.destroyed) peer.reconnect(); } catch {}
      }, 2500);
    });

    peer.on('error', () => {
      peerOnline = false;
      notifyBackground();
      setTimeout(() => {
        try { if (peer) peer.destroy(); } catch {}
        peer = null;
        startPeer();
      }, 4000);
    });
  }

  chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
    if (!msg?.target || msg.target !== 'host-offscreen') return;

    if (msg.type === 'GET_STATE') {
      sendResponse(getHostSnapshot());
      return true;
    }

    if (msg.type === 'PLAY_REACTION_AUDIO') {
      const file = REACTION_AUDIO_FILES[msg.reaction];
      if (file) {
        const url = chrome.runtime.getURL(file);
        const reaction = msg.reaction;
        const seq = msg.seq;
        window.ReelsAudio?.playReactionAudio(url, () => {
          chrome.runtime.sendMessage({ type: 'REACTION_AUDIO_ENDED', reaction, seq }).catch(() => {});
        }, Number(msg.maxMs) || 0);
      }
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'STOP_REACTION_AUDIO') {
      window.ReelsAudio?.stopReactionAudio();
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'SET_STREAMING') {
      const wasStreaming = isStreaming;
      isStreaming = !!msg.value;
      if (!isStreaming) {
        const topReels = getLiveArchiveItems(5);
        skipVotes.clear();
        stopProMax();
        stopGustavo();
        stopPause();
        liveRatings.clear();
        liveProMax.clear();
        if (wasStreaming && topReels.length > 0) {
          chrome.runtime.sendMessage({ type: 'PUBLISH_TOP_REELS', items: topReels }).catch(() => {});
        }
      } else if (!wasStreaming) {
        liveRatings.clear();
        liveProMax.clear();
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

    if (msg.type === 'TRIGGER_GUSTAVO') {
      triggerGustavo(true);
      sendResponse({ ok: true });
      return true;
    }

    if (msg.type === 'STOP_GUSTAVO') {
      stopGustavo();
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
    // Prune viewers whose heartbeat stopped (closed tab, lost connection, etc.).
    for (const [peerId, entry] of Array.from(connections.entries())) {
      const seen = lastSeen.get(peerId) || 0;
      if (!entry.conn || !entry.conn.open || now - seen > VIEWER_STALE_MS) {
        if (removeConnection(peerId, entry.conn)) changed = true;
      }
    }
    if (proMaxActive && now >= proMaxEndsAt) {
      proMaxActive = false;
      proMaxEndsAt = 0;
      try { window.ReelsAudio?.stopSiren(); } catch {}
      try { window.ReelsAudio?.stopGustavoSound(); } catch {}
      changed = true;
    }
    if (gustavoActive && now >= gustavoEndsAt) {
      gustavoActive = false;
      gustavoEndsAt = 0;
      try { window.ReelsAudio?.stopGustavoSound(); } catch {}
      changed = true;
    }
    if (pauseActive && now >= pauseEndsAt) {
      pauseActive = false;
      pauseEndsAt = 0;
      changed = true;
    }
    const cdRemaining = lastProMaxAt
      ? Math.max(0, Math.ceil((lastProMaxAt + PRO_MAX_COOLDOWN_MS - now) / 1000))
      : 0;
    if (cdRemaining !== lastCooldownRemaining) {
      lastCooldownRemaining = cdRemaining;
      changed = true;
    }
    if (changed) syncAll();
  }, 500);

  startPeer();
})();
