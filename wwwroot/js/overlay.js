(() => {
  const el = (id) => document.getElementById(id);

  const audioGate = el('overlayAudioGate');
  const idleHud = el('overlayIdleHud');
  const hudReelCode = el('hudReelCode');
  const hudSkipLine = el('hudSkipLine');

  const proMaxLayer = el('proMaxLayer');
  const proMaxBy = el('proMaxBy');
  const gifAlarmImg = el('gifAlarmImg');
  const gifAlarmFallback = el('gifAlarmFallback');
  const gifAlertImg = el('gifAlertImg');
  const gifAlertFallback = el('gifAlertFallback');

  const pauseLayer = el('pauseLayer');
  const ytPlayerFrame = el('ytPlayerFrame');
  const pauseCanvasText = el('pauseCanvasText');
  const pauseCountdownPill = el('pauseCountdownPill');
  const pauseReasonPill = el('pauseReasonPill');

  const params = new URLSearchParams(window.location.search);
  if (params.get('obs') === '1') {
    audioGate.classList.add('hidden');
  }

  // Image error fallback (if Tenor is unreachable offline)
  gifAlarmImg.addEventListener('error', () => {
    gifAlarmImg.style.display = 'none';
    gifAlarmFallback.style.display = 'block';
  });
  gifAlertImg.addEventListener('error', () => {
    gifAlertImg.style.display = 'none';
    gifAlertFallback.style.display = 'block';
  });

  audioGate.addEventListener('click', () => {
    window.ReelsAudio.unlockAudio();
    audioGate.classList.add('hidden');
  });

  let lastProMaxSeq = 0;
  let lastPauseActive = false;
  let lastSkipSeq = 0;
  let currentState = null;

  function formatClock(sec) {
    const s = Math.max(0, Math.floor(sec));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  }

  function startYouTubePlayer(videoId) {
    const safeId = encodeURIComponent(videoId || 'q1X43lcU7Ck');
    ytPlayerFrame.innerHTML = `<iframe
      src="https://www.youtube.com/embed/${safeId}?autoplay=1&rel=0&modestbranding=1&loop=1&playlist=${safeId}"
      title="Let's twist again - Chubby Checker"
      allow="autoplay; encrypted-media; picture-in-picture; fullscreen"
      allowfullscreen></iframe>`;
  }

  function stopYouTubePlayer() {
    ytPlayerFrame.innerHTML = '';
  }

  function reloadGifsIfHidden() {
    if (gifAlarmImg.style.display === 'none') {
      gifAlarmImg.style.display = '';
      gifAlarmFallback.style.display = 'none';
      gifAlarmImg.src = `/api/tenor-gif/gem-alarm?t=${Date.now()}`;
    }
    if (gifAlertImg.style.display === 'none') {
      gifAlertImg.style.display = '';
      gifAlertFallback.style.display = 'none';
      gifAlertImg.src = `/api/tenor-gif/gem-alert?t=${Date.now()}`;
    }
  }

  function render(state) {
    currentState = state;

    // Idle HUD
    const showHud = !!state.settings?.overlayShowHudWhenIdle && !state.pause?.active && !state.proMax?.active;
    idleHud.classList.toggle('visible', showHud);
    hudReelCode.textContent = state.currentReel
      ? (state.currentReel.author ? `@${state.currentReel.author} • ${state.currentReel.code}` : state.currentReel.code)
      : 'Aguardando Reel…';
    hudSkipLine.textContent = `Skip: ${state.skipVotes ?? 0} / ${state.skipThreshold ?? 1} votos`;

    if (state.lastSkipEvent && state.lastSkipEvent.sequence > lastSkipSeq) {
      if (lastSkipSeq > 0) window.ReelsAudio.playSkipSound();
      lastSkipSeq = state.lastSkipEvent.sequence;
    }

    // PRO MAX layer
    const pm = state.proMax || {};
    if (pm.active) {
      proMaxLayer.classList.add('active');
      proMaxBy.textContent = `Acionado por ${pm.triggeredBy || 'espectador'}!`;
      if (pm.sequence > lastProMaxSeq) {
        lastProMaxSeq = pm.sequence;
        reloadGifsIfHidden();
        const dur = state.settings?.proMaxDurationSeconds || 10;
        window.ReelsAudio.playAtomicSiren(dur);
      }
    } else {
      proMaxLayer.classList.remove('active');
      if (lastProMaxSeq > 0) {
        window.ReelsAudio.stopSiren();
      }
    }

    // PAUSA NOS REELS layer
    const pause = state.pause || {};
    pauseCanvasText.textContent = state.pauseText || 'PAUSA NOS REELS!!!';
    const shouldShowOverlayPause = !!pause.active && pause.mode !== 'windows';

    if (shouldShowOverlayPause) {
      pauseLayer.classList.add('active');
      if (!lastPauseActive) {
        startYouTubePlayer(state.pauseVideoId);
      }

      pauseCountdownPill.classList.toggle('visible', !!state.settings?.showPauseCountdownOnOverlay);

      if (state.settings?.showPauseReasonOnOverlay && pause.reason) {
        pauseReasonPill.textContent = `Motivo: ${pause.reason}`;
        pauseReasonPill.classList.add('visible');
      } else {
        pauseReasonPill.classList.remove('visible');
      }

      lastPauseActive = true;
      updateCountdown();
    } else {
      pauseLayer.classList.remove('active');
      pauseCountdownPill.classList.remove('visible');
      pauseReasonPill.classList.remove('visible');
      if (lastPauseActive) {
        stopYouTubePlayer();
      }
      lastPauseActive = false;
    }
  }

  function updateCountdown() {
    if (!currentState?.pause?.active || !currentState.pause.endsAt) return;
    const rem = (new Date(currentState.pause.endsAt).getTime() - Date.now()) / 1000;
    pauseCountdownPill.textContent = formatClock(rem);
  }

  function connectSSE() {
    const es = new EventSource('/api/events/overlay');
    es.onmessage = (ev) => {
      try {
        render(JSON.parse(ev.data));
      } catch {}
    };
  }

  connectSSE();
  setInterval(updateCountdown, 500);
})();
