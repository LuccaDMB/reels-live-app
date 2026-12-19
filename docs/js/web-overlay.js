(() => {
  const el = (id) => document.getElementById(id);
  const audioGate = el('overlayAudioGate');
  const proMaxLayer = el('proMaxLayer');
  const proMaxBy = el('proMaxBy');
  const pauseLayer = el('pauseLayer');
  const ytPlayerFrame = el('ytPlayerFrame');
  const pauseCountdownPill = el('pauseCountdownPill');

  const params = new URLSearchParams(location.search);
  if (params.get('obs') === '1') audioGate.classList.add('hidden');

  audioGate.addEventListener('click', () => {
    window.ReelsAudio.unlockAudio();
    audioGate.classList.add('hidden');
  });

  let lastProMaxActive = false;
  let lastPauseActive = false;
  let state = null;
  let peer = null;
  let conn = null;

  function applyState(payload) {
    if (!payload) return;
    state = payload;

    if (payload.proMaxActive) {
      proMaxLayer.classList.add('active');
      proMaxBy.textContent = 'GEM ALARM — PRO MAX!';
      if (!lastProMaxActive) {
        window.ReelsWeb.mountDirectGifs(['ovGifAlarm', 'ovGifAlert']);
        window.ReelsAudio.playAtomicSiren(10);
      }
      lastProMaxActive = true;
    } else {
      proMaxLayer.classList.remove('active');
      if (lastProMaxActive) window.ReelsAudio.stopSiren();
      lastProMaxActive = false;
    }

    if (payload.pauseActive) {
      pauseLayer.classList.add('active');
      pauseCountdownPill.classList.toggle('visible', payload.showCountdown !== false);
      if (!lastPauseActive) {
        const vid = payload.videoId || window.ReelsWeb.PAUSE_VIDEO_ID;
        ytPlayerFrame.innerHTML = `<iframe src="https://www.youtube.com/embed/${vid}?autoplay=1&rel=0&loop=1&playlist=${vid}" allow="autoplay; encrypted-media; picture-in-picture; fullscreen" allowfullscreen></iframe>`;
      }
      lastPauseActive = true;
    } else {
      pauseLayer.classList.remove('active');
      pauseCountdownPill.classList.remove('visible');
      if (lastPauseActive) ytPlayerFrame.innerHTML = '';
      lastPauseActive = false;
    }
  }

  // Connect silently to the Host extension PeerJS channel
  function connect() {
    if (conn && conn.open) return;
    if (!peer || peer.destroyed) {
      peer = new Peer();
      peer.on('open', openConn);
      peer.on('error', () => setTimeout(connect, 3500));
      return;
    }
    if (peer.open) openConn();
  }

  function openConn() {
    conn = peer.connect(window.ReelsWeb.HOST_PEER_ID, { reliable: true });
    conn.on('open', () => conn.send({ type: 'hello', viewerId: '__overlay_display__' }));
    conn.on('data', (d) => {
      if (d?.type === 'state' && d.payload) applyState(d.payload);
    });
    conn.on('close', () => setTimeout(connect, 3000));
  }

  connect();
  setInterval(() => {
    if (!state?.pauseActive || !state.pauseEndsAt) return;
    pauseCountdownPill.textContent = window.ReelsWeb.formatClock((state.pauseEndsAt - Date.now()) / 1000);
  }, 500);
})();
