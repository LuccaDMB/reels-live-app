(() => {
  if (window.__reelsHostOverlayLoaded) return;
  window.__reelsHostOverlayLoaded = true;

  const GIF_ALARM = 'https://media1.tenor.com/m/xXQrcrH2WyQAAAAC/gem-alarm-gem.gif';
  const GIF_ALERT = 'https://media1.tenor.com/m/-KUiw10PmTgAAAAC/gem-alert.gif';
  const YT_ID = 'q1X43lcU7Ck';

  let rootHost = null;
  let shadow = null;
  let lastPauseActive = false;
  let countdownTimer = null;
  let currentPauseEndsAt = 0;

  function ensureShadow() {
    if (rootHost && document.documentElement.contains(rootHost)) return;
    rootHost = document.createElement('div');
    rootHost.id = 'reels-live-host-overlay';
    rootHost.style.cssText = 'position:fixed;inset:0;z-index:2147483647;pointer-events:none;display:none;';
    shadow = rootHost.attachShadow({ mode: 'open' });
    shadow.innerHTML = `
      <style>
        * { box-sizing: border-box; font-family: "Segoe UI", system-ui, sans-serif; }
        .promax {
          position: fixed; inset: 0; display: none; flex-direction: column;
          align-items: center; justify-content: center; gap: 20px; padding: 24px;
          background: radial-gradient(circle, rgba(255,45,0,0.28), rgba(180,0,0,0.78));
          animation: flash 0.5s infinite alternate; pointer-events: auto;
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
          position: fixed; top: 16px; right: 16px; z-index: 10;
          background: rgba(0,0,0,.75); color: #fff; border: 1px solid rgba(255,255,255,.3);
          border-radius: 10px; padding: 8px 14px; font-weight: 700; cursor: pointer;
        }
        .pause {
          position: fixed; inset: 0; display: none; grid-template-columns: 1fr 1fr;
          background: #0f0f0f; pointer-events: auto;
        }
        .pause.active { display: grid; }
        .yt-pane { background: #0f0f0f; display: flex; flex-direction: column; border-right: 2px solid #2b2b2b; }
        .yt-top { height: 52px; padding: 0 16px; display: flex; align-items: center; gap: 16px; }
        .yt-logo { color: #fff; font-weight: 800; display: flex; align-items: center; gap: 6px; }
        .yt-badge { background: #ff0033; color: #fff; padding: 2px 7px; border-radius: 5px; font-size: .7rem; }
        .yt-search { flex: 1; max-width: 360px; margin: 0 auto; background: #121212; border: 1px solid #303030; border-radius: 999px; padding: 6px 14px; color: #e5e5e5; font-size: .9rem; }
        .yt-wrap { flex: 1; display: flex; flex-direction: column; padding: 6px 16px 16px; min-height: 0; }
        .yt-frame { flex: 1; background: #000; border-radius: 12px; overflow: hidden; }
        .yt-frame iframe { width: 100%; height: 100%; border: 0; }
        .yt-title { margin-top: 10px; color: #f1f1f1; font-size: 1.15rem; font-weight: 700; }
        .paint { background: #202020; color: #f3f3f3; display: flex; flex-direction: column; }
        .p-title { height: 32px; padding: 0 12px; background: #1c1c1c; display: flex; align-items: center; justify-content: space-between; font-size: .8rem; color: #d4d4d4; }
        .p-menu { height: 32px; padding: 0 14px; background: #252525; display: flex; align-items: center; gap: 18px; font-size: .82rem; border-bottom: 1px solid #333; }
        .p-ribbon { background: #2b2b2b; padding: 8px 12px; border-bottom: 1px solid #3a3a3a; display: flex; gap: 14px; font-size: .72rem; color: #aaa; }
        .p-font { background: #252525; border-bottom: 1px solid #383838; padding: 6px 12px; display: flex; gap: 8px; font-size: .76rem; color: #e5e5e5; }
        .chip { background: #333; border: 1px solid #444; border-radius: 4px; padding: 2px 8px; }
        .p-work { flex: 1; background: #1a1a1a; display: flex; align-items: center; justify-content: center; padding: 28px; }
        .canvas { position: relative; width: 82%; aspect-ratio: 4/3; background: #fff; display: flex; align-items: center; padding: 0 8%; box-shadow: 0 6px 24px rgba(0,0,0,.5); }
        .canvas-txt { font-family: Candara, "Segoe UI", sans-serif; font-weight: 700; color: #000; font-size: clamp(1.9rem, 3.1vw, 3.4rem); }
        .h { position: absolute; width: 7px; height: 7px; background: #fff; border: 1px solid #666; }
        .tl{top:-4px;left:-4px}.tm{top:-4px;left:50%;transform:translateX(-50%)}.tr{top:-4px;right:-4px}
        .ml{top:50%;left:-4px;transform:translateY(-50%)}.mr{top:50%;right:-4px;transform:translateY(-50%)}
        .bl{bottom:-4px;left:-4px}.bm{bottom:-4px;left:50%;transform:translateX(-50%)}.br{bottom:-4px;right:-4px}
        .timer {
          position: fixed; bottom: 18px; right: 20px; background: rgba(15,23,42,.92);
          border: 2px solid #facc15; color: #fde047; font-family: ui-monospace, Consolas, monospace;
          font-size: 1.25rem; font-weight: 800; padding: 7px 14px; border-radius: 12px;
        }
      </style>
      <div class="promax" id="pm">
        <button class="close-btn" id="pmClose">✕ Fechar</button>
        <div class="banner">⚠ PRO MAX — GEM ALARM ⚠</div>
        <div class="gifs">
          <div class="gif-card"><img src="${GIF_ALARM}" alt="GEM ALARM"></div>
          <div class="gif-card"><img src="${GIF_ALERT}" alt="GEM ALERT"></div>
        </div>
      </div>
      <div class="pause" id="ps">
        <button class="close-btn" id="psClose" style="right:140px; top:12px;">Encerrar Pausa</button>
        <div class="yt-pane">
          <div class="yt-top">
            <div class="yt-logo"><span class="yt-badge">▶</span> Premium<span style="font-size:.6rem;color:#aaa;">BR</span></div>
            <div class="yt-search">lets twist again</div>
          </div>
          <div class="yt-wrap">
            <div class="yt-frame" id="ytFrame"></div>
            <div class="yt-title">"Let´s twist again" - Chubby Checker</div>
          </div>
        </div>
        <div class="paint">
          <div class="p-title"><span>🎨 Sem título - Paint</span><span>— □ ✕</span></div>
          <div class="p-menu"><span>Arquivo</span><span>Editar</span><span>Exibir</span></div>
          <div class="p-ribbon"><span>Seleção</span><span>Imagem</span><span>Ferramentas</span><span>Pincéis</span><span>Formas</span><span>Cores</span><span>Copilot</span><span>Camadas</span></div>
          <div class="p-font"><span class="chip">Candara ▾</span><span class="chip">65 ▾</span><span class="chip" style="font-weight:800;background:#474747;">N</span><span class="chip">I</span><span class="chip">S</span></div>
          <div class="p-work">
            <div class="canvas">
              <span class="h tl"></span><span class="h tm"></span><span class="h tr"></span>
              <span class="h ml"></span><span class="h mr"></span>
              <span class="h bl"></span><span class="h bm"></span><span class="h br"></span>
              <div class="canvas-txt">PAUSA NOS REELS!!!</div>
            </div>
          </div>
        </div>
        <div class="timer" id="psTimer">01:00</div>
      </div>
    `;

    shadow.getElementById('pmClose').addEventListener('click', () => {
      chrome.runtime.sendMessage({ type: 'HOST_CMD', payload: { type: 'STOP_PRO_MAX' } }).catch(() => {});
    });
    shadow.getElementById('psClose').addEventListener('click', () => {
      chrome.runtime.sendMessage({ type: 'HOST_CMD', payload: { type: 'STOP_PAUSE' } }).catch(() => {});
    });

    document.documentElement.appendChild(rootHost);
  }

  function formatClock(sec) {
    const s = Math.max(0, Math.floor(sec));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  }

  function applyState(state) {
    if (!state) return;
    const isVisible = document.visibilityState === 'visible';
    const showPm = !!state.proMaxActive && isVisible;
    const showPs = !!state.pauseActive && isVisible;

    if (!showPm && !showPs) {
      if (rootHost) rootHost.style.display = 'none';
      if (lastPauseActive && shadow) {
        const f = shadow.getElementById('ytFrame');
        if (f) f.innerHTML = '';
      }
      lastPauseActive = false;
      if (countdownTimer) { clearInterval(countdownTimer); countdownTimer = null; }
      return;
    }

    ensureShadow();
    rootHost.style.display = 'block';
    shadow.getElementById('pm').classList.toggle('active', showPm);
    shadow.getElementById('ps').classList.toggle('active', showPs);

    if (showPs) {
      currentPauseEndsAt = state.pauseEndsAt || 0;
      if (!lastPauseActive) {
        shadow.getElementById('ytFrame').innerHTML = `<iframe src="https://www.youtube.com/embed/${YT_ID}?autoplay=1&rel=0&loop=1&playlist=${YT_ID}" allow="autoplay; encrypted-media; picture-in-picture; fullscreen" allowfullscreen></iframe>`;
      }
      const tick = () => {
        const tEl = shadow?.getElementById('psTimer');
        if (tEl && currentPauseEndsAt) tEl.textContent = formatClock((currentPauseEndsAt - Date.now()) / 1000);
      };
      tick();
      if (!countdownTimer) countdownTimer = setInterval(tick, 500);
      lastPauseActive = true;
    } else {
      if (lastPauseActive) {
        shadow.getElementById('ytFrame').innerHTML = '';
      }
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
})();
