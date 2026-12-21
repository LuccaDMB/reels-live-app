(() => {
  'use strict';

  const boot = window.__RL_BOOT__ || {};
  const HOST_PEER_ID = boot.hostId || 'reelslive-luccadmb-main';
  const META = { client: 'app', platform: 'Windows', browser: 'Overlay' };
  const bridge = (window.chrome && window.chrome.webview) ? window.chrome.webview : null;

  function post(msg) {
    try { if (bridge) bridge.postMessage(String(msg)); } catch {}
  }

  let viewerId = String(boot.viewerId || '');
  if (!viewerId) {
    viewerId = (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(16).slice(2)).slice(0, 14);
    post('saveid|' + viewerId);
  }

  const $ = (id) => document.getElementById(id);
  const wrap = $('wrap');
  const grip = $('grip');
  const bReact = $('bReact');
  const xPanel = $('xPanel');
  const bSkip = $('bSkip');
  const skipSub = $('skipSub');
  const bPm = $('bPm');
  const pmSub = $('pmSub');
  const bPause = $('bPause');
  const bRate = $('bRate');
  const rateSub = $('rateSub');
  const rPanel = $('rPanel');
  const bReel = $('bReel');
  const pPanel = $('pPanel');
  const pReason = $('pReason');
  const pSend = $('pSend');
  const toast = $('toast');

  function overlayStarEls() {
    return Array.from(document.querySelectorAll('.rate-star'));
  }

  function paintOverlayStars(score) {
    const n = Math.max(0, Math.min(5, parseInt(score, 10) || 0));
    overlayStarEls().forEach((btn) => {
      btn.classList.toggle('lit', parseInt(btn.dataset.score, 10) <= n);
      btn.classList.remove('preview');
    });
  }

  function previewOverlayStars(score) {
    const n = Math.max(0, Math.min(5, parseInt(score, 10) || 0));
    overlayStarEls().forEach((btn) => {
      btn.classList.toggle('preview', parseInt(btn.dataset.score, 10) <= n);
    });
  }

  let peer = null;
  let conn = null;
  let connected = false;
  let latestState = { isStreaming: false };
  let reconnectTimer = null;
  let pauseOpen = false;
  let rateOpen = false;
  let reactOpen = false;
  let selectedSec = 60;
  let toastTimer = null;
  let hiddenByUser = false;
  let lastRegion = null;

  // ---------------------------------------------------------------------------
  // PeerJS client — same wire protocol as the spectator extension.
  // ---------------------------------------------------------------------------
  function sendToHost(payload) {
    if (conn && conn.open) {
      try {
        conn.send({ ...payload, viewerId, ...META });
        return true;
      } catch {
        return false;
      }
    }
    return false;
  }

  function scheduleReconnect(delay = 3500) {
    if (reconnectTimer) return;
    reconnectTimer = setTimeout(() => {
      reconnectTimer = null;
      connect();
    }, delay);
  }

  function connect() {
    if (conn && conn.open) return;
    if (peer && !peer.destroyed) {
      if (peer.disconnected) {
        try { peer.reconnect(); } catch {}
      }
      if (peer.open) connectToHost();
      else scheduleReconnect(2000);
      return;
    }
    let p;
    try {
      p = new Peer();
    } catch {
      scheduleReconnect(4000);
      return;
    }
    peer = p;
    p.on('open', () => {
      if (peer === p) connectToHost();
    });
    p.on('error', (err) => {
      if (peer !== p) return;
      if (err && err.type === 'peer-unavailable') {
        scheduleReconnect(3500);
        return;
      }
      connected = false;
      conn = null;
      render();
      scheduleReconnect(4000);
    });
    p.on('disconnected', () => {
      if (peer !== p) return;
      try { p.reconnect(); } catch {}
      scheduleReconnect(2500);
    });
    p.on('close', () => {
      if (peer !== p) return;
      peer = null;
      connected = false;
      conn = null;
      render();
      scheduleReconnect(1500);
    });
  }

  function connectToHost() {
    if (!peer || !peer.open) {
      scheduleReconnect(2000);
      return;
    }
    if (conn && conn.open) return;
    let c;
    try {
      c = peer.connect(HOST_PEER_ID, { reliable: true });
    } catch {
      scheduleReconnect(3500);
      return;
    }
    conn = c;
    c.on('open', () => {
      if (conn !== c) return;
      connected = true;
      sendToHost({ type: 'hello' });
      render();
    });
    c.on('data', (data) => {
      if (conn !== c) return;
      if (data && data.type === 'state' && data.payload) {
        latestState = data.payload;
        render();
      } else if (data && data.type === 'toast' && data.message) {
        showToast(String(data.message));
      }
    });
    const drop = (delay) => {
      if (conn !== c) return;
      try { c.close(); } catch {}
      conn = null;
      connected = false;
      render();
      scheduleReconnect(delay);
    };
    c.on('close', () => drop(3500));
    c.on('error', () => drop(4000));
  }

  setInterval(() => {
    if (conn && conn.open) sendToHost({ type: 'ping' });
    else if (!reconnectTimer) connect();
  }, 4000);

  window.addEventListener('pagehide', () => {
    try {
      if (conn && conn.open) sendToHost({ type: 'bye' });
    } catch {}
  });

  // ---------------------------------------------------------------------------
  // Dock UI + native window region (click-through outside the buttons)
  // ---------------------------------------------------------------------------
  // WebView2 DPR = monitor scale * Windows text scale; compensate so the dock keeps
  // the same physical size it has as a browser extension (44 logical px buttons).
  function syncScale() {
    const sys = Number(boot.sysScale) || 1;
    const dpr = window.devicePixelRatio || 1;
    const k = sys > 0 && dpr > 0 ? sys / dpr : 1;
    wrap.style.setProperty('--k', String(Math.max(0.5, Math.min(2, k))));
  }

  function render() {
    const live = connected && !!(latestState && latestState.isStreaming);
    syncScale();
    wrap.style.display = live ? 'flex' : 'none';
    if (live) {
      bSkip.classList.toggle('voted', !!latestState.mySkipVote);
      skipSub.textContent = `${latestState.skipVotes || 0}/${Math.max(1, latestState.skipThreshold || 1)}`;
      const cd = latestState.proMaxCooldownRemaining || 0;
      pmSub.textContent = latestState.proMaxActive ? '!' : (cd > 0 ? `${cd}s` : 'PRO');
      rateSub.textContent = latestState.myRating ? `${latestState.myRating}/5` : 'NOTA';
      paintOverlayStars(latestState.myRating || 0);
      const url = latestState.currentReel && latestState.currentReel.url;
      bReel.style.display = url ? 'flex' : 'none';
    } else {
      closePanel();
    }
    // Region first so the window is never shown covering empty transparent space.
    syncRegion();
    syncShow();
  }

  function isLive() {
    return connected && !!(latestState && latestState.isStreaming);
  }

  function syncShow() {
    post('show|' + (isLive() && !hiddenByUser ? '1' : '0'));
  }

  function closePanel() {
    if (pauseOpen) {
      pauseOpen = false;
      pPanel.classList.remove('open');
    }
    if (rateOpen) {
      rateOpen = false;
      rPanel.classList.remove('open');
    }
    if (reactOpen) {
      reactOpen = false;
      xPanel.classList.remove('open');
    }
  }

  function collectRects() {
    if (!wrap || getComputedStyle(wrap).display === 'none') return [];
    const dpr = window.devicePixelRatio || 1;
    const out = [];
    const add = (el, pad, radius) => {
      if (!el) return;
      const cs = getComputedStyle(el);
      if (cs.display === 'none' || cs.visibility === 'hidden') return;
      const r = el.getBoundingClientRect();
      if (r.width < 1 || r.height < 1) return;
      const x = Math.round((r.left - pad) * dpr);
      const y = Math.round((r.top - pad) * dpr);
      const w = Math.round((r.width + pad * 2) * dpr);
      const h = Math.round((r.height + pad * 2) * dpr);
      const rad = Math.round((radius + pad) * dpr);
      out.push(`${x},${y},${w},${h},${rad}`);
    };
    add(grip, 2, 9);
    add(bReact, 2, 13);
    add(bSkip, 2, 13);
    add(bPm, 2, 13);
    add(bPause, 2, 13);
    add(bRate, 2, 13);
    if (bReel.style.display !== 'none') add(bReel, 2, 13);
    if (pPanel.classList.contains('open')) add(pPanel, 2, 13);
    if (rPanel.classList.contains('open')) add(rPanel, 2, 13);
    if (xPanel.classList.contains('open')) add(xPanel, 2, 13);
    if (toast.classList.contains('show')) add(toast, 2, 8);
    return out;
  }

  function syncRegion() {
    const reg = collectRects().join(';');
    if (reg === lastRegion) return;
    lastRegion = reg;
    post('region|' + reg);
  }

  function showToast(msg) {
    if (!toast) return;
    toast.textContent = msg;
    toast.classList.add('show');
    syncRegion();
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => {
      toast.classList.remove('show');
      syncRegion();
    }, 2600);
  }

  bReact.addEventListener('click', () => {
    reactOpen = !reactOpen;
    pauseOpen = false;
    rateOpen = false;
    pPanel.classList.remove('open');
    rPanel.classList.remove('open');
    xPanel.classList.toggle('open', reactOpen);
    syncRegion();
  });

  document.querySelectorAll('.react-item').forEach((btn) => {
    btn.addEventListener('click', () => {
      const reaction = btn.dataset.reaction || '';
      if (!reaction) return;
      reactOpen = false;
      xPanel.classList.remove('open');
      syncRegion();
      if (sendToHost({ type: 'reaction', reaction })) showToast('📢 Reação enviada!');
      else showToast('Sem conexão com o host.');
    });
  });

  bSkip.addEventListener('click', () => {
    if (!sendToHost({ type: 'skip_vote' })) showToast('Sem conexão com o host.');
  });

  bPm.addEventListener('click', () => {
    if (sendToHost({ type: 'pro_max' })) showToast('🚨 PRO MAX acionado!');
    else showToast('Sem conexão com o host.');
  });

  bPause.addEventListener('click', () => {
    pauseOpen = !pauseOpen;
    rateOpen = false;
    reactOpen = false;
    rPanel.classList.remove('open');
    xPanel.classList.remove('open');
    pPanel.classList.toggle('open', pauseOpen);
    syncRegion();
    if (pauseOpen) {
      setTimeout(() => { try { pReason.focus(); } catch {} }, 30);
    }
  });

  bRate.addEventListener('click', () => {
    rateOpen = !rateOpen;
    pauseOpen = false;
    reactOpen = false;
    pPanel.classList.remove('open');
    xPanel.classList.remove('open');
    rPanel.classList.toggle('open', rateOpen);
    syncRegion();
  });

  overlayStarEls().forEach((btn) => {
    const score = parseInt(btn.dataset.score, 10) || 0;
    btn.addEventListener('mouseenter', () => previewOverlayStars(score));
    btn.addEventListener('mouseleave', () => previewOverlayStars(0));
    btn.addEventListener('click', () => {
      if (!sendToHost({ type: 'rate_reel', score })) { showToast('Sem conexão com o host.'); return; }
      rateOpen = false;
      rPanel.classList.remove('open');
      try { bRate.blur(); } catch {}
      syncRegion();
    });
  });

  document.querySelectorAll('.chip').forEach((ch) => {
    ch.addEventListener('click', () => {
      document.querySelectorAll('.chip').forEach((c) => c.classList.remove('active'));
      ch.classList.add('active');
      selectedSec = parseInt(ch.dataset.s, 10) || 60;
    });
  });

  pSend.addEventListener('click', () => {
    const typed = pReason.value.trim().slice(0, 280);
    // Reason is optional in the overlay; the host still requires a non-empty text.
    const reason = typed || 'Sem motivo informado';
    const ok = sendToHost({ type: 'pause_request', reason, durationSeconds: selectedSec });
    if (!ok) {
      showToast('Sem conexão com o host.');
      return;
    }
    pReason.value = '';
    pauseOpen = false;
    pPanel.classList.remove('open');
    syncRegion();
    showToast('Enviado ao host!');
    try { bPause.blur(); } catch {}
  });

  bReel.addEventListener('click', () => {
    const url = latestState.currentReel && latestState.currentReel.url;
    if (url) post('open|' + url);
  });

  bReel.addEventListener('contextmenu', (e) => {
    e.preventDefault();
    const url = latestState.currentReel && latestState.currentReel.url;
    if (!url) return;
    post('copy|' + url);
    showToast('Link copiado!');
  });

  document.addEventListener('contextmenu', (e) => e.preventDefault());

  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && (pauseOpen || rateOpen || reactOpen)) {
      pauseOpen = false;
      rateOpen = false;
      reactOpen = false;
      pPanel.classList.remove('open');
      rPanel.classList.remove('open');
      xPanel.classList.remove('open');
      syncRegion();
    }
  });

  // Drag the dock by its grip (native moves the window using the real cursor).
  let dragging = false;
  grip.addEventListener('pointerdown', (e) => {
    if (e.button !== 0) return;
    e.preventDefault();
    dragging = true;
    try { grip.setPointerCapture(e.pointerId); } catch {}
    grip.classList.add('dragging');
    post('dragstart');
  });
  grip.addEventListener('pointermove', (e) => {
    if (!dragging) return;
    e.preventDefault();
    post('dragmove');
  });
  const endDrag = (e) => {
    if (!dragging) return;
    dragging = false;
    try { grip.releasePointerCapture(e.pointerId); } catch {}
    grip.classList.remove('dragging');
    post('dragend');
  };
  grip.addEventListener('pointerup', endDrag);
  grip.addEventListener('pointercancel', endDrag);
  grip.addEventListener('lostpointercapture', () => {
    if (!dragging) return;
    dragging = false;
    grip.classList.remove('dragging');
    post('dragend');
  });

  if (bridge) {
    bridge.addEventListener('message', (e) => {
      const d = String((e && e.data) || '');
      if (d.startsWith('trayhidden|')) {
        hiddenByUser = d.slice('trayhidden|'.length) === '1';
        if (hiddenByUser) {
          closePanel();
          syncRegion();
        }
        syncShow();
      }
    });
  }

  window.addEventListener('resize', () => {
    syncScale();
    lastRegion = null;
    syncRegion();
  });

  // Debug hook (used only by local tests via remote debugging).
  window.__rlDebug = () => ({
    connected,
    viewerId,
    hiddenByUser,
    peerOpen: !!(peer && peer.open),
    connOpen: !!(conn && conn.open),
    state: latestState,
    region: lastRegion,
    dpr: window.devicePixelRatio
  });

  connect();
  render();
})();
