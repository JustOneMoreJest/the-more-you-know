// Nexus touch input: turns finger gestures on the video into mouse commands (trackpad style).
//   one finger drag      move the pointer         tap                  left click
//   two-finger tap       right click              two-finger drag      scroll
//   tap, then touch+drag hold left button (drag)   Scroll button: one-finger drag scrolls instead
// Commands go out through window.nexusSend (nexus-connection.js). Pointer movement is sent relative to
// the current position, in video pixels; the PC scales it to its real screen.
(function () {
  const $ = id => document.getElementById(id);
  const stage = $('stage'), canvas = $('screen'), btn = $('btn-mouse'), scrollBtn = $('btn-scroll');
  const GAIN = 1.6, TAP_MS = 250, TAP_SLOP = 10, DRAG_WINDOW_MS = 300, PX_PER_NOTCH = 40;
  let enabled = true, scrollMode = false, mode = 'idle'; // idle | one | two | drag
  let sx = 0, sy = 0, lx = 0, ly = 0, startT = 0, moved = false, lastTapEnd = 0, armedDrag = false, held = false;
  let pendX = 0, pendY = 0, scrollAcc = 0, raf = 0;

  const send = o => window.nexusSend && window.nexusSend({ type: 'input', ...o });

  function pixelsPerTouchPx() {
    const r = canvas.getBoundingClientRect();
    return r.width > 0 ? canvas.width / r.width : 1;
  }

  function flush() {
    raf = 0;
    const dx = Math.max(-2000, Math.min(2000, Math.round(pendX))), dy = Math.max(-2000, Math.min(2000, Math.round(pendY)));
    pendX -= dx; pendY -= dy;
    if (dx || dy) send({ kind: 'move', dx, dy });
  }
  function queueMove(dx, dy) {
    pendX += dx; pendY += dy;
    if (!raf) raf = requestAnimationFrame(flush);
  }

  function click(button) {
    send({ kind: 'button', button, state: 'down' });
    send({ kind: 'button', button, state: 'up' });
  }
  function releaseHeld() { if (held) { held = false; send({ kind: 'button', button: 'left', state: 'up' }); } }

  const mid = t => [(t[0].clientX + t[1].clientX) / 2, (t[0].clientY + t[1].clientY) / 2];

  stage.addEventListener('touchstart', e => {
    if (!enabled) return;
    e.preventDefault();
    const now = performance.now();
    if (e.touches.length === 1) {
      mode = 'one'; moved = false; startT = now; scrollAcc = 0;
      sx = lx = e.touches[0].clientX; sy = ly = e.touches[0].clientY;
      armedDrag = now - lastTapEnd < DRAG_WINDOW_MS;
    } else if (e.touches.length === 2) {
      releaseHeld();
      mode = 'two'; moved = false; startT = now; scrollAcc = 0; armedDrag = false;
      [lx, ly] = mid(e.touches); sx = lx; sy = ly;
    }
  }, { passive: false });

  stage.addEventListener('touchmove', e => {
    if (!enabled || mode === 'idle') return;
    e.preventDefault();
    if (mode === 'two' && e.touches.length >= 2) {
      const [x, y] = mid(e.touches);
      if (Math.hypot(x - sx, y - sy) > TAP_SLOP) moved = true;
      scrollAcc += y - ly;
      const notches = Math.trunc(scrollAcc / PX_PER_NOTCH);
      if (notches) { scrollAcc -= notches * PX_PER_NOTCH; send({ kind: 'wheel', notches: Math.max(-20, Math.min(20, notches)) }); }
      lx = x; ly = y;
    } else if ((mode === 'one' || mode === 'drag') && e.touches.length === 1) {
      const t = e.touches[0];
      if (Math.hypot(t.clientX - sx, t.clientY - sy) > TAP_SLOP) moved = true;
      if (mode === 'one' && moved && armedDrag && !scrollMode) { mode = 'drag'; held = true; send({ kind: 'button', button: 'left', state: 'down' }); }
      if (moved && scrollMode) {
        scrollAcc += t.clientY - ly;
        const notches = Math.trunc(scrollAcc / PX_PER_NOTCH);
        if (notches) { scrollAcc -= notches * PX_PER_NOTCH; send({ kind: 'wheel', notches: Math.max(-20, Math.min(20, notches)) }); }
      } else if (moved) {
        const k = GAIN * pixelsPerTouchPx();
        queueMove((t.clientX - lx) * k, (t.clientY - ly) * k);
      }
      lx = t.clientX; ly = t.clientY;
    }
  }, { passive: false });

  function end(e) {
    if (!enabled) return;
    e.preventDefault();
    const now = performance.now();
    if (e.touches.length > 0) return;
    if (mode === 'drag') releaseHeld();
    else if (mode === 'one' && !moved && now - startT < TAP_MS) { click('left'); lastTapEnd = now; }
    else if (mode === 'two' && !moved && now - startT < TAP_MS) click('right');
    mode = 'idle';
  }
  stage.addEventListener('touchend', end, { passive: false });
  stage.addEventListener('touchcancel', e => { if (enabled) { releaseHeld(); mode = 'idle'; } }, { passive: false });

  // Keyboard: the hidden text box (opened by the Keyboard button) turns typing into text/key commands.
  const kb = $('keyboard-input');
  const KEYS = { Backspace: 1, Enter: 1, Tab: 1, Escape: 1, Delete: 1, ArrowLeft: 1, ArrowRight: 1, ArrowUp: 1, ArrowDown: 1, Home: 1, End: 1 };
  // Ctrl/Alt/Shift are one-shot: tap one, then the next key (typed or a button) goes out as a shortcut.
  const activeMods = new Set();
  const modButtons = [...document.querySelectorAll('.kb-key[data-mod]')];
  const refreshMods = () => { modButtons.forEach(b => b.setAttribute('aria-pressed', String(activeMods.has(b.dataset.mod)))); window.dispatchEvent(new Event('nexus-mods')); };
  const takeMods = () => { const m = [...activeMods]; activeMods.clear(); refreshMods(); return m; };
  const sendKey = (key, mods) => send(mods && mods.length ? { kind: 'key', key, mods } : { kind: 'key', key });
  const sendText = text => {
    const chars = Array.from(text.replace(/[\u0000-\u001f\u007f-\u009f]/g, '')); // by code point, so emoji are never split
    if (activeMods.size && chars.length && /^[A-Za-z0-9]$/.test(chars[0])) { sendKey(chars[0], takeMods()); chars.shift(); }
    else if (activeMods.size) takeMods(); // a modifier can't apply to this character; don't leave it stuck on
    for (let i = 0; i < chars.length; i += 16) send({ kind: 'text', text: chars.slice(i, i + 16).join('') });
  };
  kb.addEventListener('keydown', e => {
    if (KEYS[e.key]) { e.preventDefault(); sendKey(e.key, takeMods()); }
  });
  kb.addEventListener('input', e => {
    if (e.inputType === 'insertLineBreak') sendKey('Enter', takeMods());
    else if (e.inputType === 'deleteContentBackward') sendKey('Backspace', takeMods());
    else if (e.inputType && e.inputType.startsWith('insert') && e.data) sendText(e.data);
    kb.value = '';
  });
  document.querySelectorAll('.kb-key').forEach(b => {
    if (b.dataset.mod) b.onclick = () => { activeMods.has(b.dataset.mod) ? activeMods.delete(b.dataset.mod) : activeMods.add(b.dataset.mod); refreshMods(); };
    else if (b.dataset.combo) b.onclick = () => sendKey(b.dataset.combo, ['ctrl', ...takeMods().filter(m => m !== 'ctrl')]);
    else b.onclick = () => sendKey(b.dataset.key, takeMods());
  });
  window.NexusInputClearMods = () => { activeMods.clear(); refreshMods(); window.dispatchEvent(new Event('nexus-mods')); };

  // Used by the on-page keyboard (nexus-osk.js).
  const SHIFTED = { '`': '~', '1': '!', '2': '@', '3': '#', '4': '$', '5': '%', '6': '^', '7': '&', '8': '*', '9': '(', '0': ')', '-': '_', '=': '+', '[': '{', ']': '}', '\\': '|', ';': ':', "'": '"', ',': '<', '.': '>', '/': '?' };
  window.NexusKeys = {
    shifted: c => SHIFTED[c] || c.toUpperCase(),
    mods: () => activeMods,
    toggleMod(m) { activeMods.has(m) ? activeMods.delete(m) : activeMods.add(m); refreshMods(); window.dispatchEvent(new Event('nexus-mods')); },
    key(name) { sendKey(name, takeMods()); window.dispatchEvent(new Event('nexus-mods')); },
    // A printable character. With Ctrl/Alt it becomes a shortcut (letters and digits only); Shift gives the shifted character.
    char(c) {
      const hasCtrlAlt = activeMods.has('ctrl') || activeMods.has('alt');
      if (hasCtrlAlt) {
        if (c === ' ') sendKey('Space', takeMods());
        else if (/^[A-Za-z0-9]$/.test(c)) sendKey(c.toLowerCase(), takeMods());
        else takeMods();
      } else {
        const text = activeMods.has('shift') ? window.NexusKeys.shifted(c) : c;
        takeMods();
        send({ kind: 'text', text });
      }
      window.dispatchEvent(new Event('nexus-mods'));
    },
  };

  function apply() {
    stage.classList.toggle('mouse', enabled);
    btn.setAttribute('aria-pressed', String(enabled));
    if (!enabled) releaseHeld();
  }
  btn.onclick = () => { enabled = !enabled; apply(); };
  scrollBtn.onclick = () => { scrollMode = !scrollMode; scrollBtn.setAttribute('aria-pressed', String(scrollMode)); };
  apply();

  window.NexusInput = {
    // Called on every new sign-in so a past "input off" answer doesn't stick after the PC setting changes.
    reset() { enabled = true; btn.disabled = false; btn.title = ''; apply(); },
    unavailable() { enabled = false; apply(); btn.disabled = true; btn.title = 'The PC has remote input turned off.'; },
  };
})();
