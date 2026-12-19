(() => {
  const viewerIdKey = 'reels_live_viewer_id';
  const viewerNameKey = 'reels_live_viewer_name';

  let viewerId = localStorage.getItem(viewerIdKey);
  if (!viewerId) {
    viewerId = (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(16).slice(2)).slice(0, 16);
    localStorage.setItem(viewerIdKey, viewerId);
  }
  let viewerName = localStorage.getItem(viewerNameKey) || '';

  const el = (id) => document.getElementById(id);
  const nameInput = el('viewerNameInput');
  const saveNameBtn = el('saveNameBtn');
  const connDot = el('connDot');
  const viewerCountPill = el('viewerCountPill');
  const extStatusPill = el('extStatusPill');
  const reelMeta = el('reelMeta');
  const reelLinkWrap = el('reelLinkWrap');
  const reelLink = el('reelLink');
  const reelCaption = el('reelCaption');
  const skipCountLabel = el('skipCountLabel');
  const skipProgressFill = el('skipProgressFill');
  const skipVoteBtn = el('skipVoteBtn');
  const proMaxBtn = el('proMaxBtn');
  const proMaxStatusPill = el('proMaxStatusPill');
  const pauseRequestForm = el('pauseRequestForm');
  const pauseReasonInput = el('pauseReasonInput');
  const pauseDurationInput = el('pauseDurationInput');
  const myPauseStatus = el('myPauseStatus');
  const pauseActiveBanner = el('pauseActiveBanner');
  const viewerPauseTimer = el('viewerPauseTimer');
  const toastEl = el('toast');

  nameInput.value = viewerName;
  let lastState = null;
  let lastSkipSeq = 0;

  function showToast(msg) {
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => toastEl.classList.remove('show'), 2800);
  }

  function formatSec(sec) {
    const s = Math.max(0, Math.floor(sec));
    const m = Math.floor(s / 60);
    const r = s % 60;
    return `${String(m).padStart(2, '0')}:${String(r).padStart(2, '0')}`;
  }

  async function sendHeartbeat() {
    try {
      const res = await fetch('/api/heartbeat', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ viewerId, name: viewerName })
      });
      if (res.ok) render(await res.json());
    } catch {}
  }

  function render(state) {
    lastState = state;
    const count = state.viewerCount ?? 0;
    viewerCountPill.textContent = count === 1 ? '1 assistindo' : `${count} assistindo`;

    if (state.extensionConnected) {
      extStatusPill.className = 'pill ok';
      extStatusPill.textContent = 'Detectando Instagram';
    } else {
      extStatusPill.className = 'pill warn';
      extStatusPill.textContent = 'Extensão offline';
    }

    if (state.currentReel) {
      const r = state.currentReel;
      reelMeta.textContent = r.author ? `Criador: @${r.author} • Código: ${r.code}` : `Reel detectado • Código: ${r.code}`;
      reelLink.href = r.url;
      reelLink.textContent = r.url;
      reelLinkWrap.style.display = 'block';
      if (r.caption) {
        reelCaption.textContent = r.caption;
        reelCaption.style.display = 'block';
      } else {
        reelCaption.style.display = 'none';
      }
    } else {
      reelMeta.textContent = 'Aguardando o host abrir um Reel do Instagram…';
      reelLinkWrap.style.display = 'none';
      reelCaption.style.display = 'none';
    }

    // Skip vote section
    const votes = state.skipVotes ?? 0;
    const threshold = Math.max(1, state.skipThreshold ?? 1);
    skipCountLabel.textContent = `${votes} / ${threshold} votos`;
    skipProgressFill.style.width = `${Math.min(100, (votes / threshold) * 100)}%`;

    if (state.mySkipVote) {
      skipVoteBtn.classList.add('voted');
      skipVoteBtn.textContent = '✓ Voto registrado (clique para cancelar)';
    } else {
      skipVoteBtn.classList.remove('voted');
      skipVoteBtn.textContent = '⏭ Votar para Skipar Reels';
    }

    if (state.lastSkipEvent && state.lastSkipEvent.sequence > lastSkipSeq) {
      if (lastSkipSeq > 0) showToast('⏭ Metade votou! Pulando para o próximo Reel…');
      lastSkipSeq = state.lastSkipEvent.sequence;
    }

    // PRO MAX status
    const pm = state.proMax || {};
    const cd = pm.cooldownRemainingSeconds ?? 0;
    if (pm.active) {
      proMaxBtn.disabled = true;
      proMaxStatusPill.className = 'pill warn';
      proMaxStatusPill.textContent = 'TOCANDO AGORA!';
    } else if (cd > 0) {
      proMaxBtn.disabled = true;
      proMaxStatusPill.className = 'pill warn';
      proMaxStatusPill.textContent = `Recarga: ${cd}s`;
    } else {
      proMaxBtn.disabled = false;
      proMaxStatusPill.className = 'pill danger';
      proMaxStatusPill.textContent = 'Pronto';
    }

    // Active pause banner
    if (state.pause?.active && state.pause.endsAt) {
      pauseActiveBanner.style.display = 'block';
      updateTimers();
    } else {
      pauseActiveBanner.style.display = 'none';
    }

    // Viewer's own pause request status
    if (state.myPauseRequest) {
      const req = state.myPauseRequest;
      myPauseStatus.style.display = 'block';
      const labelMap = {
        pending: ['pill warn', '⏳ Aguardando o host responder sua solicitação…'],
        approved: ['pill ok', '✅ Pausa aprovada pelo host!'],
        rejected: ['pill danger', '✕ Solicitação recusada pelo host.'],
        cancelled: ['pill', 'Solicitação substituída por uma mais recente.']
      };
      const [cls, txt] = labelMap[req.status] || ['pill', req.status];
      myPauseStatus.innerHTML = `<span class="${cls}">${txt}</span>`;
    } else {
      myPauseStatus.style.display = 'none';
    }
  }

  function updateTimers() {
    if (!lastState?.pause?.active || !lastState.pause.endsAt) return;
    const rem = (new Date(lastState.pause.endsAt).getTime() - Date.now()) / 1000;
    viewerPauseTimer.textContent = formatSec(rem);
  }

  saveNameBtn.addEventListener('click', () => {
    viewerName = nameInput.value.trim().slice(0, 28);
    localStorage.setItem(viewerNameKey, viewerName);
    sendHeartbeat();
    showToast('Nome atualizado!');
  });

  skipVoteBtn.addEventListener('click', async () => {
    try {
      const res = await fetch('/api/skip-vote', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ viewerId, name: viewerName })
      });
      const data = await res.json();
      if (data.state) render(data.state);
      if (data.skipped) showToast('⏭ Meta atingida! Pulando o Reel!');
    } catch {
      showToast('Erro ao registrar voto.');
    }
  });

  proMaxBtn.addEventListener('click', async () => {
    try {
      const res = await fetch('/api/pro-max', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ viewerId, name: viewerName })
      });
      const data = await res.json();
      if (!res.ok) {
        showToast(data.error || 'Aguarde para acionar novamente.');
        return;
      }
      if (data.state) render(data.state);
      showToast('🚨 PRO MAX acionado na tela do host!');
    } catch {
      showToast('Erro ao acionar PRO MAX.');
    }
  });

  document.querySelectorAll('.preset-btn').forEach((btn) => {
    btn.addEventListener('click', () => {
      document.querySelectorAll('.preset-btn').forEach((b) => b.classList.remove('active'));
      btn.classList.add('active');
      pauseDurationInput.value = btn.dataset.sec;
    });
  });

  pauseRequestForm.addEventListener('submit', async (e) => {
    e.preventDefault();
    const reason = pauseReasonInput.value.trim();
    const durationSeconds = parseInt(pauseDurationInput.value, 10) || 60;
    if (!reason) {
      showToast('Escreva a justificativa para a pausa.');
      return;
    }

    try {
      const res = await fetch('/api/pause-request', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ viewerId, name: viewerName, reason, durationSeconds })
      });
      const data = await res.json();
      if (!res.ok) {
        showToast(data.error || 'Erro ao enviar solicitação.');
        return;
      }
      pauseReasonInput.value = '';
      showToast('Solicitação enviada apenas para o host!');
      sendHeartbeat();
    } catch {
      showToast('Falha de conexão.');
    }
  });

  function connectSSE() {
    const es = new EventSource(`/api/events/viewer?viewerId=${encodeURIComponent(viewerId)}`);
    es.onopen = () => connDot.classList.remove('offline');
    es.onmessage = (ev) => {
      try {
        render(JSON.parse(ev.data));
      } catch {}
    };
    es.onerror = () => {
      connDot.classList.add('offline');
    };
  }

  sendHeartbeat();
  connectSSE();
  setInterval(sendHeartbeat, 5000);
  setInterval(updateTimers, 500);

  window.addEventListener('beforeunload', () => {
    try {
      navigator.sendBeacon('/api/leave', new Blob([JSON.stringify({ viewerId, name: viewerName })], { type: 'application/json' }));
    } catch {}
  });
})();
