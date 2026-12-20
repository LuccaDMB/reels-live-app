(() => {
  if (window.__reelsRankingBridgeLoaded) return;
  window.__reelsRankingBridgeLoaded = true;

  // Only the host pages of this app may ask the extension to edit the ranking.
  if (location.origin !== 'https://luccadmb.github.io') return;
  if (!location.pathname.startsWith('/reels-live-app/host')) return;

  const PAGE_SOURCE = 'reels-live-melhores-page';
  const HOST_SOURCE = 'reels-live-melhores-host';

  window.addEventListener('message', (event) => {
    if (event.source !== window) return;
    if (event.origin !== location.origin) return;
    const data = event.data;
    if (!data || data.source !== PAGE_SOURCE) return;

    const requestId = String(data.requestId || '');
    const reply = (payload) => {
      try {
        window.postMessage({ source: HOST_SOURCE, requestId, ...payload }, location.origin);
      } catch {}
    };

    if (data.type === 'PING') {
      reply({ ok: true, type: 'PONG' });
      return;
    }

    if (data.type === 'DELETE_TOP_REEL') {
      const code = String(data.code || '').trim();
      if (!code) {
        reply({ type: 'DELETE_TOP_REEL_RESULT', ok: false, message: 'Código do reel inválido.' });
        return;
      }
      try {
        chrome.runtime.sendMessage({ type: 'DELETE_TOP_REEL', code }, (resp) => {
          if (chrome.runtime.lastError) {
            reply({
              type: 'DELETE_TOP_REEL_RESULT',
              ok: false,
              message: 'Não foi possível falar com a extensão do host. Recarregue a página.'
            });
            return;
          }
          reply({
            type: 'DELETE_TOP_REEL_RESULT',
            ok: !!resp?.ok,
            removed: !!resp?.removed,
            message: resp?.message || (resp?.ok ? 'Reel excluído.' : 'Falha ao excluir o reel.'),
            remaining: resp?.remaining
          });
        });
      } catch {
        reply({ type: 'DELETE_TOP_REEL_RESULT', ok: false, message: 'Extensão do host indisponível.' });
      }
    }
  });
})();
