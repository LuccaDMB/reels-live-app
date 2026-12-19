(() => {
  let audioCtx = null;
  let activeNodes = [];
  let stopTimer = null;

  function ensureContext() {
    if (!audioCtx) {
      const Ctx = window.AudioContext || window.webkitAudioContext;
      if (!Ctx) return null;
      audioCtx = new Ctx();
    }
    if (audioCtx.state === 'suspended') {
      audioCtx.resume().catch(() => {});
    }
    return audioCtx;
  }

  function stopSiren() {
    if (stopTimer) {
      clearTimeout(stopTimer);
      stopTimer = null;
    }
    const ctx = audioCtx;
    const now = ctx ? ctx.currentTime : 0;
    for (const item of activeNodes) {
      try {
        if (item.gain && ctx) {
          item.gain.gain.cancelScheduledValues(now);
          item.gain.gain.setTargetAtTime(0.0001, now, 0.06);
        }
        if (item.osc && ctx) item.osc.stop(now + 0.25);
      } catch {}
    }
    activeNodes = [];
  }

  function playAtomicSiren(durationSeconds = 10) {
    stopSiren();
    const ctx = ensureContext();
    if (!ctx) return false;
    const now = ctx.currentTime;
    const total = Math.max(2, durationSeconds);

    const masterGain = ctx.createGain();
    masterGain.gain.setValueAtTime(0.0001, now);
    masterGain.gain.linearRampToValueAtTime(0.35, now + 0.3);
    masterGain.gain.setValueAtTime(0.35, now + total - 0.6);
    masterGain.gain.exponentialRampToValueAtTime(0.0001, now + total);

    const filter = ctx.createBiquadFilter();
    filter.type = 'lowpass';
    filter.frequency.setValueAtTime(1600, now);
    filter.Q.setValueAtTime(4.5, now);

    const osc1 = ctx.createOscillator();
    osc1.type = 'sawtooth';
    osc1.frequency.setValueAtTime(340, now);

    const osc2 = ctx.createOscillator();
    osc2.type = 'triangle';
    osc2.frequency.setValueAtTime(685, now);

    const cycle = 2.6;
    const loops = Math.ceil(total / cycle) + 1;
    for (let i = 0; i < loops; i++) {
      const t = now + i * cycle;
      osc1.frequency.exponentialRampToValueAtTime(920, t + 1.05);
      osc1.frequency.setValueAtTime(920, t + 1.3);
      osc1.frequency.exponentialRampToValueAtTime(320, t + cycle);
      osc2.frequency.exponentialRampToValueAtTime(1380, t + 1.05);
      osc2.frequency.setValueAtTime(1380, t + 1.3);
      osc2.frequency.exponentialRampToValueAtTime(510, t + cycle);
      filter.frequency.exponentialRampToValueAtTime(3100, t + 1.05);
      filter.frequency.exponentialRampToValueAtTime(1250, t + cycle);
    }

    const lfo = ctx.createOscillator();
    const lfoGain = ctx.createGain();
    lfo.type = 'sine';
    lfo.frequency.setValueAtTime(6.0, now);
    lfoGain.gain.setValueAtTime(0.06, now);
    lfo.connect(lfoGain);
    lfoGain.connect(masterGain.gain);

    osc1.connect(filter);
    osc2.connect(filter);
    filter.connect(masterGain);
    masterGain.connect(ctx.destination);

    osc1.start(now);
    osc2.start(now);
    lfo.start(now);
    osc1.stop(now + total + 0.1);
    osc2.stop(now + total + 0.1);
    lfo.stop(now + total + 0.1);

    activeNodes = [
      { osc: osc1, gain: masterGain },
      { osc: osc2, gain: masterGain },
      { osc: lfo, gain: lfoGain }
    ];
    stopTimer = setTimeout(() => { activeNodes = []; }, (total + 0.3) * 1000);
    return true;
  }

  function playHostChime() {
    const ctx = ensureContext();
    if (!ctx) return;
    const now = ctx.currentTime;
    [660, 880].forEach((freq, i) => {
      const osc = ctx.createOscillator();
      const gain = ctx.createGain();
      osc.type = 'sine';
      osc.frequency.setValueAtTime(freq, now + i * 0.12);
      gain.gain.setValueAtTime(0.0001, now + i * 0.12);
      gain.gain.linearRampToValueAtTime(0.16, now + i * 0.12 + 0.02);
      gain.gain.exponentialRampToValueAtTime(0.0001, now + i * 0.12 + 0.25);
      osc.connect(gain);
      gain.connect(ctx.destination);
      osc.start(now + i * 0.12);
      osc.stop(now + i * 0.12 + 0.28);
    });
  }

  window.ReelsAudio = { playAtomicSiren, stopSiren, playHostChime };
})();
