(() => {
  const el = (id) => document.getElementById(id);

  const hostConnDot = el('hostConnDot');
  const peerStatusPill = el('peerStatusPill');
  const hostRoomInput = el('hostRoomInput');
  const applyRoomBtn = el('applyRoomBtn');
  const shareUrlInput = el('shareUrlInput');
  const copyShareBtn = el('copyShareBtn');
  const qrImg = el('qrImg');
  const viewerPreviewLink = el('viewerPreviewLink');
  const openOverlayBtn = el('openOverlayBtn');
  const armAudioBtn = el('armAudioBtn');

  const hostViewerCount = el('hostViewerCount');
  const hostViewerNames = el('hostViewerNames');
  const hostSkipStat = el('hostSkipStat');
  const hostSkipBar = el('hostSkipBar');
  const hostSkipVoters = el('hostSkipVoters');
  const hostForceSkipBtn = el('hostForceSkipBtn');
  const liveModeBadge = el('liveModeBadge');
  const hostStatusText = el('hostStatusText');
  const hostStatusSub = el('hostStatusSub');
  const stopProMaxBtn = el('stopProMaxBtn');
  const extendPauseBtn = el('extendPauseBtn');
  const stopPauseBtn = el('stopPauseBtn');

  const hostReelTitle = el('hostReelTitle');
  const hostReelLink = el('hostReelLink');
  const reelForm = el('reelForm');
  const reelInput = el('reelInput');
  const pasteReelBtn = el('pasteReelBtn');

  const testProMaxBtn = el('testProMaxBtn');
  const testPauseBtn = el('testPauseBtn');
  const showInlineAlerts = el('showInlineAlerts');
  const showCountdownToggle = el('showCountdownToggle');
  const cooldownInput = el('cooldownInput');

  const pendingPauseBadge = el('pendingPauseBadge');
  const pauseRequestsList = el('pauseRequestsList');
  const hostLogsList = el('hostLogsList');

  const proMaxLayer = el('proMaxLayer');
  const proMaxBy = el('proMaxBy');
  const closeInlineProMax = el('closeInlineProMax');
  const pauseLayer = el('pauseLayer');
  const ytPlayerFrame = el('ytPlayerFrame');
  const pauseCountdownPill = el('pauseCountdownPill');
  const closeInlinePause = el('closeInlinePause');
  const toastEl = el('toast');

  let room = localStorage.getItem('reels_web_host_room') || window.ReelsWeb.randomRoom();
  hostRoomInput.value = room;

  let peer = null;
  let channel = null;
  const connections = new Map(); // peerId -> { conn, viewerId, name }
  const skipVotes = new Set(); // viewerId
  const pauseRequests = []; // HOST ONLY (never broadcasted!)
  const logs = [];

  let currentReel = null;
  let lastSkipSeq = 0;
  let proMaxActive = false;
  let proMaxSeq = 0;
  let proMaxEndsAt = 0;
  let proMaxByName = '';
  let lastProMaxAt = 0;
  let pauseActive = false;
  let pauseEndsAt = 0;
  let inlinePauseOpen = false;
  let inlineProMaxSeqShown = 0;

  function showToast(msg) {
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => toastEl.classList.remove('show'), 2800);
  }

  function addLog(msg) {
    const t = new Date().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
    logs.unshift({ msg, t });
    if (logs.length > 40) logs.pop();
    renderHostUI();
  }

  function getActiveViewers() {
    const seen = new Map();
    for (const entry of connections.values()) {
      if (entry.conn.open && entry.viewerId) {
        seen.set(entry.viewerId, entry.name || 'Espectador');
      }
    }
    return seen;
  }

  function getThreshold(count) {
    return count <= 1 ? 1 : Math.ceil(count / 2);
  }

  function getShareUrl() {
    const base = location.href.split('?')[0].replace(/host\.html$/i, 'index.html');
    return `${base}?room=${encodeURIComponent(room)}`;
  }

  function updateShareLinks() {
    const url = getShareUrl();
    shareUrlInput.value = url;
    viewerPreviewLink.href = url;
    qrImg.src = `https://api.qrserver.com/v1/create-qr-code/?size=160x160&data=${encodeURIComponent(url)}`;
  }

  function buildOverlayPayload() {
    return {
      room,
      currentReel,
      proMaxActive,
      proMaxSeq,
      proMaxEndsAt,
      proMaxBy: proMaxByName,
      pauseActive,
      pauseEndsAt,
      showCountdown: showCountdownToggle.checked,
      videoId: window.ReelsWeb.PAUSE_VIDEO_ID,
      pauseText: window.ReelsWeb.PAUSE_TEXT
    };
  }

  function syncOverlay() {
    const payload = buildOverlayPayload();
    try {
      localStorage.setItem(`reels_web_overlay_${room}`, JSON.stringify(payload));
    } catch {}
    if (channel) channel.postMessage(payload);

    // Inline alerts on Host tab (great for single-tab or mobile host!)
    if (showInlineAlerts.checked && proMaxActive) {
      proMaxLayer.classList.add('active');
      proMaxBy.textContent = `Acionado por ${proMaxByName || 'espectador'}!`;
      if (proMaxSeq > inlineProMaxSeqShown) {
        inlineProMaxSeqShown = proMaxSeq;
        window.ReelsWeb.mountTenorEmbeds(['hostGifAlarm', 'hostGifAlert']);
        window.ReelsAudio.playAtomicSiren(10);
      }
    } else {
      proMaxLayer.classList.remove('active');
    }

    if (showInlineAlerts.checked && pauseActive) {
      pauseLayer.classList.add('active');
      pauseCountdownPill.classList.toggle('visible', showCountdownToggle.checked);
      if (!inlinePauseOpen) {
        const vid = window.ReelsWeb.PAUSE_VIDEO_ID;
        ytPlayerFrame.innerHTML = `<iframe src="https://www.youtube.com/embed/${vid}?autoplay=1&rel=0&loop=1&playlist=${vid}" allow="autoplay; encrypted-media; picture-in-picture; fullscreen" allowfullscreen></iframe>`;
        inlinePauseOpen = true;
      }
    } else {
      pauseLayer.classList.remove('active');
      pauseCountdownPill.classList.remove('visible');
      if (inlinePauseOpen) {
        ytPlayerFrame.innerHTML = '';
        inlinePauseOpen = false;
      }
    }
  }

  function broadcastViewers() {
    const viewers = getActiveViewers();
    const count = viewers.size;
    const threshold = getThreshold(count);
    const cdSec = Math.max(0, parseInt(cooldownInput.value, 10) || 0);
    const cdRemaining = Math.max(0, Math.ceil((lastProMaxAt + cdSec * 1000 - Date.now()) / 1000));

    for (const entry of connections.values()) {
      if (!entry.conn.open) continue;
      const myReq = pauseRequests.find((r) => r.viewerId === entry.viewerId);
      entry.conn.send({
        type: 'state',
        payload: {
          currentReel,
          viewerCount: count,
          skipVotes: skipVotes.size,
          skipThreshold: threshold,
          mySkipVote: skipVotes.has(entry.viewerId),
          lastSkipSeq,
          proMaxActive,
          proMaxCooldownRemaining: cdRemaining,
          pauseActive,
          pauseEndsAt: pauseActive ? pauseEndsAt : null,
          myPauseStatus: myReq ? myReq.status : null
          // NOTE: pause justifications are NEVER sent to viewers!
        }
      });
    }
  }

  function triggerSkip(by) {
    lastSkipSeq++;
    skipVotes.clear();
    addLog(`⏭ SKIP disparado! (por ${by}) — troque para o próximo Reel.`);
    showToast('⏭ SKIP! Passe para o próximo Reel!');
    window.ReelsAudio.playSkipSound();
    broadcastViewers();
    renderHostUI();
  }

  function triggerProMax(by, bypassCooldown = false) {
    const cdSec = Math.max(0, parseInt(cooldownInput.value, 10) || 0);
    const now = Date.now();
    if (!bypassCooldown && lastProMaxAt && now < lastProMaxAt + cdSec * 1000) {
      return false;
    }
    lastProMaxAt = now;
    proMaxSeq++;
    proMaxActive = true;
    proMaxEndsAt = now + 10000;
    proMaxByName = by;
    addLog(`🚨 PRO MAX acionado por ${by}! Sirene atômica + GIFs.`);
    syncOverlay();
    broadcastViewers();
    renderHostUI();
    return true;
  }

  function startPause(durationSeconds, by) {
    pauseActive = true;
    pauseEndsAt = Date.now() + Math.max(10, durationSeconds) * 1000;
    addLog(`⏸ PAUSA NOS REELS iniciada (${window.ReelsWeb.formatDuration(durationSeconds)}) — ${by}.`);
    syncOverlay();
    broadcastViewers();
    renderHostUI();
  }

  function stopPause() {
    if (!pauseActive) return;
    pauseActive = false;
    pauseEndsAt = 0;
    addLog('▶ Pausa encerrada. De volta aos Reels!');
    syncOverlay();
    broadcastViewers();
    renderHostUI();
  }

  function renderHostUI() {
    const viewers = getActiveViewers();
    const count = viewers.size;
    const threshold = getThreshold(count);

    hostViewerCount.textContent = String(count);
    hostViewerNames.textContent = count > 0 ? Array.from(viewers.values()).join(', ') : 'Aguardando amigos entrarem pelo link…';

    hostSkipStat.textContent = `${skipVotes.size} / ${threshold}`;
    hostSkipBar.style.width = `${Math.min(100, (skipVotes.size / threshold) * 100)}%`;
    const voters = Array.from(skipVotes).map((id) => viewers.get(id) || id);
    hostSkipVoters.textContent = voters.length ? `Votaram: ${voters.join(', ')}` : 'Sem votos';

    if (proMaxActive) {
      liveModeBadge.className = 'pill danger';
      liveModeBadge.textContent = 'PRO MAX!';
      hostStatusText.textContent = '🚨 Sirene Atômica!';
      hostStatusSub.textContent = `Por ${proMaxByName}`;
      stopProMaxBtn.style.display = 'inline-flex';
      extendPauseBtn.style.display = 'none';
      stopPauseBtn.style.display = 'none';
    } else if (pauseActive) {
      liveModeBadge.className = 'pill warn';
      liveModeBadge.textContent = 'PAUSADO';
      hostStatusText.textContent = '⏸ PAUSA NOS REELS!!!';
      stopProMaxBtn.style.display = 'none';
      extendPauseBtn.style.display = 'inline-flex';
      stopPauseBtn.style.display = 'inline-flex';
    } else {
      liveModeBadge.className = 'pill ok';
      liveModeBadge.textContent = 'Normal';
      hostStatusText.textContent = 'Reels rolando';
      hostStatusSub.textContent = 'Alertas prontos';
      stopProMaxBtn.style.display = 'none';
      extendPauseBtn.style.display = 'none';
      stopPauseBtn.style.display = 'none';
    }

    if (currentReel) {
      hostReelTitle.textContent = currentReel.author ? `@${currentReel.author} — ${currentReel.code}` : `Reel ${currentReel.code}`;
      hostReelLink.href = currentReel.url;
      hostReelLink.textContent = currentReel.url;
    } else {
      hostReelTitle.textContent = 'Nenhum Reel informado ainda';
      hostReelLink.textContent = '';
    }

    const pending = pauseRequests.filter((r) => r.status === 'pending');
    pendingPauseBadge.textContent = `${pending.length} pendente${pending.length === 1 ? '' : 's'}`;
    if (pending.length === 0) {
      pauseRequestsList.innerHTML = '<div class="stat-sub">Nenhuma solicitação aguardando aprovação.</div>';
    } else {
      pauseRequestsList.innerHTML = pending.map((r) => `
        <div class="pause-request-item">
          <div class="row" style="justify-content:space-between;">
            <div>
              <strong>${window.ReelsWeb.escapeHtml(r.viewerName)}</strong>
              <span class="pill warn" style="margin-left:6px;">${window.ReelsWeb.formatDuration(r.durationSeconds)}</span>
            </div>
            <span class="log-time">${r.time}</span>
          </div>
          <div class="pause-reason"><strong>Justificativa:</strong> ${window.ReelsWeb.escapeHtml(r.reason)}</div>
          <div class="row">
            <button class="btn btn-ok btn-sm" onclick="decideWebPause('${r.id}', true)">✓ Aprovar e Pausar</button>
            <button class="btn btn-danger btn-sm" onclick="decideWebPause('${r.id}', false)">✕ Recusar</button>
          </div>
        </div>
      `).join('');
    }

    hostLogsList.innerHTML = logs.length
      ? logs.map((l) => `<div class="log-item"><span>${window.ReelsWeb.escapeHtml(l.msg)}</span><span class="log-time">${l.t}</span></div>`).join('')
      : '<div class="stat-sub">Sem eventos ainda.</div>';
  }

  window.decideWebPause = (id, approve) => {
    const req = pauseRequests.find((r) => r.id === id);
    if (!req) return;
    req.status = approve ? 'approved' : 'rejected';
    if (approve) {
      startPause(req.durationSeconds, req.viewerName);
    } else {
      addLog(`Solicitação de pausa de ${req.viewerName} recusada.`);
      broadcastViewers();
      renderHostUI();
    }
  };

  function handleIncoming(conn, data) {
    if (!data || !data.type) return;
    const viewerId = String(data.viewerId || conn.peer).slice(0, 20);
    const viewerName = String(data.name || 'Espectador').trim().slice(0, 28);

    connections.set(conn.peer, { conn, viewerId, name: viewerName });

    if (data.type === 'hello' || data.type === 'ping') {
      broadcastViewers();
      renderHostUI();
    } else if (data.type === 'skip_vote') {
      if (skipVotes.has(viewerId)) skipVotes.delete(viewerId);
      else skipVotes.add(viewerId);

      const count = getActiveViewers().size;
      if (skipVotes.size >= getThreshold(count)) {
        triggerSkip(viewerName);
      } else {
        broadcastViewers();
        renderHostUI();
      }
    } else if (data.type === 'pro_max') {
      const ok = triggerProMax(viewerName, false);
      if (!ok) {
        conn.send({ type: 'toast', message: 'PRO MAX em recarga! Aguarde alguns segundos.' });
      }
    } else if (data.type === 'pause_request') {
      const reason = String(data.reason || '').trim().slice(0, 280);
      const durationSeconds = Math.max(10, Math.min(3600, parseInt(data.durationSeconds, 10) || 60));
      if (!reason) return;
      for (const old of pauseRequests) {
        if (old.viewerId === viewerId && old.status === 'pending') old.status = 'cancelled';
      }
      pauseRequests.unshift({
        id: Math.random().toString(36).slice(2, 10),
        viewerId,
        viewerName,
        reason,
        durationSeconds,
        status: 'pending',
        time: new Date().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })
      });
      window.ReelsAudio.playHostChime();
      addLog(`⏸ Nova solicitação de pausa de ${viewerName} (${window.ReelsWeb.formatDuration(durationSeconds)}).`);
      showToast(`Nova solicitação de pausa de ${viewerName}!`);
      broadcastViewers();
      renderHostUI();
    }
  }

  function startHostPeer(rawRoom) {
    room = window.ReelsWeb.normalizeRoom(rawRoom) || window.ReelsWeb.randomRoom();
    hostRoomInput.value = room;
    localStorage.setItem('reels_web_host_room', room);
    updateShareLinks();

    if (channel) channel.close();
    channel = new BroadcastChannel(`reels_live_web_${room}`);

    if (peer) {
      try { peer.destroy(); } catch {}
    }
    connections.clear();
    skipVotes.clear();

    peerStatusPill.className = 'pill warn';
    peerStatusPill.textContent = 'Conectando…';
    hostConnDot.classList.add('offline');

    peer = new Peer(window.ReelsWeb.PEER_PREFIX + room);

    peer.on('open', () => {
      peerStatusPill.className = 'pill ok';
      peerStatusPill.textContent = `Online • ${room}`;
      hostConnDot.classList.remove('offline');
      addLog(`Sala ${room} pronta para celular e PC!`);
      syncOverlay();
    });

    peer.on('connection', (conn) => {
      conn.on('data', (d) => handleIncoming(conn, d));
      conn.on('close', () => {
        const entry = connections.get(conn.peer);
        if (entry) skipVotes.delete(entry.viewerId);
        connections.delete(conn.peer);
        broadcastViewers();
        renderHostUI();
      });
    });

    peer.on('error', (err) => {
      peerStatusPill.className = 'pill danger';
      peerStatusPill.textContent = err.type === 'unavailable-id' ? 'Código em uso' : 'Erro de rede';
      hostConnDot.classList.add('offline');
      if (err.type === 'unavailable-id') {
        showToast('Esse código de sala já está em uso. Tente outro.');
      }
    });
  }

  armAudioBtn.addEventListener('click', () => {
    window.ReelsAudio.unlockAudio();
    window.ReelsAudio.playHostChime();
    armAudioBtn.className = 'btn btn-ok btn-sm';
    armAudioBtn.textContent = '🔊 Áudio Ativo';
  });

  applyRoomBtn.addEventListener('click', () => startHostPeer(hostRoomInput.value));
  copyShareBtn.addEventListener('click', async () => {
    try {
      await navigator.clipboard.writeText(shareUrlInput.value);
      showToast('Link copiado! Envie para os amigos.');
    } catch {
      shareUrlInput.select();
      document.execCommand('copy');
      showToast('Link copiado!');
    }
  });

  openOverlayBtn.addEventListener('click', () => {
    window.open(`./overlay.html?room=${encodeURIComponent(room)}`, '_blank');
  });

  reelForm.addEventListener('submit', (e) => {
    e.preventDefault();
    const parsed = window.ReelsWeb.parseReelUrl(reelInput.value);
    if (!parsed) {
      showToast('Cole um link válido de Instagram Reel.');
      return;
    }
    const changed = !currentReel || currentReel.code !== parsed.code;
    currentReel = parsed;
    if (changed) skipVotes.clear();
    reelInput.value = '';
    addLog(`Novo Reel: ${parsed.code}` + (parsed.author ? ` (@${parsed.author})` : ''));
    syncOverlay();
    broadcastViewers();
    renderHostUI();
  });

  pasteReelBtn.addEventListener('click', async () => {
    try {
      const txt = await navigator.clipboard.readText();
      reelInput.value = txt;
      reelForm.dispatchEvent(new Event('submit'));
    } catch {
      showToast('Permita acesso à área de transferência ou cole manualmente.');
    }
  });

  hostForceSkipBtn.addEventListener('click', () => triggerSkip('HOST'));
  testProMaxBtn.addEventListener('click', () => triggerProMax('HOST (Teste)', true));
  testPauseBtn.addEventListener('click', () => startPause(90, 'HOST (Teste)'));

  stopProMaxBtn.addEventListener('click', () => {
    proMaxActive = false;
    window.ReelsAudio.stopSiren();
    syncOverlay();
    broadcastViewers();
    renderHostUI();
  });
  closeInlineProMax.addEventListener('click', () => stopProMaxBtn.click());

  extendPauseBtn.addEventListener('click', () => {
    pauseEndsAt += 30000;
    syncOverlay();
    broadcastViewers();
  });
  stopPauseBtn.addEventListener('click', stopPause);
  closeInlinePause.addEventListener('click', stopPause);

  showInlineAlerts.addEventListener('change', syncOverlay);
  showCountdownToggle.addEventListener('change', syncOverlay);

  setInterval(() => {
    const now = Date.now();
    let changed = false;
    if (proMaxActive && now >= proMaxEndsAt) {
      proMaxActive = false;
      window.ReelsAudio.stopSiren();
      changed = true;
    }
    if (pauseActive && now >= pauseEndsAt) {
      pauseActive = false;
      addLog('▶ Tempo de pausa encerrado!');
      changed = true;
    }
    if (pauseActive) {
      const rem = (pauseEndsAt - now) / 1000;
      const clock = window.ReelsWeb.formatClock(rem);
      pauseCountdownPill.textContent = clock;
      hostStatusSub.textContent = `Restam ${clock} • Let's Twist Again`;
    }
    if (changed) {
      syncOverlay();
      broadcastViewers();
      renderHostUI();
    }
  }, 500);

  startHostPeer(room);
})();
