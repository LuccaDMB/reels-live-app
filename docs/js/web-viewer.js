(() => {
  const el = (id) => document.getElementById(id);
  const viewerIdKey = 'reels_web_viewer_id';
  const viewerNameKey = 'reels_web_viewer_name';

  let viewerId = localStorage.getItem(viewerIdKey);
  if (!viewerId) {
    viewerId = (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(16).slice(2)).slice(0, 14);
    localStorage.setItem(viewerIdKey, viewerId);
  }
  let viewerName = localStorage.getItem(viewerNameKey) || '';

  const connDot = el('connDot');
  const connStatusText = el('connStatusText');
  const viewerCountPill = el('viewerCountPill');
  const roomCodeInput = el('roomCodeInput');
  const joinRoomBtn = el('joinRoomBtn');
  const viewerNameInput = el('viewerNameInput');
  const saveNameBtn = el('saveNameBtn');
  const reelStatusPill = el('reelStatusPill');
  const reelMeta = el('reelMeta');
  const reelLinkWrap = el('reelLinkWrap');
  const reelLink = el('reelLink');
  const skipCountLabel = el('skipCountLabel');
  const skipProgressFill = el('skipProgressFill');
  const skipVoteBtn = el('skipVoteBtn');
  const proMaxStatusPill = el('proMaxStatusPill');
  const proMaxBtn = el('proMaxBtn');
  const pauseRequestForm = el('pauseRequestForm');
  const pauseReasonInput = el('pauseReasonInput');
  const pauseDurationInput = el('pauseDurationInput');
  const pauseSubmitBtn = el('pauseSubmitBtn');
  const myPauseStatus = el('myPauseStatus');
  const pauseActiveBanner = el('pauseActiveBanner');
  const viewerPauseTimer = el('viewerPauseTimer');
  const toastEl = el('toast');

  viewerNameInput.value = viewerName;

  let peer = null;
  let hostConn = null;
  let lastState = null;
  let currentRoom = '';
  let lastSkipSeq = 0;

  function showToast(msg) {
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => toastEl.classList.remove('show'), 2800);
  }

  function setConnectedUI(connected, text) {
    connDot.classList.toggle('offline', !connected);
    connStatusText.textContent = text;
    skipVoteBtn.disabled = !connected;
    proMaxBtn.disabled = !connected;
    pauseSubmitBtn.disabled = !connected;
    if (!connected) {
      proMaxStatusPill.className = 'pill danger';
      proMaxStatusPill.textContent = 'Offline';
    }
  }

  function sendToHost(msg) {
    if (hostConn && hostConn.open) {
      hostConn.send({ ...msg, viewerId, name: viewerName || `Viewer-${viewerId.slice(0, 4).toUpperCase()}` });
      return true;
    }
    return false;
  }

  function renderState(state) {
    lastState = state;
    const count = state.viewerCount ?? 0;
    viewerCountPill.textContent = count === 1 ? '1 assistindo' : `${count} assistindo`;

    if (state.currentReel) {
      reelStatusPill.className = 'pill ok';
      reelStatusPill.textContent = 'No ar';
      reelMeta.textContent = state.currentReel.author
        ? `Criador: @${state.currentReel.author} • Código: ${state.currentReel.code}`
        : `Reel atual • Código: ${state.currentReel.code}`;
      reelLink.href = state.currentReel.url;
      reelLink.textContent = state.currentReel.url;
      reelLinkWrap.style.display = 'block';
    } else {
      reelStatusPill.className = 'pill';
      reelStatusPill.textContent = 'Aguardando';
      reelMeta.textContent = 'O host ainda não informou o link do Reel atual.';
      reelLinkWrap.style.display = 'none';
    }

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

    if (state.lastSkipSeq && state.lastSkipSeq > lastSkipSeq) {
      if (lastSkipSeq > 0) showToast('⏭ Metade votou! Skipando o Reel!');
      lastSkipSeq = state.lastSkipSeq;
    }

    const cd = state.proMaxCooldownRemaining ?? 0;
    if (state.proMaxActive) {
      proMaxBtn.disabled = true;
      proMaxStatusPill.className = 'pill warn';
      proMaxStatusPill.textContent = 'TOCANDO!';
    } else if (cd > 0) {
      proMaxBtn.disabled = true;
      proMaxStatusPill.className = 'pill warn';
      proMaxStatusPill.textContent = `Recarga: ${cd}s`;
    } else {
      proMaxBtn.disabled = !(hostConn && hostConn.open);
      proMaxStatusPill.className = 'pill danger';
      proMaxStatusPill.textContent = 'Pronto';
    }

    if (state.pauseActive && state.pauseEndsAt) {
      pauseActiveBanner.style.display = 'block';
      updateTimer();
    } else {
      pauseActiveBanner.style.display = 'none';
    }

    if (state.myPauseStatus) {
      myPauseStatus.style.display = 'block';
      const map = {
        pending: ['pill warn', '⏳ Solicitação aguardando o host…'],
        approved: ['pill ok', '✅ Pausa aprovada pelo host!'],
        rejected: ['pill danger', '✕ Solicitação recusada pelo host.']
      };
      const [cls, txt] = map[state.myPauseStatus] || ['pill', state.myPauseStatus];
      myPauseStatus.innerHTML = `<span class="${cls}">${txt}</span>`;
    }
  }

  function updateTimer() {
    if (!lastState?.pauseActive || !lastState.pauseEndsAt) return;
    const rem = (lastState.pauseEndsAt - Date.now()) / 1000;
    viewerPauseTimer.textContent = window.ReelsWeb.formatClock(rem);
  }

  function connectToRoom(rawRoom) {
    const room = window.ReelsWeb.normalizeRoom(rawRoom);
    if (!room) {
      showToast('Digite um código de sala válido.');
      return;
    }
    currentRoom = room;
    roomCodeInput.value = room;

    // Update URL cleanly without reloading
    const url = new URL(location.href);
    url.searchParams.set('room', room);
    history.replaceState({}, '', url.toString());

    if (hostConn) {
      try { hostConn.close(); } catch {}
      hostConn = null;
    }
    if (peer) {
      try { peer.destroy(); } catch {}
      peer = null;
    }

    setConnectedUI(false, `Conectando à sala ${room}…`);
    peer = new Peer();

    peer.on('open', () => {
      const targetId = window.ReelsWeb.PEER_PREFIX + room;
      hostConn = peer.connect(targetId, { reliable: true });

      hostConn.on('open', () => {
        setConnectedUI(true, `Conectado à sala ${room}!`);
        sendToHost({ type: 'hello' });
      });

      hostConn.on('data', (data) => {
        if (data?.type === 'state') {
          renderState(data.payload);
        } else if (data?.type === 'toast') {
          showToast(data.message);
        }
      });

      hostConn.on('close', () => {
        setConnectedUI(false, `Desconectado da sala ${room}. O host pode ter fechado a página.`);
      });

      hostConn.on('error', () => {
        setConnectedUI(false, `Erro ao conectar à sala ${room}. Verifique o código.`);
      });
    });

    peer.on('error', (err) => {
      setConnectedUI(false, `Sala ${room} indisponível (${err.type || 'erro'}).`);
    });
  }

  joinRoomBtn.addEventListener('click', () => connectToRoom(roomCodeInput.value));
  roomCodeInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') connectToRoom(roomCodeInput.value);
  });

  saveNameBtn.addEventListener('click', () => {
    viewerName = viewerNameInput.value.trim().slice(0, 28);
    localStorage.setItem(viewerNameKey, viewerName);
    sendToHost({ type: 'hello' });
    showToast('Nome salvo!');
  });

  skipVoteBtn.addEventListener('click', () => {
    if (!sendToHost({ type: 'skip_vote' })) showToast('Conecte-se à sala primeiro.');
  });

  proMaxBtn.addEventListener('click', () => {
    if (!sendToHost({ type: 'pro_max' })) showToast('Conecte-se à sala primeiro.');
  });

  document.querySelectorAll('.preset-btn').forEach((btn) => {
    btn.addEventListener('click', () => {
      document.querySelectorAll('.preset-btn').forEach((b) => b.classList.remove('active'));
      btn.classList.add('active');
      pauseDurationInput.value = btn.dataset.sec;
    });
  });

  pauseRequestForm.addEventListener('submit', (e) => {
    e.preventDefault();
    const reason = pauseReasonInput.value.trim();
    const durationSeconds = parseInt(pauseDurationInput.value, 10) || 60;
    if (!reason) {
      showToast('Escreva a razão da pausa.');
      return;
    }
    if (sendToHost({ type: 'pause_request', reason, durationSeconds })) {
      pauseReasonInput.value = '';
      showToast('Solicitação enviada apenas para o host!');
    } else {
      showToast('Conecte-se à sala primeiro.');
    }
  });

  // Auto-join from URL ?room=XXXX
  const params = new URLSearchParams(location.search);
  const urlRoom = params.get('room');
  if (urlRoom) {
    connectToRoom(urlRoom);
  }

  setInterval(updateTimer, 500);
  setInterval(() => {
    if (hostConn && hostConn.open) sendToHost({ type: 'ping' });
  }, 6000);
})();
