(() => {
  const el = (id) => document.getElementById(id);

  let viewerId = localStorage.getItem('reels_live_anon_id');
  if (!viewerId) {
    viewerId = (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(16).slice(2)).slice(0, 14);
    localStorage.setItem('reels_live_anon_id', viewerId);
  }

  const statusDot = el('statusDot');
  const statusTitle = el('statusTitle');
  const statusSub = el('statusSub');
  const reelPill = el('reelPill');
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
  const toastEl = el('toast');

  let relay = null;
  let selectedSec = 60;
  let lastState = null;
  let lastSkipSeq = 0;
  let lastStateAt = 0;

  function showToast(msg) {
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => toastEl.classList.remove('show'), 2600);
  }

  function send(payload) {
    if (relay && relay.isConnected()) {
      relay.publish({ ...payload, kind: 'action', from: viewerId }).catch(() => {});
      return true;
    }
    return false;
  }

  function personalize(data) {
    const st = { ...data };
    st.mySkipVote = Array.isArray(data.skipVoterIds) ? data.skipVoterIds.includes(viewerId) : false;
    st.myPauseStatus = data.pauseStatuses ? (data.pauseStatuses[viewerId] || null) : null;
    delete st.kind;
    delete st.id;
    delete st.skipVoterIds;
    delete st.pauseStatuses;
    return st;
  }

  function render(state) {
    lastState = state;
    const streaming = !!state?.isStreaming;

    statusDot.classList.toggle('live', streaming);
    dock.classList.toggle('active', streaming);

    if (!streaming) {
      pausePop.classList.remove('open');
      statusTitle.textContent = 'Aguardando o host…';
      statusSub.innerHTML = 'Os botões aparecerão aqui assim que o host clicar em <strong>Começar Reels</strong>.';
      reelPill.style.display = 'none';
      pauseNote.style.display = 'none';
      return;
    }

    const viewers = state.viewerCount || 0;
    statusTitle.textContent = 'Reels ao vivo';
    statusSub.textContent = viewers === 1 ? '1 assistindo • botões ativos' : `${viewers} assistindo • botões ativos`;

    if (state.currentReel?.url) {
      reelPill.href = state.currentReel.url;
      reelPill.textContent = state.currentReel.author
        ? `@${state.currentReel.author} — ${state.currentReel.code}`
        : state.currentReel.url;
      reelPill.style.display = 'inline-block';
      reelBtn.href = state.currentReel.url;
      reelBtn.style.display = 'flex';
    } else {
      reelPill.style.display = 'none';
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
    pmSub.textContent = state.proMaxActive ? 'Ativo!' : (cd > 0 ? `Recarrega em ${cd}s` : 'Sirene + GIFs');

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
    if (relay || !window.ReelsRelay) return;
    const { TOPICS, createRelay } = window.ReelsRelay;
    relay = createRelay({
      subscribeTopic: TOPICS.state,
      publishTopic: TOPICS.inbox,
      // ntfy.sh blocks browser-origin posts from other sites, so the web page
      // publishes to the public ntfy mirrors (servers 1 and 2 in relay.js);
      // the host listens on all servers. Subscriptions work everywhere.
      publishIndexes: [1, 2],
      onMessage: (data) => {
        if (!data || typeof data !== 'object') return;
        if (data.kind === 'toast') {
          if (data.to === viewerId && data.message) showToast(data.message);
          return;
        }
        if (data.kind === 'state') {
          lastStateAt = Date.now();
          render(personalize(data));
        }
      },
      onStatus: (ok) => {
        if (ok) {
          send({ type: 'hello' });
        } else {
          lastStateAt = 0;
          render({ isStreaming: false });
        }
      }
    });
    relay.start();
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
    if (e.key === 'Escape') pausePop.classList.remove('open');
  });

  sendPauseBtn.addEventListener('click', () => {
    // Reason is optional.
    const reason = pauseReason.value.trim();
    if (send({ type: 'pause_request', reason, durationSeconds: selectedSec })) {
      pauseReason.value = '';
      pausePop.classList.remove('open');
      showToast('Pedido enviado só ao host!');
    }
  });

  connect();
  setInterval(() => {
    if (relay?.isConnected()) send({ type: 'ping' });
  }, 30000);
  setInterval(() => {
    if (lastStateAt && lastState?.isStreaming && Date.now() - lastStateAt > 100000) {
      lastStateAt = 0;
      render({ isStreaming: false });
    }
  }, 5000);
  setInterval(updateTimer, 500);
})();
