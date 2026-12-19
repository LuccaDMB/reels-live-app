window.ReelsWeb = {
  PAUSE_VIDEO_ID: 'q1X43lcU7Ck',
  PAUSE_VIDEO_URL: 'https://www.youtube.com/watch?v=q1X43lcU7Ck',
  PAUSE_TEXT: 'PAUSA NOS REELS!!!',
  PEER_PREFIX: 'reelslive-app-',
  TENOR_GIFS: [
    {
      key: 'gem-alarm',
      postId: '27193685',
      aspect: '1',
      title: 'GEM ALARM',
      url: 'https://tenor.com/view/gem-alarm-gem-gemson-gapejak-wholesome-soyjak-gif-27193685'
    },
    {
      key: 'gem-alert',
      postId: '17916764915038656824',
      aspect: '1',
      title: 'GEM ALERT',
      url: 'https://tenor.com/pt-BR/view/gem-alert-gif-17916764915038656824'
    }
  ],

  normalizeRoom(raw) {
    return String(raw || '')
      .toUpperCase()
      .replace(/[^A-Z0-9-]/g, '')
      .slice(0, 16);
  },

  randomRoom() {
    const num = Math.floor(1000 + Math.random() * 9000);
    return `REELS-${num}`;
  },

  parseReelUrl(raw) {
    const txt = String(raw || '').trim();
    if (!txt) return null;
    const match = txt.match(/instagram\.com\/(?:([A-Za-z0-9._-]+)\/)?reels?\/([A-Za-z0-9_-]{5,30})/i);
    if (match) {
      const author = (match[1] && !['p', 'reel', 'reels', 'stories', 'explore'].includes(match[1].toLowerCase())) ? match[1] : '';
      const code = match[2];
      return {
        code,
        author,
        url: `https://www.instagram.com/reel/${code}/`,
        caption: ''
      };
    }
    if (/^[A-Za-z0-9_-]{5,30}$/.test(txt)) {
      return {
        code: txt,
        author: '',
        url: `https://www.instagram.com/reel/${txt}/`,
        caption: ''
      };
    }
    return null;
  },

  formatClock(sec) {
    const s = Math.max(0, Math.floor(sec));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  },

  formatDuration(sec) {
    const s = Math.max(0, Math.floor(sec));
    const m = Math.floor(s / 60);
    const r = s % 60;
    if (m === 0) return `${r}s`;
    return r === 0 ? `${m} min` : `${m}m ${r}s`;
  },

  escapeHtml(str) {
    return String(str || '')
      .replaceAll('&', '&amp;')
      .replaceAll('<', '&lt;')
      .replaceAll('>', '&gt;')
      .replaceAll('"', '&quot;')
      .replaceAll("'", '&#39;');
  },

  mountTenorEmbeds(containerIds) {
    // Load official Tenor embed.js once
    let existing = document.querySelector('script[src*="tenor.com/embed.js"]');
    if (existing) existing.remove();

    this.TENOR_GIFS.forEach((gif, idx) => {
      const el = document.getElementById(containerIds[idx]);
      if (!el) return;
      el.innerHTML = `<div class="tenor-gif-embed" data-postid="${gif.postId}" data-share-method="host" data-aspect-ratio="${gif.aspect}" data-width="100%">
        <a href="${gif.url}" target="_blank" rel="noopener noreferrer">${gif.title}</a>
      </div>`;
    });

    const script = document.createElement('script');
    script.async = true;
    script.src = 'https://tenor.com/embed.js';
    document.body.appendChild(script);
  }
};
