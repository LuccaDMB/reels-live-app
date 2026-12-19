chrome.runtime.sendMessage({ type: 'GET_VIEWER_STATE' }, (resp) => {
  const el = document.getElementById('status');
  if (resp?.connected && resp?.state?.isStreaming) {
    el.className = 'pill ok';
    el.textContent = 'Host em live! Botões ativos.';
  } else {
    el.className = 'pill wait';
    el.textContent = 'Aguardando host iniciar Reels…';
  }
});
