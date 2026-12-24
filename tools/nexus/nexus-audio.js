// Nexus audio: plays the PC's sound on the phone. One source, chosen in the Sound panel.
// Frames from the companion are [0x02][u32 seq LE][Opus packet]; they are decoded with WebCodecs and scheduled with Web Audio.
(function () {
  const $ = id => document.getElementById(id);
  const MARKER = 2, TARGET = 0.15, MAX_AHEAD = 0.6;
  const ERRORS = {
    AudioUnavailable: 'The PC has audio turned off or unavailable.',
    DeviceNotFound: 'That sound source is no longer available. Pick another.',
    AudioFailed: 'The PC could not start capturing that sound.',
    AudioEnded: 'The PC stopped sending sound.',
  };
  const panel = $('sound-panel'), btn = $('btn-sound');
  let ctx = null, gain = null, decoder = null, nextTime = 0, firstSeq = null, listening = false, devices = [];

  const note = t => { $('sound-msg').textContent = t || ''; };
  const supported = 'AudioDecoder' in window && !!(window.AudioContext || window.webkitAudioContext);

  function render() {
    btn.setAttribute('aria-pressed', String(listening));
    $('btn-listen').textContent = listening ? 'Stop listening' : 'Listen on this phone';
    $('sound-muted').hidden = !(listening && !$('out-pc').checked);
  }

  function fillSources() {
    const sel = $('sound-source'), keep = sel.value;
    sel.textContent = '';
    const add = (value, text) => { const o = document.createElement('option'); o.value = value; o.textContent = text; sel.appendChild(o); };
    add('', 'PC sound (default speakers)');
    for (const d of devices) {
      if (typeof d.id !== 'string' || typeof d.name !== 'string') continue;
      if (d.kind === 'output') add(d.id, d.name + ' (PC sound)');
      else if (d.kind === 'input') add(d.id, d.name + ' (microphone)');
    }
    sel.value = [...sel.options].some(o => o.value === keep) ? keep : '';
  }

  function teardown() {
    listening = false;
    try { decoder && decoder.state !== 'closed' && decoder.close(); } catch { /* already closed */ }
    try { ctx && ctx.close(); } catch { /* already closed */ }
    decoder = null; ctx = null; gain = null; nextTime = 0; firstSeq = null;
    render();
  }

  function play(data) {
    if (!ctx) { data.close(); return; }
    const n = data.numberOfFrames, buf = ctx.createBuffer(2, n, 48000);
    for (let c = 0; c < 2; c++) {
      const a = new Float32Array(n);
      data.copyTo(a, { planeIndex: Math.min(c, data.numberOfChannels - 1), format: 'f32-planar' });
      buf.copyToChannel(a, c);
    }
    data.close();
    const src = ctx.createBufferSource();
    src.buffer = buf; src.connect(gain);
    const now = ctx.currentTime;
    if (nextTime < now) nextTime = now + TARGET;
    if (nextTime > now + MAX_AHEAD) return; // clock drift: skip this frame
    src.start(nextTime);
    nextTime += n / 48000;
  }

  // Must run inside a tap so iOS lets the sound play.
  async function startPlayback() {
    if ('audioSession' in navigator) { try { navigator.audioSession.type = 'playback'; } catch { /* optional */ } } // keeps sound on in Silent Mode
    const AC = window.AudioContext || window.webkitAudioContext;
    ctx = new AC({ sampleRate: 48000, latencyHint: 'interactive' });
    await ctx.resume();
    gain = ctx.createGain();
    gain.gain.value = +$('sound-vol').value;
    gain.connect(ctx.destination);
    const cfg = { codec: 'opus', sampleRate: 48000, numberOfChannels: 2 };
    const sup = await AudioDecoder.isConfigSupported(cfg).catch(() => ({ supported: false }));
    if (!sup.supported) throw new Error('unsupported');
    decoder = new AudioDecoder({ output: play, error: () => { /* the next start recovers */ } });
    decoder.configure(cfg);
  }

  async function listen() {
    note('');
    if (!supported) { note("This browser can't play the PC's sound (it needs a recent iOS)."); return; }
    if (!$('out-pc').checked && !$('out-phone').checked) { note('Turn on at least one output.'); return; }
    try {
      if (!listening) { await startPlayback(); listening = true; }
    } catch { teardown(); note("Couldn't start sound on this phone."); return; }
    firstSeq = null; nextTime = 0;
    const dev = $('sound-source').value;
    if (!window.nexusSend({ type: 'audio', action: 'start', device: dev || null, pc: $('out-pc').checked })) { teardown(); note('Not connected.'); return; }
    render();
  }

  function stopListening(tellPc) {
    if (tellPc && window.nexusSend) window.nexusSend({ type: 'audio', action: 'stop' });
    teardown();
  }

  // Outputs: PC only means nothing is streamed; the phone is silent and the PC plays normally.
  function outputsChanged(changed) {
    const pc = $('out-pc'), ph = $('out-phone');
    if (!pc.checked && !ph.checked) { changed.checked = true; note('At least one output must stay on.'); return; }
    note('');
    if (!ph.checked) { if (listening) stopListening(true); }
    else if (listening) listen();
    render();
  }

  window.NexusAudio = {
    open() { if (window.nexusSend) window.nexusSend({ type: 'audio', action: 'list' }); },
    frame(buf) {
      const u8 = new Uint8Array(buf);
      if (!listening || !decoder || decoder.state !== 'configured' || u8.length < 6 || u8[0] !== MARKER) return;
      const seq = new DataView(buf).getUint32(1, true);
      if (firstSeq === null) firstSeq = seq;
      try { decoder.decode(new EncodedAudioChunk({ type: 'key', timestamp: ((seq - firstSeq) >>> 0) * 20000, duration: 20000, data: u8.subarray(5) })); }
      catch { /* skip a bad packet */ }
    },
    message(m) {
      if (m.state === 'devices' && Array.isArray(m.devices)) { devices = m.devices; fillSources(); }
      else if (m.state === 'error') { teardown(); note(ERRORS[m.reason] || 'Sound error.'); }
      else if (m.state === 'stopped') { if (listening) teardown(); }
    },
    close() { teardown(); panel.hidden = true; btn.setAttribute('aria-expanded', 'false'); note(''); },
  };

  btn.onclick = () => {
    panel.hidden = !panel.hidden;
    btn.setAttribute('aria-expanded', String(!panel.hidden));
    if (!panel.hidden) window.NexusAudio.open();
  };
  $('btn-listen').onclick = () => { if (listening) stopListening(true); else listen(); };
  $('sound-source').onchange = () => { if (listening) listen(); };
  $('out-pc').onchange = e => outputsChanged(e.target);
  $('out-phone').onchange = e => outputsChanged(e.target);
  $('sound-vol').oninput = () => { if (gain) gain.gain.value = +$('sound-vol').value; };
  $('btn-vol-reset').onclick = () => { $('sound-vol').value = 1; if (gain) gain.gain.value = 1; };
  fillSources();
  render();
})();
