window.ReelsWeb = {
  HOST_PEER_ID: 'reelslive-luccadmb-main',

  formatClock(sec) {
    const s = Math.max(0, Math.floor(sec));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  }
};
