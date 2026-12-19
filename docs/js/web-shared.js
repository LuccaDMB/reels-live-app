window.ReelsWeb = {
  HOST_PEER_ID: 'reelslive-luccadmb-main',
  PAUSE_VIDEO_ID: 'q1X43lcU7Ck',
  PAUSE_VIDEO_URL: 'https://www.youtube.com/watch?v=q1X43lcU7Ck',
  PAUSE_TEXT: 'PAUSA NOS REELS!!!',
  TENOR_GIFS: [
    {
      key: 'gem-alarm',
      title: 'GEM ALARM',
      directUrl: './assets/gem-alarm.gif',
      fallbackUrl: 'https://media1.tenor.com/m/xXQrcrH2WyQAAAAC/gem-alarm-gem.gif',
      url: 'https://tenor.com/view/gem-alarm-gem-gemson-gapejak-wholesome-soyjak-gif-27193685'
    },
    {
      key: 'gem-alert',
      title: 'GEM ALERT',
      directUrl: './assets/gem-alert.gif',
      fallbackUrl: 'https://media1.tenor.com/m/-KUiw10PmTgAAAAC/gem-alert.gif',
      url: 'https://tenor.com/pt-BR/view/gem-alert-gif-17916764915038656824'
    }
  ],

  formatClock(sec) {
    const s = Math.max(0, Math.floor(sec));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  },

  mountDirectGifs(containerIds) {
    this.TENOR_GIFS.forEach((gif, idx) => {
      const el = document.getElementById(containerIds[idx]);
      if (!el) return;
      el.innerHTML = `<img src="${gif.directUrl}" alt="${gif.title}" style="width:100%;height:100%;object-fit:contain;display:block;" />`;
      const img = el.querySelector('img');
      if (img && gif.fallbackUrl) {
        img.addEventListener('error', () => {
          if (img.dataset.fallbackUsed) return;
          img.dataset.fallbackUsed = '1';
          img.src = gif.fallbackUrl;
        });
      }
    });
  }
};
