(() => {
  const el = (id) => document.getElementById(id);

  let viewerId = localStorage.getItem('reels_live_anon_id');
  if (window.REELS_HOST_MODE) {
    // Host's own web page (…/reels-live-app/host): identical controls and live
    // state, but this id is never counted as a spectator by the host offscreen.
    viewerId = '__overlay_display__';
  } else if (!viewerId) {
    viewerId = (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(16).slice(2)).slice(0, 14);
    localStorage.setItem('reels_live_anon_id', viewerId);
  }

  const statusDot = el('statusDot');
  const statusTitle = el('statusTitle');
  const statusSub = el('statusSub');
  const reelStage = el('reelStage');
  const reelEmbed = el('reelEmbed');
  const reelIframe = el('reelIframe');
  const reelStars = el('reelStars');
  const pauseNote = el('pauseNote');
  const dock = el('dock');
  const skipBtn = el('skipBtn');
  const skipSub = el('skipSub');
  const pmBtn = el('pmBtn');
  const pmSub = el('pmSub');
  const pauseBtn = el('pauseBtn');
  const reelBtn = el('reelBtn');
  const pausePop = el('pausePop');
  const pauseReason = el('pauseReason');
  const sendPauseBtn = el('sendPauseBtn');
  const cancelPauseBtn = el('cancelPauseBtn');
  const reactBtn = el('reactBtn');
  const reactPop = el('reactPop');
  const cancelReactBtn = el('cancelReactBtn');
  const toastEl = el('toast');

  let peer = null;
  let conn = null;
  let selectedSec = 60;
  let lastState = null;
  let lastSkipSeq = 0;

  function showToast(msg) {
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => toastEl.classList.remove('show'), 2600);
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

  function send(payload) {
    if (conn && conn.open) {
      conn.send({ ...payload, viewerId, client: 'web', platform: navigator.platform || '', browser: browserTag() });
      return true;
    }
    return false;
  }

  function embedUrlFor(reel) {
    try {
      const u = new URL(reel?.url || '');
      if (!/(^|\.)instagram\.com$/i.test(u.hostname)) return '';
      const m = u.pathname.match(/^\/(p|reel|reels|tv)\/([A-Za-z0-9_-]+)\/?$/i);
      if (!m) return '';
      const rawKind = m[1].toLowerCase();
      const kind = rawKind === 'p' || rawKind === 'tv' ? rawKind : 'reel';
      return `https://www.instagram.com/${kind}/${m[2]}/embed/`;
    } catch {
      return '';
    }
  }

  function hideReelEmbed() {
    reelStage.classList.remove('show');
    if (reelIframe.dataset.src) {
      reelIframe.dataset.src = '';
      reelIframe.src = 'about:blank';
    }
  }

  function showReelEmbed(reel) {
    const url = embedUrlFor(reel);
    if (!url) {
      hideReelEmbed();
      return;
    }
    if (reelIframe.dataset.src !== url) {
      reelIframe.dataset.src = url;
      reelIframe.src = url;
    }
    reelStage.classList.add('show');
  }

  const starButtons = Array.from(reelStars.querySelectorAll('.star-btn'));

  function paintStars(score) {
    const n = Math.max(0, Math.min(5, parseInt(score, 10) || 0));
    starButtons.forEach((btn) => {
      btn.classList.toggle('lit', parseInt(btn.dataset.score, 10) <= n);
    });
  }

  function previewStars(score) {
    const n = Math.max(0, Math.min(5, parseInt(score, 10) || 0));
    starButtons.forEach((btn) => {
      btn.classList.toggle('preview', parseInt(btn.dataset.score, 10) <= n);
    });
  }

  starButtons.forEach((btn) => {
    const score = parseInt(btn.dataset.score, 10) || 0;
    btn.addEventListener('mouseenter', () => previewStars(score));
    btn.addEventListener('mouseleave', () => previewStars(0));
    btn.addEventListener('click', () => {
      if (!send({ type: 'rate_reel', score })) showToast('Sem conexão com o host.');
    });
  });

  function render(state) {
    lastState = state;
    const streaming = !!state?.isStreaming;
    paintStars(streaming ? state?.myRating : 0);

    statusDot.classList.toggle('live', streaming);
    dock.classList.toggle('active', streaming);

    if (!streaming) {
      pausePop.classList.remove('open');
      reactPop.classList.remove('open');
      statusTitle.textContent = 'Aguardando o host…';
      statusSub.innerHTML = 'Os botões aparecerão aqui assim que o host clicar em <strong>Começar Reels</strong>.';
      hideReelEmbed();
      pauseNote.style.display = 'none';
      return;
    }

    const viewers = state.viewerCount || 0;
    statusTitle.textContent = 'Reels ao vivo';
    statusSub.textContent = viewers === 1 ? '1 assistindo • botões ativos' : `${viewers} assistindo • botões ativos`;

    if (state.currentReel?.url) {
      showReelEmbed(state.currentReel);
      reelBtn.href = state.currentReel.url;
      reelBtn.style.display = 'flex';
    } else {
      hideReelEmbed();
      reelBtn.style.display = 'none';
    }

    const votes = state.skipVotes || 0;
    const th = Math.max(1, state.skipThreshold || 1);
    skipSub.textContent = `${votes}/${th} votos`;
    skipBtn.classList.toggle('voted', !!state.mySkipVote);

    if (state.lastSkipSeq && state.lastSkipSeq > lastSkipSeq) {
      if (lastSkipSeq > 0) showToast('⏭ Pulando para o próximo Reel!');
      lastSkipSeq = state.lastSkipSeq;
    }

    const cd = state.proMaxCooldownRemaining || 0;
    pmSub.textContent = state.proMaxActive ? 'Ativo!' : (cd > 0 ? `Recarrega em ${cd}s` : '');
    pmSub.style.display = pmSub.textContent ? '' : 'none';

    if (state.pauseActive && state.pauseEndsAt) {
      pauseNote.style.display = 'inline-block';
      updateTimer();
    } else {
      pauseNote.style.display = 'none';
    }

    if (state.myPauseStatus === 'approved' && render._lastPauseStatus === 'pending') {
      showToast('✅ Pausa aprovada pelo host!');
    } else if (state.myPauseStatus === 'rejected' && render._lastPauseStatus === 'pending') {
      showToast('✕ Pedido de pausa recusado.');
    }
    render._lastPauseStatus = state.myPauseStatus;
  }

  function updateTimer() {
    if (!lastState?.pauseActive || !lastState.pauseEndsAt) return;
    const rem = (lastState.pauseEndsAt - Date.now()) / 1000;
    pauseNote.textContent = `⏸ PAUSA NOS REELS — ${window.ReelsWeb.formatClock(rem)}`;
  }

  function connect() {
    if (conn && conn.open) return;
    if (!peer || peer.destroyed) {
      peer = new Peer();
      peer.on('open', openConn);
      peer.on('error', () => setTimeout(connect, 3500));
      peer.on('disconnected', () => setTimeout(connect, 3500));
      return;
    }
    if (peer.open) openConn();
  }

  function openConn() {
    if (!peer || !peer.open) return;
    try { if (conn) conn.close(); } catch {}
    conn = peer.connect(window.ReelsWeb.HOST_PEER_ID, { reliable: true });
    conn.on('open', () => send({ type: 'hello' }));
    conn.on('data', (d) => {
      if (d?.type === 'state' && d.payload) render(d.payload);
      else if (d?.type === 'toast' && d.message) showToast(d.message);
    });
    conn.on('close', () => {
      render({ isStreaming: false });
      setTimeout(connect, 3000);
    });
    conn.on('error', () => {
      render({ isStreaming: false });
      setTimeout(connect, 3500);
    });
  }

  skipBtn.addEventListener('click', () => send({ type: 'skip_vote' }));
  pmBtn.addEventListener('click', () => {
    if (send({ type: 'pro_max' })) showToast('🚨 PRO MAX acionado!');
  });
  pauseBtn.addEventListener('click', () => pausePop.classList.toggle('open'));

  document.querySelectorAll('.chip').forEach((c) => {
    c.addEventListener('click', () => {
      document.querySelectorAll('.chip').forEach((x) => x.classList.remove('active'));
      c.classList.add('active');
      selectedSec = parseInt(c.dataset.s, 10) || 60;
    });
  });

  cancelPauseBtn.addEventListener('click', () => pausePop.classList.remove('open'));
  pausePop.addEventListener('click', (e) => {
    if (e.target === pausePop) pausePop.classList.remove('open');
  });
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') {
      pausePop.classList.remove('open');
      reactPop.classList.remove('open');
    }
  });

  reactBtn.addEventListener('click', () => reactPop.classList.toggle('open'));
  cancelReactBtn.addEventListener('click', () => reactPop.classList.remove('open'));
  reactPop.addEventListener('click', (e) => {
    if (e.target === reactPop) reactPop.classList.remove('open');
  });
  document.querySelectorAll('.react-opt').forEach((btn) => {
    btn.addEventListener('click', () => {
      const reaction = btn.dataset.reaction || '';
      if (!reaction) return;
      if (!send({ type: 'reaction', reaction })) {
        showToast('Sem conexão com o host.');
        return;
      }
      reactPop.classList.remove('open');
      showToast('📢 Reação enviada!');
    });
  });

  sendPauseBtn.addEventListener('click', () => {
    const reason = pauseReason.value.trim();
    if (send({ type: 'pause_request', reason, durationSeconds: selectedSec })) {
      pauseReason.value = '';
      pausePop.classList.remove('open');
      showToast('Pedido enviado só ao host!');
    }
  });

  window.addEventListener('pagehide', () => {
    try {
      if (conn && conn.open) send({ type: 'bye' });
      if (conn) conn.close();
      if (peer) peer.destroy();
    } catch {}
  });
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden) {
      if (conn && conn.open) send({ type: 'ping' });
      else connect();
    }
  });

  connect();
  setInterval(() => {
    if (conn && conn.open) send({ type: 'ping' });
    else connect();
  }, 4000);
  setInterval(updateTimer, 500);
})();
