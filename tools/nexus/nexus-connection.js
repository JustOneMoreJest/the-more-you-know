// Nexus connection: pairing, sign-in and live video (and sending mouse input).
// Talks to the companion at wss://<host>/ws. The device secret is kept in this browser's localStorage;
// it is never displayed or logged. Video is H.264 decoded with WebCodecs and drawn on a canvas.
(function () {
  const $ = id => document.getElementById(id);
  const KEY = 'nexus-device', LEGACY_KEY = 'nexus-test-device', HOST_KEY = 'nexus-host';
  const HOST_RE = /^[A-Za-z0-9.\-]+(:\d{1,5})?$/;
  const ERRORS = {
    WrongCode: "That code didn't match. Check the code on the PC and try again.",
    NoActiveCode: 'The PC has no active code. Type pair in the companion window for a new one.',
    Expired: 'That code expired. Type pair on the PC for a new one.',
    TooManyAttempts: 'Too many wrong tries. Type pair on the PC for a new code.',
    Unauthorized: 'The PC no longer trusts this phone. Pair again.',
    VideoUnavailable: 'The PC has video turned off (check the companion settings and ffmpeg).',
    VideoFailed: 'The PC could not start the video encoder.',
    VideoEnded: 'The PC stopped sending video. Tap Reconnect.',
  };

  const canvas = $('screen'), cx = canvas.getContext('2d'), surface = $('surface');
  let ws = null, decoder = null, configuring = false, gotKey = false, frames = 0, live = false, closing = false;

  const readSaved = () => {
    for (const k of [KEY, LEGACY_KEY]) {
      try { const s = JSON.parse(localStorage.getItem(k) || 'null'); if (s && s.secret) return s; } catch { /* ignore */ }
    }
    return null;
  };
  const setStatus = t => { $('status').textContent = t; };
  const message = t => { $('connect-msg').textContent = t || ''; };

  function showPanel(msg) {
    $('connect').hidden = false;
    $('stage').hidden = true;
    surface.classList.remove('live');
    $('btn-disconnect').disabled = true;
    $('btn-connect').disabled = false;
    $('btn-pair').disabled = false;
    $('btn-connect').textContent = live || msg ? 'Reconnect' : 'Connect';
    $('btn-forget').hidden = !readSaved();
    $('pair-box').open = !readSaved();
    setStatus('Not connected');
    message(msg);
  }

  function resetVideo() {
    try { decoder && decoder.state !== 'closed' && decoder.close(); } catch { /* already closed */ }
    decoder = null; configuring = false; gotKey = false; frames = 0;
    surface.classList.remove('live');
  }

  // The codec string comes from the stream's own SPS so it always matches the encoder's output.
  function codecFromKeyframe(u8) {
    for (let i = 1; i + 7 < u8.length; i++)
      if (u8[i] === 0 && u8[i + 1] === 0 && u8[i + 2] === 1 && (u8[i + 3] & 0x1f) === 7)
        return 'avc1.' + [u8[i + 4], u8[i + 5], u8[i + 6]].map(x => x.toString(16).padStart(2, '0')).join('');
    return null;
  }

  async function makeDecoder(codec) {
    const config = { codec, optimizeForLatency: true };
    const support = await VideoDecoder.isConfigSupported(config).catch(() => ({ supported: false }));
    if (!support.supported) return null;
    const d = new VideoDecoder({
      output: f => {
        if (canvas.width !== f.displayWidth || canvas.height !== f.displayHeight) { canvas.width = f.displayWidth; canvas.height = f.displayHeight; }
        cx.drawImage(f, 0, 0);
        f.close();
        if (!live) { live = true; surface.classList.add('live'); setStatus('Live'); }
      },
      // After a decoder error, start over at the next keyframe (the PC sends one every couple of seconds).
      error: () => { decoder = null; gotKey = false; }
    });
    d.configure(config);
    return d;
  }

  async function onFrame(buf) {
    const u8 = new Uint8Array(buf), key = u8[0] === 1;
    if (!decoder) {
      if (!key || configuring) return;
      configuring = true;
      const codec = codecFromKeyframe(u8);
      decoder = codec && await makeDecoder(codec);
      configuring = false;
      if (!decoder) { message("This browser can't decode the video."); return; }
    }
    if (decoder.state !== 'configured') return;
    if (!gotKey && !key) return;
    gotKey = true;
    frames++;
    try { decoder.decode(new EncodedVideoChunk({ type: key ? 'key' : 'delta', timestamp: frames * 33333, data: u8.subarray(1) })); }
    catch { gotKey = false; }
  }

  // Used by nexus-input.js. Returns false when there is no open connection.
  window.nexusSend = obj => {
    if (!ws || ws.readyState !== WebSocket.OPEN) return false;
    ws.send(JSON.stringify(obj));
    return true;
  };

  function enterSession() {
    if (window.NexusInput) window.NexusInput.reset();
    $('connect').hidden = true;
    $('stage').hidden = false;
    $('btn-disconnect').disabled = false;
    setStatus('Starting video…');
    ws.send(JSON.stringify({ type: 'video', action: 'start' }));
  }

  function connect(firstMessage) {
    if (ws) return;
    const host = $('host').value.trim();
    if (!HOST_RE.test(host)) { message("That address doesn't look right. It should look like mypc.tail1234.ts.net:8443"); return; }
    if (!('VideoDecoder' in window)) { message("This browser can't play the video (it needs a recent iOS)."); return; }
    localStorage.setItem(HOST_KEY, host);
    message('');
    setStatus('Connecting…');
    $('btn-connect').disabled = true;
    $('btn-pair').disabled = true;
    live = false; closing = false;
    let socket;
    try { socket = ws = new WebSocket('wss://' + host + '/ws'); }
    catch { ws = null; showPanel('Could not start the connection.'); return; }
    let opened = false, failure = null;
    socket.binaryType = 'arraybuffer';
    socket.onopen = () => { opened = true; socket.send(JSON.stringify(firstMessage())); };
    socket.onmessage = e => {
      if (typeof e.data !== 'string') {
        // Audio frames start with 0x02; video frames start with 0 or 1.
        if (new Uint8Array(e.data, 0, 1)[0] === 2) return window.NexusAudio && window.NexusAudio.frame(e.data);
        return onFrame(e.data);
      }
      let m; try { m = JSON.parse(e.data); } catch { return; }
      if (m.type === 'paired') {
        localStorage.setItem(KEY, JSON.stringify({ deviceId: m.deviceId, secret: m.secret }));
        enterSession();
      } else if (m.type === 'ready') enterSession();
      else if (m.type === 'error') failure = ERRORS[m.reason] || 'The PC refused the connection.';
      else if (m.type === 'cursor') { if (window.NexusView && Number.isFinite(m.x) && Number.isFinite(m.y)) window.NexusView.cursor(m.x, m.y, canvas.width, typeof m.shape === 'string' ? m.shape : 'arrow', Number.isFinite(m.size) && m.size > 0 ? m.size : 32); }
      else if (m.type === 'input') { if (m.state === 'unavailable') window.NexusInput && window.NexusInput.unavailable(); }
      else if (m.type === 'audio') { if (window.NexusAudio) window.NexusAudio.message(m); }
      else if (m.type === 'video') {
        if (m.state === 'started') setStatus(live ? 'Live' : 'Waiting for video…');
        else if (m.state === 'error') { failure = ERRORS[m.reason] || 'Video error.'; resetVideo(); }
      }
    };
    socket.onclose = ev => {
      const wasLive = $('connect').hidden;
      ws = null; resetVideo(); if (window.NexusAudio) window.NexusAudio.close();
      if (failure) return showPanel(failure);
      if (closing) return showPanel('');
      if (!opened) return showPanel("Couldn't reach the PC. Check that Tailscale is on, the companion is running, and the address is right.");
      if (ev.reason === 'Disconnected by the PC') return showPanel('The PC disconnected this phone.');
      showPanel(wasLive ? 'Connection lost.' : 'The PC closed the connection.');
    };
    // Browsers hide the reason for socket errors; onclose reports a friendly message instead.
    socket.onerror = () => {};
  }

  $('btn-connect').onclick = () => {
    const saved = readSaved();
    if (!saved) { $('pair-box').open = true; message('Pair this phone first (see below).'); return; }
    connect(() => ({ type: 'auth', secret: saved.secret }));
  };
  $('btn-pair').onclick = () => {
    const code = $('code').value.trim(), name = $('devname').value.trim() || 'My iPhone';
    if (!/^\d{4}-?\d{4}$/.test(code)) { message('Enter the 8-digit code shown on the PC.'); return; }
    connect(() => ({ type: 'pair', code, name }));
  };
  $('btn-disconnect').onclick = () => { closing = true; if (ws) ws.close(1000, 'Closed'); };
  $('btn-forget').onclick = () => {
    localStorage.removeItem(KEY); localStorage.removeItem(LEGACY_KEY);
    showPanel('Pairing removed from this phone. Also run revoke on the PC to remove it there.');
  };

  $('host').value = localStorage.getItem(HOST_KEY) || '';
  showPanel('');
})();
