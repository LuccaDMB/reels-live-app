(() => {
  if (window.__reelsHostOverlayLoaded) return;
  window.__reelsHostOverlayLoaded = true;

  // Direct Tenor URLs are allowed by Instagram's CSP as a last-resort fallback.
  const GIF_FALLBACK = {
    alarm: 'https://media1.tenor.com/m/xXQrcrH2WyQAAAAC/gem-alarm-gem.gif',
    alert: 'https://media1.tenor.com/m/-KUiw10PmTgAAAAC/gem-alert.gif'
  };
  const PLACEHOLDER_GIF = 'data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==';

  let rootHost = null;
  let shadow = null;
  let lastPauseActive = false;
  let countdownTimer = null;
  let currentPauseEndsAt = 0;
  let pauseOpen = false;
  let selectedSec = 60;
  let latestState = null;
  let gifDataUrls = { alarm: '', alert: '' };
  let lastReqKey = '';
  let reelCopyTimer = null;
  let reelCopyNotice = '';

  function legacyCopy(text) {
    try {
      const ta = document.createElement('textarea');
      ta.value = text;
      ta.setAttribute('readonly', '');
      ta.style.cssText = 'position:fixed;left:-9999px;top:0;opacity:0;';
      (document.body || document.documentElement).appendChild(ta);
      ta.focus();
      ta.select();
      const ok = document.execCommand('copy');
      ta.remove();
      return ok;
    } catch {
      return false;
    }
  }

  function copyText(text, done) {
    if (navigator.clipboard?.writeText) {
      navigator.clipboard.writeText(text)
        .then(() => done(true))
        .catch(() => done(legacyCopy(text)));
    } else {
      done(legacyCopy(text));
    }
  }

  function showReelCopied(ok) {
    reelCopyNotice = ok ? 'COPIADO' : 'ERRO';
    const btn = shadow?.getElementById('hReel');
    const sub = shadow?.getElementById('hReelSub');
    if (!btn || !sub) return;
    btn.classList.toggle('copied', ok);
    sub.textContent = reelCopyNotice;
    btn.title = ok ? 'Link copiado!' : 'Não foi possível copiar o link';
    clearTimeout(reelCopyTimer);
    reelCopyTimer = setTimeout(() => {
      reelCopyNotice = '';
      const b = shadow?.getElementById('hReel');
      const s = shadow?.getElementById('hReelSub');
      if (b && s) {
        b.classList.remove('copied');
        s.textContent = 'REEL';
        b.title = 'Copiar link do Reel';
      }
    }, 1800);
  }

  function esc(s) {
    return String(s || '').replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
  }

  function fmtDur(sec) {
    const s = Math.max(0, Math.floor(sec));
    const m = Math.floor(s / 60);
    const r = s % 60;
    return m === 0 ? `${r}s` : (r === 0 ? `${m}m` : `${m}m${r}s`);
  }

  function formatClock(sec) {
    const s = Math.max(0, Math.floor(sec));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  }

  function ensureShadow() {
    if (rootHost && document.documentElement.contains(rootHost)) return;
    rootHost = document.createElement('div');
    rootHost.id = 'reels-live-host-overlay';
    rootHost.style.cssText = 'position:fixed;inset:0;z-index:2147483647;pointer-events:none;display:none;';
    shadow = rootHost.attachShadow({ mode: 'open' });
    shadow.innerHTML = `
      <style>
        * { box-sizing: border-box; font-family: "Segoe UI", system-ui, sans-serif; }

        /* Translucent small floating dock on the RIGHT side (same as viewers!) */
        .dock {
          position: fixed; right: 10px; top: 50%; transform: translateY(-50%);
          display: none; flex-direction: column; align-items: flex-end; gap: 7px;
          pointer-events: auto; z-index: 20;
        }
        .dock.active { display: flex; }
        .d-btn {
          position: relative;
          width: 44px; height: 44px; border-radius: 13px;
          border: 1px solid rgba(255,255,255,0.22);
          background: rgba(15, 18, 28, 0.44);
          backdrop-filter: blur(10px); -webkit-backdrop-filter: blur(10px);
          color: #fff; font-size: 18px; cursor: pointer;
          display: flex; flex-direction: column; align-items: center; justify-content: center;
          transition: background .16s ease, transform .1s ease, opacity .16s ease;
          opacity: 0.74; padding: 0; line-height: 1; text-decoration: none;
          box-shadow: 0 4px 16px rgba(0,0,0,0.25);
        }
        .d-btn:hover { opacity: 1; background: rgba(15, 18, 28, 0.85); transform: scale(1.06); }
        .d-btn:active { transform: scale(0.95); }
        .d-btn.skip.voted { background: rgba(16, 185, 129, 0.7); border-color: rgba(110,231,183,0.65); opacity: 0.96; }
        .d-btn.pmbtn:hover { background: rgba(220, 38, 38, 0.86); }
        .d-btn.pause:hover { background: rgba(234, 179, 8, 0.86); color: #111; }
        .d-btn.reel.copied { background: rgba(16, 185, 129, 0.78); border-color: rgba(110,231,183,0.7); opacity: 0.97; }
        .d-sub { font-size: 9px; font-weight: 800; margin-top: 2px; opacity: 0.92; }
        .badge {
          position: absolute; top: -4px; left: -4px; min-width: 16px; height: 16px;
          border-radius: 999px; background: #eab308; color: #111; font-size: 10px;
          font-weight: 900; display: none; align-items: center; justify-content: center;
          padding: 0 4px; box-shadow: 0 2px 6px rgba(0,0,0,0.45);
        }
        .badge.show { display: flex; }

        .panel {
          position: absolute; right: 54px; top: 50%; transform: translateY(-50%);
          width: 245px; max-height: 70vh; overflow-y: auto;
          padding: 11px; border-radius: 13px;
          background: rgba(14, 17, 26, 0.9);
          backdrop-filter: blur(14px); -webkit-backdrop-filter: blur(14px);
          border: 1px solid rgba(255,255,255,0.2);
          color: #f8fafc; box-shadow: 0 12px 32px rgba(0,0,0,0.5);
          display: none;
        }
        .panel.open { display: block; }
        .p-head { font-size: 11px; font-weight: 800; text-transform: uppercase; color: #fde047; margin-bottom: 7px; letter-spacing: .04em; }
        .chips { display: flex; gap: 4px; margin-bottom: 8px; }
        .chip {
          flex: 1; padding: 4px 0; border-radius: 7px; font-size: 10px; font-weight: 700;
          background: rgba(255,255,255,0.1); color: #e2e8f0; border: 1px solid rgba(255,255,255,0.14);
          cursor: pointer;
        }
        .chip.active { background: #facc15; color: #111; border-color: #facc15; }
        .p-go {
          width: 100%; border: 0; border-radius: 8px; padding: 7px;
          background: #facc15; color: #111; font-weight: 800; font-size: 12px; cursor: pointer;
          margin-bottom: 8px;
        }
        .req-box {
          background: rgba(250,204,21,0.12); border: 1px solid rgba(250,204,21,0.38);
          border-radius: 8px; padding: 7px; margin-top: 6px; font-size: 11px;
        }
        .req-reason { margin: 4px 0 6px; color: #fef9c3; line-height: 1.3; word-break: break-word; }
        .req-actions { display: flex; gap: 5px; }
        .req-ok { flex: 1; border: 0; border-radius: 6px; padding: 4px; background: #22c55e; color: #052e16; font-weight: 800; font-size: 10px; cursor: pointer; }
        .req-no { flex: 1; border: 0; border-radius: 6px; padding: 4px; background: #ef4444; color: #fff; font-weight: 800; font-size: 10px; cursor: pointer; }
        .muted { font-size: 11px; color: #94a3b8; }

        /* PRO MAX layer */
        .promax {
          position: fixed; inset: 0; display: none; flex-direction: column;
          align-items: center; justify-content: center; gap: 20px; padding: 24px;
          background: radial-gradient(circle, rgba(255,45,0,0.28), rgba(180,0,0,0.78));
          animation: flash 0.5s infinite alternate; pointer-events: auto; z-index: 40;
        }
        .promax.active { display: flex; }
        @keyframes flash {
          from { box-shadow: inset 0 0 110px rgba(255,0,0,0.95); }
          to { box-shadow: inset 0 0 110px rgba(255,220,0,0.95); }
        }
        .banner {
          background: #000; border: 5px solid #facc15; color: #ff2d20;
          padding: 12px 32px; border-radius: 16px; font-weight: 900;
          font-size: clamp(2rem, 5vw, 3.8rem); letter-spacing: .06em;
          text-shadow: 0 0 18px #facc15; animation: shake .15s infinite alternate;
        }
        @keyframes shake {
          from { transform: rotate(-1deg); }
          to { transform: rotate(1deg) scale(1.03); }
        }
        .gifs { display: flex; gap: 26px; flex-wrap: wrap; justify-content: center; }
        .gif-card {
          width: min(440px, 42vw); height: min(400px, 50vh);
          background: #111; border: 6px solid #fff; border-radius: 16px;
          overflow: hidden; box-shadow: 0 18px 46px rgba(0,0,0,.75);
        }
        .gif-card img { width: 100%; height: 100%; object-fit: contain; display: block; }
        .close-btn {
          position: fixed; top: 16px; right: 16px; z-index: 50;
          background: rgba(0,0,0,.78); color: #fff; border: 1px solid rgba(255,255,255,.32);
          border-radius: 10px; padding: 8px 14px; font-weight: 700; cursor: pointer;
        }

        /* PAUSA NOS REELS: Paint image on the RIGHT side (YouTube plays in a real tab) */
        .pause-layer {
          position: fixed; top: 0; right: 0; bottom: 0; width: 50vw; min-width: 480px;
          display: none; flex-direction: column; background: #202020;
          pointer-events: auto; z-index: 35; box-shadow: -10px 0 34px rgba(0,0,0,.6);
        }
        .pause-layer.active { display: flex; }
        #psClose { position: absolute; left: 14px; bottom: 16px; top: auto; right: auto; z-index: 50; }
        .paint { flex: 1; background: #202020; color: #f3f3f3; display: flex; flex-direction: column; min-height: 0; }
        .p-title { height: 34px; padding: 0 12px; background: #1c1c1c; display: flex; align-items: center; justify-content: space-between; font-size: .8rem; color: #d4d4d4; }
        .p-menu { height: 32px; padding: 0 14px; background: #252525; display: flex; align-items: center; gap: 18px; font-size: .82rem; border-bottom: 1px solid #333; }
        .p-ribbon { background: #2b2b2b; padding: 10px 12px; border-bottom: 1px solid #3a3a3a; display: flex; flex-wrap: wrap; gap: 14px; font-size: .72rem; color: #aaa; }
        .p-font { background: #252525; border-bottom: 1px solid #383838; padding: 6px 12px; display: flex; flex-wrap: wrap; gap: 8px; font-size: .76rem; color: #e5e5e5; }
        .chip-f { background: #333; border: 1px solid #444; border-radius: 4px; padding: 2px 8px; }
        .p-work { flex: 1; background: #1a1a1a; display: flex; align-items: center; justify-content: center; padding: 28px; min-height: 0; }
        .canvas { position: relative; width: 80%; aspect-ratio: 4/3; background: #fff; display: flex; align-items: center; justify-content: center; padding: 0 4%; box-shadow: 0 6px 24px rgba(0,0,0,.5); }
        .canvas-txt { font-family: Candara, "Segoe UI", sans-serif; font-weight: 700; color: #000; font-size: clamp(1.35rem, 2.15vw, 2.55rem); white-space: nowrap; }
        .h { position: absolute; width: 7px; height: 7px; background: #fff; border: 1px solid #666; }
        .tl{top:-4px;left:-4px}.tm{top:-4px;left:50%;transform:translateX(-50%)}.tr{top:-4px;right:-4px}
        .ml{top:50%;left:-4px;transform:translateY(-50%)}.mr{top:50%;right:-4px;transform:translateY(-50%)}
        .bl{bottom:-4px;left:-4px}.bm{bottom:-4px;left:50%;transform:translateX(-50%)}.br{bottom:-4px;right:-4px}
        .timer {
          position: fixed; bottom: 18px; right: 20px; background: rgba(15,23,42,.92);
          border: 2px solid #facc15; color: #fde047; font-family: ui-monospace, Consolas, monospace;
          font-size: 1.25rem; font-weight: 800; padding: 7px 14px; border-radius: 12px; z-index: 45;
        }
      </style>

      <!-- Host floating translucent dock (right side) -->
      <div class="dock" id="dock">
        <button class="d-btn skip" id="hSkip" title="Votar para Skipar (seu voto vale igual ao dos outros)">
          <span>⏭</span><span class="d-sub" id="hSkipSub">0/1</span>
        </button>
        <button class="d-btn pmbtn" id="hPm" title="PRO MAX (sirene atômica + GIFs)">
          <span>🚨</span><span class="d-sub" id="hPmSub">PRO</span>
        </button>
        <button class="d-btn pause" id="hPause" title="Pausa / Pedidos pendentes">
          <span class="badge" id="hBadge">0</span>
          <span>⏸</span><span class="d-sub">PAUSA</span>
        </button>
        <button class="d-btn reel" id="hReel" type="button" title="Copiar link do Reel" style="display:none;">
          <span>🔗</span><span class="d-sub" id="hReelSub">REEL</span>
        </button>

        <div class="panel" id="hPanel">
          <div class="p-head">Pausar agora</div>
          <div class="chips">
            <button type="button" class="chip" data-s="30">30s</button>
            <button type="button" class="chip active" data-s="60">1m</button>
            <button type="button" class="chip" data-s="120">2m</button>
            <button type="button" class="chip" data-s="300">5m</button>
          </div>
          <button type="button" class="p-go" id="hPauseGo">Iniciar PAUSA NOS REELS</button>
          <div class="p-head" style="margin-top:4px;">Pedidos recebidos</div>
          <div id="hReqList" class="muted">Nenhum pedido pendente.</div>
        </div>
      </div>

      <!-- PRO MAX layer (bundled GIFs bypass Instagram CSP!) -->
      <div class="promax" id="pm">
        <button class="close-btn" id="pmClose">✕ Fechar</button>
        <div class="banner">⚠ PRO MAX — GEM ALARM ⚠</div>
        <div class="gifs">
          <div class="gif-card"><img id="pmGifAlarm" src="${PLACEHOLDER_GIF}" alt="GEM ALARM"></div>
          <div class="gif-card"><img id="pmGifAlert" src="${PLACEHOLDER_GIF}" alt="GEM ALERT"></div>
        </div>
      </div>

      <!-- PAUSA NOS REELS: Paint image on the right, YouTube opens in a new tab -->
      <div class="pause-layer" id="ps">
        <div class="paint">
          <div class="p-title"><span>🎨 Sem título - Paint</span><span>— □ ✕</span></div>
          <div class="p-menu"><span>Arquivo</span><span>Editar</span><span>Exibir</span></div>
          <div class="p-ribbon"><span>Seleção</span><span>Imagem</span><span>Ferramentas</span><span>Pincéis</span><span>Formas</span><span>Cores</span><span>Copilot</span><span>Camadas</span></div>
          <div class="p-font"><span class="chip-f">Candara ▾</span><span class="chip-f">65 ▾</span><span class="chip-f" style="font-weight:800;background:#474747;">N</span><span class="chip-f">I</span><span class="chip-f">S</span><span class="chip-f">Preenchimento de fundo</span></div>
          <div class="p-work">
            <div class="canvas">
              <span class="h tl"></span><span class="h tm"></span><span class="h tr"></span>
              <span class="h ml"></span><span class="h mr"></span>
              <span class="h bl"></span><span class="h bm"></span><span class="h br"></span>
              <div class="canvas-txt">PAUSA NOS REELS!!!</div>
            </div>
          </div>
        </div>
        <button class="close-btn" id="psClose">Encerrar Pausa</button>
        <div class="timer" id="psTimer">01:00</div>
      </div>
    `;

    const sendCmd = (payload) => chrome.runtime.sendMessage({ type: 'HOST_CMD', payload }).catch(() => {});

    // Host's Skip vote counts equally (1 vote)
    shadow.getElementById('hSkip').addEventListener('click', () => sendCmd({ type: 'HOST_SKIP_VOTE' }));
    shadow.getElementById('hPm').addEventListener('click', () => sendCmd({ type: 'TRIGGER_PRO_MAX' }));
    shadow.getElementById('hReel').addEventListener('click', () => {
      const url = latestState?.currentReel?.url;
      if (!url) return;
      copyText(url, (ok) => showReelCopied(ok));
    });
    shadow.getElementById('hPause').addEventListener('click', () => {
      pauseOpen = !pauseOpen;
      shadow.getElementById('hPanel').classList.toggle('open', pauseOpen);
    });
    shadow.querySelectorAll('.chip').forEach((ch) => {
      ch.addEventListener('click', () => {
        shadow.querySelectorAll('.chip').forEach((c) => c.classList.remove('active'));
        ch.classList.add('active');
        selectedSec = parseInt(ch.dataset.s, 10) || 60;
      });
    });
    shadow.getElementById('hPauseGo').addEventListener('click', () => {
      pauseOpen = false;
      shadow.getElementById('hPanel').classList.remove('open');
      sendCmd({ type: 'START_PAUSE', durationSeconds: selectedSec });
    });

    shadow.getElementById('pmClose').addEventListener('click', () => sendCmd({ type: 'STOP_PRO_MAX' }));
    shadow.getElementById('psClose').addEventListener('click', () => sendCmd({ type: 'STOP_PAUSE' }));

    // If the bundled data: URL somehow fails, fall back to Tenor (allowed by Instagram CSP).
    [['pmGifAlarm', 'alarm'], ['pmGifAlert', 'alert']].forEach(([id, key]) => {
      const img = shadow.getElementById(id);
      img.addEventListener('error', () => {
        if (!img.dataset.fallbackUsed && GIF_FALLBACK[key]) {
          img.dataset.fallbackUsed = '1';
          img.src = GIF_FALLBACK[key];
        }
      });
    });

    lastReqKey = '';
    applyGifSources();
    document.documentElement.appendChild(rootHost);
  }

  function applyGifSources() {
    if (!shadow) return;
    [['pmGifAlarm', 'alarm'], ['pmGifAlert', 'alert']].forEach(([id, key]) => {
      const img = shadow.getElementById(id);
      if (!img) return;
      const src = gifDataUrls[key] || GIF_FALLBACK[key] || '';
      if (!src || img.dataset.appliedSrc === src) return;
      img.dataset.appliedSrc = src;
      img.src = src;
    });
  }

  let gifRequested = false;
  function loadGifDataUrls() {
    if (gifRequested) return;
    gifRequested = true;
    try {
      chrome.runtime.sendMessage({ type: 'GET_PROMAX_GIFS' }, (res) => {
        if (chrome.runtime.lastError || !res) {
          gifRequested = false;
          return;
        }
        if (res.alarm) gifDataUrls.alarm = res.alarm;
        if (res.alert) gifDataUrls.alert = res.alert;
        applyGifSources();
      });
    } catch {
      gifRequested = false;
    }
  }

  function renderRequests(reqs) {
    const list = shadow?.getElementById('hReqList');
    if (!list) return;
    const key = JSON.stringify((reqs || []).map((r) => [r.id, r.durationSeconds, r.reason]));
    if (key === lastReqKey) return;
    lastReqKey = key;
    if (!reqs || !reqs.length) {
      list.innerHTML = '<div class="muted">Nenhum pedido pendente.</div>';
      return;
    }
    list.innerHTML = reqs.map((r) => `
      <div class="req-box">
        <div><strong>Pedido • ${fmtDur(r.durationSeconds)}</strong></div>
        <div class="req-reason">${esc(r.reason)}</div>
        <div class="req-actions">
          <button class="req-ok" data-act="approve" data-id="${r.id}">✓ Aprovar</button>
          <button class="req-no" data-act="reject" data-id="${r.id}">✕ Recusar</button>
        </div>
      </div>
    `).join('');

    list.querySelectorAll('button[data-id]').forEach((b) => {
      b.addEventListener('click', () => {
        pauseOpen = false;
        shadow.getElementById('hPanel').classList.remove('open');
        chrome.runtime.sendMessage({
          type: 'HOST_CMD',
          payload: { type: 'DECIDE_PAUSE', id: b.dataset.id, approve: b.dataset.act === 'approve' }
        }).catch(() => {});
      });
    });
  }

  function applyState(state) {
    if (!state) return;
    latestState = state;
    const isVisible = document.visibilityState === 'visible';
    const streaming = !!state.isStreaming;
    const showPm = !!state.proMaxActive && isVisible;
    const showPs = !!state.pauseActive && isVisible;
    const showDock = streaming && !showPm && !showPs && isVisible;

    if (!showPm && !showPs && !showDock) {
      if (rootHost) rootHost.style.display = 'none';
      lastPauseActive = false;
      if (countdownTimer) { clearInterval(countdownTimer); countdownTimer = null; }
      return;
    }

    ensureShadow();
    rootHost.style.display = 'block';
    if (showPm) {
      loadGifDataUrls();
      applyGifSources();
    }

    // Dock updates
    const dock = shadow.getElementById('dock');
    dock.classList.toggle('active', showDock);
    if (!showDock) pauseOpen = false;
    shadow.getElementById('hPanel').classList.toggle('open', showDock && pauseOpen);

    const hSkip = shadow.getElementById('hSkip');
    hSkip.classList.toggle('voted', !!state.mySkipVote);
    shadow.getElementById('hSkipSub').textContent = `${state.skipVotes || 0}/${Math.max(1, state.skipThreshold || 1)}`;

    const pmSub = shadow.getElementById('hPmSub');
    const cd = state.proMaxCooldownRemaining || 0;
    pmSub.textContent = state.proMaxActive ? '!' : (cd > 0 ? `${cd}s` : 'PRO');

    const reqs = state.pauseRequests || [];
    const badge = shadow.getElementById('hBadge');
    badge.textContent = String(reqs.length);
    badge.classList.toggle('show', reqs.length > 0);
    renderRequests(reqs);

    const reelBtn = shadow.getElementById('hReel');
    if (state.currentReel?.url) {
      reelBtn.style.display = 'flex';
      if (!reelCopyNotice) shadow.getElementById('hReelSub').textContent = 'REEL';
    } else {
      reelBtn.style.display = 'none';
    }

    // Fullscreen layers
    shadow.getElementById('pm').classList.toggle('active', showPm);
    shadow.getElementById('ps').classList.toggle('active', showPs);

    if (showPs) {
      currentPauseEndsAt = state.pauseEndsAt || 0;
      const tick = () => {
        const tEl = shadow?.getElementById('psTimer');
        if (tEl && currentPauseEndsAt) tEl.textContent = formatClock((currentPauseEndsAt - Date.now()) / 1000);
      };
      tick();
      if (!countdownTimer) countdownTimer = setInterval(tick, 500);
      lastPauseActive = true;
    } else {
      lastPauseActive = false;
      if (countdownTimer) { clearInterval(countdownTimer); countdownTimer = null; }
    }
  }

  chrome.runtime.onMessage.addListener((msg) => {
    if (msg?.type === 'HOST_OVERLAY_STATE') {
      applyState(msg.state);
    }
  });

  document.addEventListener('visibilitychange', () => {
    chrome.runtime.sendMessage({ type: 'GET_HOST_STATE' }, (st) => applyState(st));
  });

  function refreshState() {
    try {
      chrome.runtime.sendMessage({ type: 'GET_HOST_STATE' }, (st) => {
        if (!chrome.runtime.lastError && st) applyState(st);
      });
    } catch {}
  }

  chrome.runtime.sendMessage({ type: 'GET_HOST_STATE' }, (st) => applyState(st));
  loadGifDataUrls();
  // Safety net: keeps the host dock / PRO MAX layer in sync even if a broadcast is missed.
  setInterval(() => {
    if (document.visibilityState === 'visible') refreshState();
  }, 2000);
})();
