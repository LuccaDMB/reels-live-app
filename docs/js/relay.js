(() => {
  // Public HTTPS/WSS relay used for host <-> viewer JSON messages.
  // Unlike WebRTC/PeerJS (which needs working TURN servers and fails behind
  // NAT/CGNAT), every message travels over ordinary HTTPS/WSS on port 443.
  //
  // ntfy.sh (the main public server) blocks browser-origin POSTs from other
  // websites, so the web viewer cannot publish there. Its messages are
  // published to the public ntfy mirrors below instead, where CORS is open.
  // Every client subscribes/publishes on all servers; duplicate deliveries are
  // discarded by message id. Extensions can publish everywhere, so in practice:
  //   - host <-> extension viewers: primary ntfy.sh (+ mirrors as backup)
  //   - web viewer -> host: ntfy.adminforge.de / ntfy.mzte.de
  //   - host -> web viewer (state): ntfy.sh (web can subscribe via WSS)
  const SERVERS = [
    { http: 'https://ntfy.sh', ws: 'wss://ntfy.sh' },
    { http: 'https://ntfy.adminforge.de', ws: 'wss://ntfy.adminforge.de' },
    { http: 'https://ntfy.mzte.de', ws: 'wss://ntfy.mzte.de' }
  ];
  const TOPIC_PREFIX = 'reelslive-luccadmb-k7x2m9';
  const TOPICS = {
    inbox: `${TOPIC_PREFIX}-in`,
    state: `${TOPIC_PREFIX}-state`
  };
  const WATCHDOG_MS = 90000;
  const PUBLISH_TIMEOUT_MS = 8000;
  const MAX_SEEN_IDS = 600;

  function makeId() {
    return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
  }

  function createRelay(options = {}) {
    const subscribeTopic = options.subscribeTopic;
    const publishTopic = options.publishTopic;
    const onMessage = typeof options.onMessage === 'function' ? options.onMessage : () => {};
    const onStatus = typeof options.onStatus === 'function' ? options.onStatus : () => {};
    // Optional subset of server indexes to publish to (defaults to all).
    const publishIndexes = Array.isArray(options.publishIndexes) ? new Set(options.publishIndexes) : null;

    const seenIds = new Map(); // id -> timestamp (dedupe copies from multiple servers)
    let stopped = true;
    let anyConnected = false;

    function rememberId(id) {
      if (!id) return true;
      if (seenIds.has(id)) return false;
      seenIds.set(id, Date.now());
      if (seenIds.size > MAX_SEEN_IDS) {
        const oldest = seenIds.keys().next().value;
        seenIds.delete(oldest);
      }
      return true;
    }

    function updateAggregateConnected() {
      const nowConnected = links.some((l) => l.connected);
      if (nowConnected === anyConnected) return;
      anyConnected = nowConnected;
      if (!nowConnected) {
        try { onStatus(false); } catch {}
      }
    }

    function handleIncoming(payload) {
      if (!payload || typeof payload !== 'object') return;
      if (!rememberId(payload.id)) return;
      try { onMessage(payload); } catch {}
    }

    const links = SERVERS.map((server, index) => {
      const link = {
        index,
        server,
        ws: null,
        connected: false,
        stopped: true,
        reconnectTimer: null,
        watchdogTimer: null,
        retryDelay: 800
      };

      function armWatchdog() {
        clearTimeout(link.watchdogTimer);
        link.watchdogTimer = setTimeout(() => {
          if (link.ws) {
            try { link.ws.close(); } catch {}
          }
        }, WATCHDOG_MS);
      }

      function scheduleReconnect() {
        if (link.stopped) return;
        clearTimeout(link.reconnectTimer);
        const delay = link.retryDelay;
        link.retryDelay = Math.min(15000, Math.round(link.retryDelay * 1.7));
        link.reconnectTimer = setTimeout(() => connectLink(link), delay);
      }

      function connectLink(self) {
        if (self.stopped) return;
        clearTimeout(self.reconnectTimer);
        if (self.ws) {
          try { self.ws.close(); } catch {}
          self.ws = null;
        }
        let sock;
        try {
          sock = new WebSocket(`${self.server.ws}/${subscribeTopic}/ws`);
        } catch {
          scheduleReconnect();
          return;
        }
        self.ws = sock;
        armWatchdog();

        sock.onopen = () => {
          if (self.ws !== sock) return;
          self.retryDelay = 800;
          armWatchdog();
          self.connected = true;
          anyConnected = true;
          // Notify on every server that comes up: callers re-announce (hello/state).
          try { onStatus(true); } catch {}
        };

        sock.onmessage = (event) => {
          if (self.ws !== sock) return;
          armWatchdog();
          let envelope;
          try { envelope = JSON.parse(String(event.data)); } catch { return; }
          if (!envelope || envelope.event !== 'message' || typeof envelope.message !== 'string') return;
          let payload;
          try { payload = JSON.parse(envelope.message); } catch { return; }
          if (!payload || typeof payload !== 'object') return;
          handleIncoming(payload);
        };

        sock.onerror = () => {
          if (self.ws !== sock) return;
          try { sock.close(); } catch {}
        };

        sock.onclose = () => {
          if (self.ws !== sock) return;
          self.ws = null;
          self.connected = false;
          clearTimeout(self.watchdogTimer);
          updateAggregateConnected();
          scheduleReconnect();
        };
      }

      link.connect = () => connectLink(link);
      link.close = () => {
        clearTimeout(link.reconnectTimer);
        clearTimeout(link.watchdogTimer);
        if (link.ws) {
          try { link.ws.close(); } catch {}
          link.ws = null;
        }
        link.connected = false;
      };
      return link;
    });

    async function postTo(server, body) {
      const controller = new AbortController();
      const timer = setTimeout(() => controller.abort(), PUBLISH_TIMEOUT_MS);
      try {
        const res = await fetch(`${server.http}/${publishTopic}`, {
          method: 'POST',
          headers: { 'Cache': 'no', 'Content-Type': 'text/plain' },
          body,
          signal: controller.signal
        });
        return !!res && res.ok;
      } catch {
        return false;
      } finally {
        clearTimeout(timer);
      }
    }

    async function publish(payload) {
      if (!payload || typeof payload !== 'object') return false;
      const message = { ...payload };
      if (!message.id) message.id = makeId();
      const body = JSON.stringify(message);
      const targets = links.filter((l) => !publishIndexes || publishIndexes.has(l.index));
      const results = await Promise.allSettled(targets.map((l) => postTo(l.server, body)));
      return results.some((r) => r.status === 'fulfilled' && r.value === true);
    }

    return {
      start() {
        if (!stopped) return;
        stopped = false;
        links.forEach((l) => {
          l.stopped = false;
          l.connect();
        });
      },
      stop() {
        stopped = true;
        links.forEach((l) => {
          l.stopped = true;
          l.close();
        });
        updateAggregateConnected();
      },
      publish,
      isConnected: () => anyConnected
    };
  }

  window.ReelsRelay = { TOPICS, SERVERS, createRelay };
})();
