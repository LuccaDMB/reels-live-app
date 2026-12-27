(() => {
  if (window.__reelsViewerWidgetLoaded) return;
  window.__reelsViewerWidgetLoaded = true;

  // The web viewer page already renders its own right-side dock, so avoid doubling it there.
  if (location.hostname === 'luccadmb.github.io' && location.pathname.startsWith('/reels-live-app')) return;

  let hostEl = null;
  let shadow = null;
  let pauseOpen = false;
  let rateOpen = false;
  let reactOpen = false;
  let selectedSec = 60;
  let toastTimer = null;

  function rateStarEls() {
    return shadow ? Array.from(shadow.querySelectorAll('.rate-star')) : [];
  }

  function paintRateStars(score) {
    const n = Math.max(0, Math.min(5, parseInt(score, 10) || 0));
    rateStarEls().forEach((btn) => {
      btn.classList.toggle('lit', parseInt(btn.dataset.score, 10) <= n);
      btn.classList.remove('preview');
    });
  }

  function previewRateStars(score) {
    const n = Math.max(0, Math.min(5, parseInt(score, 10) || 0));
    rateStarEls().forEach((btn) => {
      btn.classList.toggle('preview', parseInt(btn.dataset.score, 10) <= n);
    });
  }

  function ensureUI() {
    if (hostEl && document.documentElement.contains(hostEl)) return;
    hostEl = document.createElement('div');
    hostEl.id = 'reels-live-viewer-dock';
    hostEl.style.cssText = 'position:fixed;right:10px;top:50%;transform:translateY(-50%);z-index:2147483646;display:none;';
    shadow = hostEl.attachShadow({ mode: 'open' });
    shadow.innerHTML = `
      <style>
        * { box-sizing: border-box; font-family: "Segoe UI", system-ui, sans-serif; }
        .wrap { position: relative; display: flex; flex-direction: column; align-items: flex-end; gap: 7px; }
        .btn {
          width: 44px; height: 44px; border-radius: 13px;
          border: 1px solid rgba(255,255,255,0.22);
          background: rgba(15, 18, 28, 0.42);
          backdrop-filter: blur(10px); -webkit-backdrop-filter: blur(10px);
          color: #fff; font-size: 18px; cursor: pointer;
          display: flex; flex-direction: column; align-items: center; justify-content: center;
          transition: background .16s ease, transform .1s ease, opacity .16s ease;
          opacity: 0.72; padding: 0; line-height: 1;
          box-shadow: 0 4px 16px rgba(0,0,0,0.25);
        }
        .btn:hover { opacity: 1; background: rgba(15, 18, 28, 0.82); transform: scale(1.06); }
        .btn:active { transform: scale(0.95); }
        .btn.skip.voted { background: rgba(16, 185, 129, 0.65); border-color: rgba(110,231,183,0.6); opacity: 0.95; }
        .btn.promax:hover { background: rgba(220, 38, 38, 0.85); border-color: rgba(254,202,202,0.7); }
        .btn.pause:hover { background: rgba(234, 179, 8, 0.85); color: #111; }
        .btn.rate:hover { background: rgba(234, 179, 8, 0.85); color: #111; }
        .btn.react:hover { background: rgba(234, 179, 8, 0.85); color: #111; }
        .sub { font-size: 9px; font-weight: 800; margin-top: 2px; opacity: 0.9; letter-spacing: 0; }
        .panel {
          position: absolute; right: 54px; top: 50%; transform: translateY(-50%);
          width: 225px; padding: 11px; border-radius: 13px;
          background: rgba(14, 17, 26, 0.84);
          backdrop-filter: blur(14px); -webkit-backdrop-filter: blur(14px);
          border: 1px solid rgba(255,255,255,0.2);
          color: #f8fafc; box-shadow: 0 12px 32px rgba(0,0,0,0.45);
          display: none;
        }
        .panel.open { display: block; }
        .rate-panel { width: 210px; text-align: center; }
        .react-panel { width: 210px; }
        .react-item {
          display: block; width: 100%; text-align: left; margin-top: 5px;
          padding: 7px 9px; border-radius: 8px; cursor: pointer;
          border: 1px solid rgba(255,255,255,0.14); background: rgba(255,255,255,0.08);
          color: #e2e8f0; font-size: 11px; font-weight: 700;
          transition: background .12s ease, border-color .12s ease, color .12s ease;
        }
        .react-item:hover { background: rgba(250,204,21,0.18); border-color: rgba(250,204,21,0.5); color: #fde047; }
        .rate-stars { display: flex; justify-content: center; gap: 4px; }
        .rate-star {
          border: 0; background: transparent; color: rgba(255,255,255,0.28);
          font-size: 26px; line-height: 1; padding: 2px; cursor: pointer;
          transition: transform .1s ease, color .12s ease;
        }
        .rate-star.lit, .rate-star.preview { color: #facc15; }
        .rate-star:hover { transform: scale(1.15); }
        .p-title { font-size: 11px; font-weight: 800; text-transform: uppercase; color: #fde047; margin-bottom: 6px; letter-spacing: .04em; }
        textarea {
          width: 100%; height: 54px; resize: none; border-radius: 8px;
          background: rgba(255,255,255,0.08); color: #fff;
          border: 1px solid rgba(255,255,255,0.16); padding: 6px 8px;
          font-size: 12px; outline: none; margin-bottom: 7px;
        }
        .chips { display: flex; gap: 4px; margin-bottom: 8px; }
        .chip {
          flex: 1; padding: 4px 0; border-radius: 7px; font-size: 10px; font-weight: 700;
          background: rgba(255,255,255,0.1); color: #e2e8f0; border: 1px solid rgba(255,255,255,0.14);
          cursor: pointer;
        }
        .chip.active { background: #facc15; color: #111; border-color: #facc15; }
        .send {
          width: 100%; border: 0; border-radius: 8px; padding: 7px;
          background: #facc15; color: #111; font-weight: 800; font-size: 12px; cursor: pointer;
        }
        .toast {
          position: absolute; right: 54px; bottom: 0; white-space: nowrap;
          background: rgba(15, 23, 42, 0.9); color: #fff; font-size: 11px; font-weight: 700;
          padding: 5px 10px; border-radius: 8px; border: 1px solid rgba(255,255,255,0.18);
          display: none;
        }
        .toast.show { display: block; }
      </style>
      <div class="wrap">
        <button class="btn react" id="bReact" title="Reações">
          <span>📢</span><span class="sub">REAÇÃO</span>
        </button>
        <button class="btn skip" id="bSkip" title="Skipar Reels (metade precisa votar)">
          <span>⏭</span><span class="sub" id="skipSub">0/1</span>
        </button>
        <button class="btn promax" id="bPm" title="PRO MAX">
          <span>🚨</span><span class="sub">PRO</span>
        </button>
        <button class="btn pause" id="bPause" title="Solicitar pausa">
          <span>⏸</span><span class="sub">PAUSA</span>
        </button>
        <button class="btn rate" id="bRate" title="Avaliar o Reel (1 a 5 estrelas)">
          <span>⭐</span><span class="sub" id="rateSub">NOTA</span>
        </button>
        <a class="btn" id="bReel" title="Abrir Reel atual" target="_blank" rel="noopener noreferrer" style="display:none; text-decoration:none;">
          <span>🔗</span><span class="sub">REEL</span>
        </a>

        <div class="panel" id="pPanel">
          <div class="p-title">Solicitar pausa (só host)</div>
          <textarea id="pReason" maxlength="280" placeholder="Motivo da pausa (opcional)…"></textarea>
          <div class="chips">
            <button type="button" class="chip" data-s="30">30s</button>
            <button type="button" class="chip active" data-s="60">1m</button>
            <button type="button" class="chip" data-s="120">2m</button>
            <button type="button" class="chip" data-s="300">5m</button>
          </div>
          <button type="button" class="send" id="pSend">Enviar ao host</button>
        </div>
        <div class="panel rate-panel" id="rPanel">
          <div class="p-title">Avaliar o Reel (1 a 5)</div>
          <div class="rate-stars" id="rStars">
            <button type="button" class="rate-star" data-score="1" title="1 estrela" aria-label="1 estrela">★</button>
            <button type="button" class="rate-star" data-score="2" title="2 estrelas" aria-label="2 estrelas">★</button>
            <button type="button" class="rate-star" data-score="3" title="3 estrelas" aria-label="3 estrelas">★</button>
            <button type="button" class="rate-star" data-score="4" title="4 estrelas" aria-label="4 estrelas">★</button>
            <button type="button" class="rate-star" data-score="5" title="5 estrelas" aria-label="5 estrelas">★</button>
          </div>
        </div>
        <div class="panel react-panel" id="xPanel">
          <div class="p-title">Reações</div>
          <!-- REACTIONS_MENU_START -->
          <button type="button" class="react-item" data-reaction="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa">1 - AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA</button>
          <button type="button" class="react-item" data-reaction="happy">2 - happy</button>
          <button type="button" class="react-item" data-reaction="giga">3 - giga</button>
          <button type="button" class="react-item" data-reaction="kys">4 - kys</button>
          <button type="button" class="react-item" data-reaction="cyka-blyat">5 - cyka blyat</button>
          <button type="button" class="react-item" data-reaction="pantera">6 - PANTERA</button>
          <button type="button" class="react-item" data-reaction="uh">7 - UH</button>
          <button type="button" class="react-item" data-reaction="jadealert">8 - jade alert</button>
          <button type="button" class="react-item" data-reaction="arthur">9 - arthur esvael</button>
          <button type="button" class="react-item" data-reaction="showdebola">10 - show de bola</button>
          <button type="button" class="react-item" data-reaction="ficacaladinha">11 - fica caladinha</button>
          <button type="button" class="react-item" data-reaction="anoes">12 - os anões estão com alzheimer</button>
          <button type="button" class="react-item" data-reaction="tuesarna">13 - tu é sarna</button>
          <!-- REACTIONS_MENU_END -->
        </div>
        <div class="toast" id="toast"></div>
      </div>
    `;

    shadow.getElementById('bReact').addEventListener('click', () => {
      reactOpen = !reactOpen;
      pauseOpen = false;
      rateOpen = false;
      shadow.getElementById('pPanel').classList.remove('open');
      shadow.getElementById('rPanel').classList.remove('open');
      shadow.getElementById('xPanel').classList.toggle('open', reactOpen);
    });

    shadow.querySelectorAll('.react-item').forEach((btn) => {
      btn.addEventListener('click', () => {
        const reaction = btn.dataset.reaction || '';
        if (!reaction) return;
        chrome.runtime.sendMessage({ type: 'VIEWER_ACTION', payload: { type: 'reaction', reaction } }, (r) => {
          if (!r?.ok) { showToast('Sem conexão com o host.'); return; }
          reactOpen = false;
          shadow.getElementById('xPanel').classList.remove('open');
          showToast('📢 Reação enviada!');
        });
      });
    });

    shadow.getElementById('bSkip').addEventListener('click', () => {
      chrome.runtime.sendMessage({ type: 'VIEWER_ACTION', payload: { type: 'skip_vote' } }).catch(() => {});
    });

    shadow.getElementById('bPm').addEventListener('click', () => {
      chrome.runtime.sendMessage({ type: 'VIEWER_ACTION', payload: { type: 'pro_max' } }, (r) => {
        if (r?.ok) showToast('🚨 PRO MAX acionado!');
      });
    });

    shadow.getElementById('bPause').addEventListener('click', () => {
      pauseOpen = !pauseOpen;
      rateOpen = false;
      reactOpen = false;
      shadow.getElementById('rPanel').classList.remove('open');
      shadow.getElementById('xPanel').classList.remove('open');
      shadow.getElementById('pPanel').classList.toggle('open', pauseOpen);
    });

    shadow.getElementById('bRate').addEventListener('click', () => {
      rateOpen = !rateOpen;
      pauseOpen = false;
      reactOpen = false;
      shadow.getElementById('pPanel').classList.remove('open');
      shadow.getElementById('xPanel').classList.remove('open');
      shadow.getElementById('rPanel').classList.toggle('open', rateOpen);
    });

    shadow.querySelectorAll('.rate-star').forEach((btn) => {
      const score = parseInt(btn.dataset.score, 10) || 0;
      btn.addEventListener('mouseenter', () => previewRateStars(score));
      btn.addEventListener('mouseleave', () => previewRateStars(0));
      btn.addEventListener('click', () => {
        chrome.runtime.sendMessage({ type: 'VIEWER_ACTION', payload: { type: 'rate_reel', score } }, (r) => {
          if (!r?.ok) { showToast('Sem conexão com o host.'); return; }
          rateOpen = false;
          shadow.getElementById('rPanel').classList.remove('open');
        });
      });
    });

    shadow.querySelectorAll('.chip').forEach((ch) => {
      ch.addEventListener('click', () => {
        shadow.querySelectorAll('.chip').forEach((c) => c.classList.remove('active'));
        ch.classList.add('active');
        selectedSec = parseInt(ch.dataset.s, 10) || 60;
      });
    });

    shadow.getElementById('pSend').addEventListener('click', () => {
      const reasonEl = shadow.getElementById('pReason');
      const reason = reasonEl.value.trim();
      chrome.runtime.sendMessage({
        type: 'VIEWER_ACTION',
        payload: { type: 'pause_request', reason, durationSeconds: selectedSec }
      }, (r) => {
        if (r?.ok) {
          reasonEl.value = '';
          pauseOpen = false;
          shadow.getElementById('pPanel').classList.remove('open');
          showToast('Enviado ao host!');
        }
      });
    });

    document.documentElement.appendChild(hostEl);
  }

  function showToast(msg) {
    if (!shadow) return;
    const t = shadow.getElementById('toast');
    t.textContent = msg;
    t.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => t.classList.remove('show'), 2600);
  }

  function render(connected, state, toast) {
    const visible = !!connected && !!state?.isStreaming;
    if (!visible) {
      if (hostEl) hostEl.style.display = 'none';
      pauseOpen = false;
      rateOpen = false;
      reactOpen = false;
      if (shadow) {
        shadow.getElementById('pPanel')?.classList.remove('open');
        shadow.getElementById('rPanel')?.classList.remove('open');
        shadow.getElementById('xPanel')?.classList.remove('open');
      }
      return;
    }

    ensureUI();
    hostEl.style.display = 'block';

    const skipBtn = shadow.getElementById('bSkip');
    skipBtn.classList.toggle('voted', !!state.mySkipVote);
    shadow.getElementById('skipSub').textContent = `${state.skipVotes || 0}/${Math.max(1, state.skipThreshold || 1)}`;

    const pmBtn = shadow.getElementById('bPm');
    const cd = state.proMaxCooldownRemaining || 0;
    pmBtn.querySelector('.sub').textContent = state.proMaxActive ? '!' : (cd > 0 ? `${cd}s` : 'PRO');

    shadow.getElementById('rateSub').textContent = state.myRating ? `${state.myRating}/5` : 'NOTA';
    paintRateStars(state.myRating || 0);

    const reelBtn = shadow.getElementById('bReel');
    if (state.currentReel?.url) {
      reelBtn.href = state.currentReel.url;
      reelBtn.style.display = 'flex';
    } else {
      reelBtn.style.display = 'none';
    }

    if (toast) showToast(toast);
  }

  chrome.runtime.onMessage.addListener((msg) => {
    if (msg?.type === 'VIEWER_STATE') {
      render(msg.connected, msg.state, msg.toast);
    }
  });

  chrome.runtime.sendMessage({ type: 'GET_VIEWER_STATE' }, (resp) => {
    if (resp) render(resp.connected, resp.state, null);
  });
})();
