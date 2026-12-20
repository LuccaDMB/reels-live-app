const el = (id) => document.getElementById(id);

const connPill = el('connPill');
const toggleStreamBtn = el('toggleStreamBtn');
const streamHint = el('streamHint');
const viewerPill = el('viewerPill');
const viewersList = el('viewersList');
const reelText = el('reelText');
const skipPill = el('skipPill');
const skipBar = el('skipBar');
const skipNowBtn = el('skipNowBtn');
const testPmBtn = el('testPmBtn');
const testPauseBtn = el('testPauseBtn');
const activeControlsCard = el('activeControlsCard');
const activeLabel = el('activeLabel');
const stopPmBtn = el('stopPmBtn');
const extPauseBtn = el('extPauseBtn');
const stopPauseBtn = el('stopPauseBtn');
const pendingPill = el('pendingPill');
const requestsList = el('requestsList');
const ghCard = el('ghCard');
const ghToken = el('ghToken');
const ghSaveBtn = el('ghSaveBtn');
const ghClearBtn = el('ghClearBtn');
const ghPill = el('ghPill');
const ghStatus = el('ghStatus');
let ghHideTimer = null;

let isStreaming = false;

function esc(s) {
  return String(s || '').replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
}

function fmtDur(sec) {
  const s = Math.max(0, Math.floor(sec));
  const m = Math.floor(s / 60);
  const r = s % 60;
  return m === 0 ? `${r}s` : (r === 0 ? `${m} min` : `${m}m ${r}s`);
}

function sendCmd(payload) {
  chrome.runtime.sendMessage({ type: 'HOST_CMD', payload }, () => refresh());
}

function render(st) {
  if (!st) return;
  isStreaming = !!st.isStreaming;

  connPill.className = st.peerOnline ? 'pill ok' : 'pill off';
  connPill.textContent = st.peerOnline ? 'Online' : 'Conectando…';

  if (isStreaming) {
    toggleStreamBtn.className = 'btn btn-stop';
    toggleStreamBtn.textContent = '■ Encerrar Reels';
    streamHint.textContent = 'LIVE ATIVA — botões visíveis na tela de quem tem o app.';
  } else {
    toggleStreamBtn.className = 'btn btn-start';
    toggleStreamBtn.textContent = '▶ Começar Reels';
    streamHint.textContent = 'Os botões ficam ocultos para os espectadores até você iniciar.';
  }

  const remote = st.remoteViewerCount ?? Math.max(0, (st.viewerCount || 1) - 1);
  viewerPill.textContent = `${remote} assistindo`;
  const viewers = Array.isArray(st.viewers) ? st.viewers : [];
  viewersList.innerHTML = viewers.length
    ? viewers.map((v) => {
        const kind = v.client === 'extension' ? 'extensão' : (v.client === 'web' ? 'web' : 'app');
        const plat = [v.browser, v.platform].filter(Boolean).join('/');
        return `• ${kind}${plat ? ` (${esc(plat)})` : ''} • ${esc(v.id)}`;
      }).join('<br>')
    : 'Nenhum espectador conectado.';
  reelText.textContent = st.currentReel
    ? `${st.currentReel.author ? '@' + st.currentReel.author + ' • ' : ''}${st.currentReel.url}`
    : 'Abra um Reel no Instagram…';

  const votes = st.skipVotes || 0;
  const th = Math.max(1, st.skipThreshold || 1);
  skipPill.textContent = `${votes} / ${th}`;
  skipBar.style.width = `${Math.min(100, (votes / th) * 100)}%`;
  skipNowBtn.textContent = st.mySkipVote ? '✓ Votado' : '⏭ Votar Skip';

  if (st.proMaxActive || st.pauseActive) {
    activeControlsCard.style.display = 'block';
    activeLabel.textContent = st.proMaxActive ? '🚨 PRO MAX ativo!' : '⏸ PAUSA NOS REELS ativa!';
    stopPmBtn.style.display = st.proMaxActive ? 'block' : 'none';
    extPauseBtn.style.display = st.pauseActive ? 'block' : 'none';
    stopPauseBtn.style.display = st.pauseActive ? 'block' : 'none';
  } else {
    activeControlsCard.style.display = 'none';
  }

  const reqs = st.pauseRequests || [];
  pendingPill.textContent = String(reqs.length);
  if (!reqs.length) {
    requestsList.innerHTML = '<div class="muted">Nenhum pedido pendente.</div>';
  } else {
    requestsList.innerHTML = reqs.map((r) => `
      <div class="req">
        <div><strong>Pedido de pausa</strong> <span class="pill warn">${fmtDur(r.durationSeconds)}</span></div>
        <div class="reason">${esc(r.reason || 'Sem motivo informado')}</div>
        <div class="row">
          <button class="btn btn-sm btn-start" data-act="approve" data-id="${r.id}" style="flex:1;">✓ Aprovar</button>
          <button class="btn btn-sm btn-stop" data-act="reject" data-id="${r.id}" style="flex:1;">✕ Recusar</button>
        </div>
      </div>
    `).join('');

    requestsList.querySelectorAll('button[data-id]').forEach((b) => {
      b.addEventListener('click', () => {
        sendCmd({ type: 'DECIDE_PAUSE', id: b.dataset.id, approve: b.dataset.act === 'approve' });
      });
    });
  }
}

function refresh() {
  chrome.runtime.sendMessage({ type: 'GET_HOST_STATE' }, (st) => render(st));
}

toggleStreamBtn.addEventListener('click', () => sendCmd({ type: 'SET_STREAMING', value: !isStreaming }));
skipNowBtn.addEventListener('click', () => sendCmd({ type: 'HOST_SKIP_VOTE' }));
testPmBtn.addEventListener('click', () => sendCmd({ type: 'TRIGGER_PRO_MAX' }));
testPauseBtn.addEventListener('click', () => sendCmd({ type: 'START_PAUSE', durationSeconds: 90 }));
stopPmBtn.addEventListener('click', () => sendCmd({ type: 'STOP_PRO_MAX' }));
extPauseBtn.addEventListener('click', () => sendCmd({ type: 'EXTEND_PAUSE', seconds: 30 }));
stopPauseBtn.addEventListener('click', () => sendCmd({ type: 'STOP_PAUSE' }));

function renderGhState(token, lastResult) {
  const hasToken = !!String(token || '').trim();
  const failed = !!(lastResult && lastResult.ok === false);
  ghPill.textContent = hasToken ? 'token salvo' : 'sem token';
  ghPill.className = hasToken ? 'pill ok' : 'pill off';
  // Hidden while a saved token is working; reappears when there is no token
  // or when the last publish attempt failed (so the error can be seen here).
  ghCard.style.display = (!hasToken || failed) ? '' : 'none';
  if (failed && lastResult.message) {
    const when = lastResult.at ? new Date(lastResult.at).toLocaleTimeString('pt-BR') : '';
    ghStatus.textContent = `✕ ${lastResult.message}${when ? ` (${when})` : ''}`;
    ghStatus.style.color = '#fca5a5';
  } else {
    ghStatus.textContent = '';
    ghStatus.style.color = '';
  }
}

chrome.storage.local.get(['githubToken', 'lastTopReelsPublish'], (res) => {
  if (res.githubToken) ghToken.value = res.githubToken;
  renderGhState(res.githubToken, res.lastTopReelsPublish || null);
});

ghSaveBtn.addEventListener('click', () => {
  const token = ghToken.value.trim();
  if (ghHideTimer) { clearTimeout(ghHideTimer); ghHideTimer = null; }
  chrome.storage.local.set({ githubToken: token }, () => {
    if (!token) {
      ghToken.value = '';
      chrome.storage.local.remove('lastTopReelsPublish');
      renderGhState('', null);
      ghStatus.style.color = '#94a3b8';
      ghStatus.textContent = 'Token removido.';
      return;
    }
    // Show the confirmation briefly, then hide the card (saved token working).
    ghCard.style.display = '';
    ghPill.textContent = 'token salvo';
    ghPill.className = 'pill ok';
    ghStatus.style.color = '#86efac';
    ghStatus.textContent = '✓ Token salvo localmente neste navegador.';
    ghHideTimer = setTimeout(() => {
      ghHideTimer = null;
      renderGhState(token, null);
    }, 1500);
    // Old errors belonged to the previous token; clear them right away.
    chrome.storage.local.remove('lastTopReelsPublish');
  });
});

ghClearBtn.addEventListener('click', () => {
  if (ghHideTimer) { clearTimeout(ghHideTimer); ghHideTimer = null; }
  ghToken.value = '';
  chrome.storage.local.set({ githubToken: '' }, () => {
    chrome.storage.local.remove('lastTopReelsPublish');
    renderGhState('', null);
    ghStatus.style.color = '#94a3b8';
    ghStatus.textContent = 'Token removido.';
  });
});

chrome.storage.onChanged.addListener((changes, area) => {
  if (area !== 'local') return;
  if (ghHideTimer) return; // don't interrupt the save confirmation
  if (!changes.githubToken && !changes.lastTopReelsPublish) return;
  chrome.storage.local.get(['githubToken', 'lastTopReelsPublish'], (res) => {
    renderGhState(res.githubToken, res.lastTopReelsPublish || null);
  });
});

refresh();
setInterval(refresh, 1000);
