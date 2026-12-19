(() => {
  const el = (id) => document.getElementById(id);

  const hostConnDot = el('hostConnDot');
  const armAudioBtn = el('armAudioBtn');
  const extBadge = el('extBadge');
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
  const reelSourcePill = el('reelSourcePill');
  const hostReelTitle = el('hostReelTitle');
  const hostReelLink = el('hostReelLink');
  const hostReelCaption = el('hostReelCaption');
  const manualReelForm = el('manualReelForm');
  const manualReelInput = el('manualReelInput');
  const testProMaxBtn = el('testProMaxBtn');
  const testPauseOverlayBtn = el('testPauseOverlayBtn');
  const testPauseWindowsBtn = el('testPauseWindowsBtn');
  const lanUrlsBox = el('lanUrlsBox');
  const pendingPauseBadge = el('pendingPauseBadge');
  const pauseRequestsList = el('pauseRequestsList');
  const hostLogsList = el('hostLogsList');
  const toastEl = el('toast');

  const setProMaxCooldown = el('setProMaxCooldown');
  const setProMaxDuration = el('setProMaxDuration');
  const setShowCountdown = el('setShowCountdown');
  const setShowReason = el('setShowReason');
  const setIdleHud = el('setIdleHud');
  const saveSettingsBtn = el('saveSettingsBtn');

  let knownPendingIds = new Set();
  let initialLoaded = false;
  let lastState = null;

  function showToast(msg) {
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => toastEl.classList.remove('show'), 3000);
  }

  function escapeHtml(str) {
    return String(str || '')
      .replaceAll('&', '&amp;')
      .replaceAll('<', '&lt;')
      .replaceAll('>', '&gt;')
      .replaceAll('"', '&quot;')
      .replaceAll("'", '&#39;');
  }

  function formatDuration(sec) {
    const s = Math.max(0, Math.floor(sec));
    const m = Math.floor(s / 60);
    const r = s % 60;
    if (m === 0) return `${r}s`;
    return r === 0 ? `${m} min` : `${m}m ${r}s`;
  }

  function formatClock(sec) {
    const s = Math.max(0, Math.floor(sec));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  }

  function formatTime(iso) {
    try {
      return new Date(iso).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
    } catch {
      return '';
    }
  }

  armAudioBtn.addEventListener('click', () => {
    window.ReelsAudio.unlockAudio();
    window.ReelsAudio.playHostChime();
    armAudioBtn.className = 'btn btn-ok btn-sm';
    armAudioBtn.textContent = '🔊 Áudio Ativo';
    showToast('Áudio de notificações do host ativado!');
  });

  function render(state) {
    lastState = state;

    if (state.extensionConnected) {
      extBadge.className = 'pill ok';
      extBadge.textContent = 'Extensão conectada';
    } else {
      extBadge.className = 'pill warn';
      extBadge.textContent = 'Extensão offline';
    }

    hostViewerCount.textContent = String(state.viewerCount ?? 0);
    hostViewerNames.textContent = (state.viewers && state.viewers.length)
      ? state.viewers.map((v) => v.name).join(', ')
      : 'Nenhum espectador conectado';

    const votes = state.skipVotes ?? 0;
    const threshold = Math.max(1, state.skipThreshold ?? 1);
    hostSkipStat.textContent = `${votes} / ${threshold}`;
    hostSkipBar.style.width = `${Math.min(100, (votes / threshold) * 100)}%`;
    hostSkipVoters.textContent = (state.skipVoters && state.skipVoters.length)
      ? `Votaram: ${state.skipVoters.join(', ')}`
      : 'Sem votos no Reel atual';

    // Status card
    if (state.proMax?.active) {
      liveModeBadge.className = 'pill danger';
      liveModeBadge.textContent = 'PRO MAX!';
      hostStatusText.textContent = '🚨 Sirene Atômica!';
      hostStatusSub.textContent = `Acionado por ${state.proMax.triggeredBy}`;
      stopProMaxBtn.style.display = 'inline-flex';
      extendPauseBtn.style.display = 'none';
      stopPauseBtn.style.display = 'none';
    } else if (state.pause?.active) {
      liveModeBadge.className = 'pill warn';
      liveModeBadge.textContent = 'PAUSADO';
      hostStatusText.textContent = '⏸ PAUSA NOS REELS!!!';
      updatePauseClock();
      stopProMaxBtn.style.display = 'none';
      extendPauseBtn.style.display = 'inline-flex';
      stopPauseBtn.style.display = 'inline-flex';
    } else {
      liveModeBadge.className = 'pill ok';
      liveModeBadge.textContent = 'Normal';
      hostStatusText.textContent = 'Reels rolando';
      hostStatusSub.textContent = 'Overlay pronto para alertas e pausa';
      stopProMaxBtn.style.display = 'none';
      extendPauseBtn.style.display = 'none';
      stopPauseBtn.style.display = 'none';
    }

    // Current Reel
    if (state.currentReel) {
      const r = state.currentReel;
      reelSourcePill.textContent = r.source === 'extension' ? 'Extensão IG' : 'Manual';
      hostReelTitle.textContent = r.author ? `@${r.author} — ${r.code}` : `Reel ${r.code}`;
      hostReelLink.href = r.url;
      hostReelLink.textContent = r.url;
      if (r.caption) {
        hostReelCaption.textContent = r.caption;
        hostReelCaption.style.display = 'block';
      } else {
        hostReelCaption.style.display = 'none';
      }
    } else {
      hostReelTitle.textContent = 'Nenhum Reel detectado ainda';
      hostReelLink.textContent = '';
      hostReelCaption.style.display = 'none';
    }

    // LAN URLs
    const urls = [`http://localhost:5150/`, ...(state.lanUrls || [])];
    lanUrlsBox.innerHTML = urls
      .map((u) => `<div><a href="${escapeHtml(u)}" target="_blank">${escapeHtml(u)}</a></div>`)
      .join('');

    // Pending Pause Requests (HOST ONLY)
    const pending = state.pendingPauseRequests || [];
    pendingPauseBadge.textContent = `${pending.length} pendente${pending.length === 1 ? '' : 's'}`;

    const newIds = new Set(pending.map((p) => p.id));
    if (initialLoaded) {
      for (const p of pending) {
        if (!knownPendingIds.has(p.id)) {
          window.ReelsAudio.playHostChime();
          showToast(`⏸ Nova solicitação de pausa de ${p.viewerName}!`);
        }
      }
    }
    knownPendingIds = newIds;

    if (pending.length === 0) {
      pauseRequestsList.innerHTML = '<div class="stat-sub">Nenhuma solicitação de pausa aguardando aprovação.</div>';
    } else {
      pauseRequestsList.innerHTML = pending.map((req) => `
        <div class="pause-request-item">
          <div class="row" style="justify-content:space-between;">
            <div>
              <strong>${escapeHtml(req.viewerName)}</strong>
              <span class="pill warn" style="margin-left:6px;">${formatDuration(req.durationSeconds)}</span>
            </div>
            <span class="log-time">${formatTime(req.createdAt)}</span>
          </div>
          <div class="pause-reason"><strong>Justificativa:</strong> ${escapeHtml(req.reason)}</div>
          <div class="row">
            <button class="btn btn-ok btn-sm" onclick="decidePause('${req.id}', true, 'overlay')">✓ Aprovar (Overlay)</button>
            <button class="btn btn-pause btn-sm" onclick="decidePause('${req.id}', true, 'windows')">🪟 Aprovar (YT + Paint reais)</button>
            <button class="btn btn-sm" onclick="decidePause('${req.id}', true, 'both')">⚡ Ambos</button>
            <button class="btn btn-danger btn-sm" onclick="decidePause('${req.id}', false, 'overlay')">✕ Recusar</button>
          </div>
        </div>
      `).join('');
    }

    // Settings (only populate on first load so user edits aren't overwritten)
    if (!initialLoaded && state.settings) {
      setProMaxCooldown.value = state.settings.proMaxCooldownSeconds;
      setProMaxDuration.value = state.settings.proMaxDurationSeconds;
      setShowCountdown.checked = !!state.settings.showPauseCountdownOnOverlay;
      setShowReason.checked = !!state.settings.showPauseReasonOnOverlay;
      setIdleHud.checked = !!state.settings.overlayShowHudWhenIdle;
    }

    // Logs
    const logs = state.logs || [];
    hostLogsList.innerHTML = logs.length
      ? logs.map((l) => `<div class="log-item"><span>${escapeHtml(l.message)}</span><span class="log-time">${formatTime(l.timestamp)}</span></div>`).join('')
      : '<div class="stat-sub">Sem eventos ainda.</div>';

    initialLoaded = true;
  }

  function updatePauseClock() {
    if (!lastState?.pause?.active || !lastState.pause.endsAt) return;
    const rem = (new Date(lastState.pause.endsAt).getTime() - Date.now()) / 1000;
    const by = lastState.pause.requestedBy ? ` (${lastState.pause.requestedBy})` : '';
    hostStatusSub.textContent = `Restam ${formatClock(rem)}${by} • Tocando Let's Twist Again`;
  }

  window.decidePause = async (id, approve, mode) => {
    try {
      const res = await fetch(`/api/host/pause-requests/${encodeURIComponent(id)}/decide`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ approve, mode })
      });
      const data = await res.json();
      if (!res.ok) {
        showToast(data.error || 'Erro ao responder solicitação.');
        return;
      }
      if (approve) {
        showToast(mode === 'windows' ? 'Abrindo YouTube + Paint reais!' : '⏸ PAUSA NOS REELS iniciada!');
      } else {
        showToast('Solicitação recusada.');
      }
    } catch {
      showToast('Erro de conexão.');
    }
  };

  manualReelForm.addEventListener('submit', async (e) => {
    e.preventDefault();
    const url = manualReelInput.value.trim();
    if (!url) return;
    try {
      const res = await fetch('/api/host/reel', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ url, source: 'manual' })
      });
      const data = await res.json();
      if (!res.ok) {
        showToast(data.error || 'Link inválido.');
        return;
      }
      manualReelInput.value = '';
      showToast(`Reel atualizado: ${data.reel.code}`);
    } catch {
      showToast('Erro ao definir Reel.');
    }
  });

  hostForceSkipBtn.addEventListener('click', async () => {
    await fetch('/api/host/skip', { method: 'POST' });
    showToast('⏭ Comando SKIP enviado!');
  });

  testProMaxBtn.addEventListener('click', async () => {
    await fetch('/api/host/pro-max', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name: 'HOST (Teste)' })
    });
    showToast('🚨 PRO MAX disparado no overlay!');
  });

  stopProMaxBtn.addEventListener('click', async () => {
    await fetch('/api/host/pro-max/stop', { method: 'POST' });
  });

  testPauseOverlayBtn.addEventListener('click', async () => {
    await fetch('/api/host/pause/start', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ durationSeconds: 90, mode: 'overlay', reason: 'Teste do Host' })
    });
    showToast('⏸ Pausa iniciada no overlay!');
  });

  testPauseWindowsBtn.addEventListener('click', async () => {
    await fetch('/api/host/pause/start', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ durationSeconds: 90, mode: 'windows', reason: 'Teste do Host' })
    });
    showToast('🪟 Tentando abrir YouTube + MS Paint reais lado a lado!');
  });

  extendPauseBtn.addEventListener('click', async () => {
    await fetch('/api/host/pause/extend?seconds=30', { method: 'POST' });
    showToast('+30s adicionados à pausa!');
  });

  stopPauseBtn.addEventListener('click', async () => {
    await fetch('/api/host/pause/stop', { method: 'POST' });
  });

  saveSettingsBtn.addEventListener('click', async () => {
    await fetch('/api/host/settings', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        proMaxCooldownSeconds: parseInt(setProMaxCooldown.value, 10) || 0,
        proMaxDurationSeconds: parseInt(setProMaxDuration.value, 10) || 10,
        showPauseCountdownOnOverlay: setShowCountdown.checked,
        showPauseReasonOnOverlay: setShowReason.checked,
        overlayShowHudWhenIdle: setIdleHud.checked
      })
    });
    showToast('Configurações salvas!');
  });

  function connectSSE() {
    const es = new EventSource('/api/events/host');
    es.onopen = () => hostConnDot.classList.remove('offline');
    es.onmessage = (ev) => {
      try {
        render(JSON.parse(ev.data));
      } catch {}
    };
    es.onerror = () => hostConnDot.classList.add('offline');
  }

  connectSSE();
  setInterval(updatePauseClock, 500);
})();
