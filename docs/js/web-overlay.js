(() => {
  const el = (id) => document.getElementById(id);
  const audioGate = el('overlayAudioGate');
  const proMaxLayer = el('proMaxLayer');
  const proMaxBy = el('proMaxBy');
  const pauseLayer = el('pauseLayer');
  const ytPlayerFrame = el('ytPlayerFrame');
  const pauseCountdownPill = el('pauseCountdownPill');

  const params = new URLSearchParams(location.search);
  const room = window.ReelsWeb.normalizeRoom(params.get('room') || localStorage.getItem('reels_web_host_room') || '');
  if (params.get('obs') === '1') audioGate.classList.add('hidden');

  audioGate.addEventListener('click', () => {
    window.ReelsAudio.unlockAudio();
    audioGate.classList.add('hidden');
  });

  let lastProMaxSeq = 0;
  let lastPauseActive = false;
  let state = null;

  function applyState(payload) {
    if (!payload) return;
    state = payload;

    if (payload.proMaxActive) {
      proMaxLayer.classList.add('active');
      proMaxBy.textContent = `Acionado por ${payload.proMaxBy || 'espectador'}!`;
      if (payload.proMaxSeq > lastProMaxSeq) {
        lastProMaxSeq = payload.proMaxSeq;
        window.ReelsWeb.mountTenorEmbeds(['ovGifAlarm', 'ovGifAlert']);
        window.ReelsAudio.playAtomicSiren(10);
      }
    } else {
      proMaxLayer.classList.remove('active');
      if (lastProMaxSeq > 0) window.ReelsAudio.stopSiren();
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

  if (room) {
    try {
      const saved = localStorage.getItem(`reels_web_overlay_${room}`);
      if (saved) applyState(JSON.parse(saved));
    } catch {}
    const channel = new BroadcastChannel(`reels_live_web_${room}`);
    channel.onmessage = (ev) => applyState(ev.data);
  }

  setInterval(() => {
    if (!state?.pauseActive || !state.pauseEndsAt) return;
    pauseCountdownPill.textContent = window.ReelsWeb.formatClock((state.pauseEndsAt - Date.now()) / 1000);
  }, 500);
})();
