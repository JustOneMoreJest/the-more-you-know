// Nexus on-screen keyboard: a compact PC-style keyboard under the picture, so the iPhone keyboard
// (which can cover most of a sideways screen) is not needed. It sends through window.NexusKeys (nexus-input.js).
// Ctrl, Alt and Shift are one-shot: tap one, then the next key. Holding Backspace, Del or an arrow repeats it.
(function () {
  const osk = document.getElementById('osk');
  if (!osk || !window.NexusKeys) return;
  const K = window.NexusKeys;

  // [label, kind, value, size]; kind: c = character, k = named key, m = modifier, a = action.
  const ch = s => [...s].map(c => [c, 'c', c]);
  const ROWS = [
    [...ch('`1234567890-='), ['Back', 'k', 'Backspace', 'wide']],
    [['Tab', 'k', 'Tab', 'wide'], ...ch('qwertyuiop[]\\')],
    [['Esc', 'k', 'Escape', 'wide'], ...ch("asdfghjkl;'"), ['Enter', 'k', 'Enter', 'wide']],
    [['Shift', 'm', 'shift', 'wide'], ...ch('zxcvbnm,./'), ['\u2191', 'k', 'ArrowUp'], ['Del', 'k', 'Delete']],
    [['Ctrl', 'm', 'ctrl', 'wide'], ['Alt', 'm', 'alt', 'wide'], ['Space', 'c', ' ', 'xwide'], ['\u2190', 'k', 'ArrowLeft'], ['\u2193', 'k', 'ArrowDown'], ['\u2192', 'k', 'ArrowRight'],
      ['Phone', 'a', 'native', 'wide'], ['Close', 'a', 'close', 'wide']],
  ];
  const REPEAT = new Set(['Backspace', 'Delete', 'ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown']);
  const charKeys = [];

  function press(kind, value) {
    if (kind === 'c') K.char(value);
    else if (kind === 'k') K.key(value);
    else if (kind === 'm') K.toggleMod(value);
    else if (value === 'close') window.NexusKeyboard.set('none');
    else if (value === 'native') window.NexusKeyboard.set('native');
  }

  for (const row of ROWS) {
    const r = document.createElement('div');
    r.className = 'osk-row';
    for (const [label, kind, value, size] of row) {
      const b = document.createElement('button');
      b.type = 'button';
      b.className = 'osk-key' + (size ? ' ' + size : '');
      b.textContent = label;
      b.setAttribute('aria-label', kind === 'c' && value === ' ' ? 'Space' : label);
      if (kind === 'm') { b.dataset.mod = value; b.setAttribute('aria-pressed', 'false'); }
      if (kind === 'c' && value !== ' ') charKeys.push([b, value]);
      let timer = 0, interval = 0;
      const stop = () => { clearTimeout(timer); clearInterval(interval); };
      // Actions use click (not pointerdown) so iOS accepts focusing the phone keyboard from them.
      if (kind === 'a') b.addEventListener('click', () => press(kind, value));
      b.addEventListener('pointerdown', e => {
        e.preventDefault(); // no focus change, no text selection
        if (kind === 'a') return;
        press(kind, value);
        if (kind === 'k' && REPEAT.has(value)) timer = setTimeout(() => { interval = setInterval(() => press(kind, value), 70); }, 400);
      });
      ['pointerup', 'pointercancel', 'pointerleave'].forEach(t => b.addEventListener(t, stop));
      b.addEventListener('contextmenu', e => e.preventDefault());
      r.appendChild(b);
    }
    osk.appendChild(r);
  }

  // Show the shifted characters while Shift is on, and light the modifier keys that are waiting.
  function repaint() {
    const mods = K.mods();
    const shift = mods.has('shift') && !mods.has('ctrl') && !mods.has('alt');
    for (const [b, value] of charKeys) b.textContent = shift ? K.shifted(value) : value;
    osk.querySelectorAll('[data-mod]').forEach(b => b.setAttribute('aria-pressed', String(mods.has(b.dataset.mod))));
  }
  window.addEventListener('nexus-mods', repaint);
  repaint();
})();
