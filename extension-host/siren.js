(() => {
  const ALARM_SRC = 'assets/promax-alarm.m4a';

  let audioCtx = null;
  let activeNodes = [];
  let alarmEl = null;
  let fadeTimeout = null;
  let fadeInterval = null;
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
    if (fadeTimeout) {
      clearTimeout(fadeTimeout);
      fadeTimeout = null;
    }
    if (fadeInterval) {
      clearInterval(fadeInterval);
      fadeInterval = null;
    }
    if (alarmEl) {
      try {
        alarmEl.pause();
        alarmEl.currentTime = 0;
        alarmEl.volume = 1;
      } catch {}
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

  // PRO MAX alarm: "Nuclear Alarm Siren" (bundled audio so the offscreen
  // document can play it immediately, with no YouTube autoplay blocking).
  // `volume` is 0-1 (from proMax.volumePct in reactions.json, default 1).
  function playAtomicSiren(durationSeconds = 10, volume = 1) {
    stopSiren();
    const total = Math.max(2, durationSeconds);
    const volNum = Number(volume);
    const baseVolume = Number.isFinite(volNum) ? Math.max(0, Math.min(1, volNum)) : 1;

    try {
      if (!alarmEl) {
        const src = chrome.runtime?.getURL ? chrome.runtime.getURL(ALARM_SRC) : ALARM_SRC;
        alarmEl = new Audio(src);
        alarmEl.preload = 'auto';
      }
      alarmEl.currentTime = 0;
      alarmEl.volume = baseVolume;
      const playPromise = alarmEl.play();
      if (playPromise && typeof playPromise.catch === 'function') {
        playPromise.catch(() => {
          try {
            if (alarmEl) {
              alarmEl.pause();
              alarmEl.currentTime = 0;
            }
          } catch {}
          playSynthSiren(total, baseVolume);
        });
      }

      fadeTimeout = setTimeout(() => {
        fadeTimeout = null;
        let step = 0;
        const steps = 14;
        fadeInterval = setInterval(() => {
          step++;
          if (alarmEl) alarmEl.volume = Math.max(0, baseVolume * (1 - step / steps));
          if (step >= steps) {
            clearInterval(fadeInterval);
            fadeInterval = null;
          }
        }, 50);
      }, Math.max(0, total * 1000 - 1400));

      stopTimer = setTimeout(() => {
        stopTimer = null;
        try {
          if (alarmEl) {
            alarmEl.pause();
            alarmEl.currentTime = 0;
            alarmEl.volume = 1;
          }
        } catch {}
      }, total * 1000);
      return true;
    } catch {
      playSynthSiren(total, baseVolume);
      return true;
    }
  }

  // Fallback synthesized air-raid siren if the bundled audio cannot play.
  function playSynthSiren(durationSeconds = 10, volume = 1) {
    stopSiren();
    const ctx = ensureContext();
    if (!ctx) return false;
    const now = ctx.currentTime;
    const total = Math.max(2, durationSeconds);
    const volNum = Number(volume);
    const baseVolume = Number.isFinite(volNum) ? Math.max(0, Math.min(1, volNum)) : 1;
    const peak = 0.35 * baseVolume;

    const masterGain = ctx.createGain();
    masterGain.gain.setValueAtTime(0.0001, now);
    masterGain.gain.linearRampToValueAtTime(peak, now + 0.3);
    masterGain.gain.setValueAtTime(peak, now + total - 0.6);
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

  // REELS DO GUSTAVO sound: dedicated channel, independent from the PRO MAX
  // alarm and from the reaction audios, playing the bundled audio from the
  // YouTube Short MBomkzK4amI on loop while the layer is active (the offscreen
  // expiry / close stops it at 10s).
  let gustavoEl = null;

  function stopGustavoSound() {
    if (!gustavoEl) return;
    const el = gustavoEl;
    gustavoEl = null;
    try {
      el.onended = null;
      el.onerror = null;
      el.pause();
      el.currentTime = 0;
      el.volume = 1;
    } catch {}
  }

  function playGustavoSound(src, volume = 1) {
    stopGustavoSound();
    if (!src) return false;
    try {
      const el = new Audio(src);
      gustavoEl = el;
      el.preload = 'auto';
      el.loop = true;
      const volNum = Number(volume);
      el.volume = Number.isFinite(volNum) ? Math.max(0, Math.min(1, volNum)) : 1;
      const clear = () => {
        if (gustavoEl === el) {
          el.onended = null;
          el.onerror = null;
          gustavoEl = null;
        }
      };
      el.onended = clear;
      el.onerror = clear;
      const p = el.play();
      if (p && typeof p.catch === 'function') p.catch(clear);
      return true;
    } catch {
      gustavoEl = null;
      return false;
    }
  }

  // Reaction sound (e.g. arthur esvael.mp3): plays inside the offscreen document so
  // the host page's security policy / autoplay rules can never block the audio.
  // Optional maxMs cuts the sound short (reaction 1 lasts only 5s).
  let reactionEl = null;
  let reactionStopTimer = null;

  function stopReactionAudio() {
    if (reactionStopTimer) { clearTimeout(reactionStopTimer); reactionStopTimer = null; }
    if (!reactionEl) return;
    try {
      reactionEl.onended = null;
      reactionEl.onerror = null;
      reactionEl.pause();
      reactionEl.currentTime = 0;
    } catch {}
    reactionEl = null;
  }

  function playReactionAudio(src, onEnded, maxMs, volume) {
    stopReactionAudio();
    let finished = false;
    const finish = () => {
      if (finished) return;
      finished = true;
      if (reactionStopTimer) { clearTimeout(reactionStopTimer); reactionStopTimer = null; }
      const el = reactionEl;
      reactionEl = null;
      if (el) {
        try {
          el.onended = null;
          el.onerror = null;
          el.pause();
        } catch {}
      }
      try { if (typeof onEnded === 'function') onEnded(); } catch {}
    };
    try {
      const el = new Audio(src);
      reactionEl = el;
      el.preload = 'auto';
      // MP3 volume (0-1): 100% -> 1, 0% -> muted MP3; default 1 when absent.
      const vol = Number(volume);
      el.volume = Number.isFinite(vol) ? Math.max(0, Math.min(1, vol)) : 1;
      el.onended = finish;
      el.onerror = finish;
      if (maxMs > 0) reactionStopTimer = setTimeout(finish, maxMs);
      const p = el.play();
      if (p && typeof p.catch === 'function') p.catch(finish);
    } catch {
      finish();
    }
  }

  window.ReelsAudio = { playAtomicSiren, stopSiren, playGustavoSound, stopGustavoSound, playHostChime, playReactionAudio, stopReactionAudio };
})();
