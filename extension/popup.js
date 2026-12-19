chrome.runtime.sendMessage({ type: 'GET_STATUS' }, (res) => {
  const statusEl = document.getElementById('status');
  const reelBox = document.getElementById('reelBox');

  if (res?.connected) {
    statusEl.className = 'status ok';
    statusEl.textContent = 'Conectado a localhost:5150';
  } else {
    statusEl.className = 'status off';
    statusEl.textContent = 'Servidor local offline';
  }

  if (res?.lastReel?.url) {
    const author = res.lastReel.author ? `@${res.lastReel.author}\n` : '';
    reelBox.textContent = `${author}${res.lastReel.url}`;
  }
});
