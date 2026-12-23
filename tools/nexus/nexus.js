// Nexus interface: layout and view controls. Networking is in nexus-connection.js; touch-to-mouse is in nexus-input.js.
// The surface shows the remote desktop scaled to REMOTE_W x REMOTE_H pixels.
(function () {
  const $ = id => document.getElementById(id);
  const stage = $('stage');
  const sizer = $('sizer');
  const surface = $('surface');
  const toolbar = $('toolbar');
  const pointer = $('pointer');
  const REMOTE_W = 1920, REMOTE_H = 1080;
  const MAX_ZOOM = 4, STEP = 1.25;
  let lastCursor = null;
  let zoom = 1; // multiple of the "fit" size; 1 means the whole desktop is visible

  function setPressed(btn, on) { btn.setAttribute('aria-pressed', String(on)); }

  function layout() {
    const fitScale = Math.min(stage.clientWidth / REMOTE_W, stage.clientHeight / REMOTE_H);
    const scale = fitScale * zoom;
    surface.style.width = REMOTE_W + 'px';
    surface.style.height = REMOTE_H + 'px';
    surface.style.transform = `scale(${scale})`;
    sizer.style.width = Math.max(REMOTE_W * scale, stage.clientWidth) + 'px';
    sizer.style.height = Math.max(REMOTE_H * scale, stage.clientHeight) + 'px';
    surface.style.left = Math.max(0, (stage.clientWidth - REMOTE_W * scale) / 2) + 'px';
    surface.style.top = Math.max(0, (stage.clientHeight - REMOTE_H * scale) / 2) + 'px';
    drawPointer();
    const isFit = zoom === 1;
    setPressed($('btn-fit'), isFit);
    $('zoom-label').textContent = isFit ? 'Fit' : Math.round(zoom * 100) + '%';
    $('btn-zoom-out').disabled = zoom <= 1;
    $('btn-zoom-in').disabled = zoom >= MAX_ZOOM;
  }

  // The PC reports where its pointer is; drawing it here makes movement show instantly and keeps it a constant size on screen.
  let pointerOn = true;
  function drawPointer() {
    const scale = Math.min(stage.clientWidth / REMOTE_W, stage.clientHeight / REMOTE_H) * zoom;
    if (!pointerOn || !lastCursor || !scale) { pointer.setAttribute('hidden', ''); return; }
    const k = REMOTE_W / lastCursor.w;
    pointer.style.transform = `translate(${lastCursor.x * k}px, ${lastCursor.y * k}px) scale(${1.4 / scale})`;
    pointer.removeAttribute('hidden');
  }

  function setZoom(z) {
    // Zoom around the middle of what is currently on screen.
    const oldScale = zoom;
    const cx = (stage.scrollLeft + stage.clientWidth / 2) / oldScale;
    const cy = (stage.scrollTop + stage.clientHeight / 2) / oldScale;
    zoom = Math.min(MAX_ZOOM, Math.max(1, z));
    layout();
    stage.scrollLeft = cx * zoom - stage.clientWidth / 2;
    stage.scrollTop = cy * zoom - stage.clientHeight / 2;
  }

  // Sideways with the keyboard open there is little height. The picture is then enlarged and follows the PC pointer
  // (the companion reports its position), so what you are typing into stays in view. Zoom is restored afterwards.
  let followZoom = null; // followZoom holds the zoom to restore
  const following = () => document.body.classList.contains('kb-open') && matchMedia('(orientation: landscape)').matches;
  function showCursor() {
    if (!lastCursor) return;
    const fitScale = Math.min(stage.clientWidth / REMOTE_W, stage.clientHeight / REMOTE_H);
    const scale = fitScale * zoom, k = REMOTE_W / lastCursor.w;
    stage.scrollLeft = lastCursor.x * k * scale - stage.clientWidth / 2;
    stage.scrollTop = lastCursor.y * k * scale - stage.clientHeight / 2;
  }
  function syncFollow() {
    if (following()) {
      if (followZoom === null) followZoom = zoom;
      const fitScale = Math.min(stage.clientWidth / REMOTE_W, stage.clientHeight / REMOTE_H);
      zoom = Math.min(MAX_ZOOM, Math.max(1, 2 * (stage.clientWidth / REMOTE_W) / fitScale));
      layout(); showCursor();
    } else if (followZoom !== null) {
      zoom = followZoom; followZoom = null; layout();
      if (zoom === 1) stage.scrollTo(0, 0);
    }
  }
  window.NexusView = {
    cursor(x, y, w) { lastCursor = { x, y, w }; drawPointer(); if (following()) showCursor(); },
    sync: syncFollow,
  };
  new MutationObserver(() => setTimeout(syncFollow, 350)).observe(document.body, { attributes: true, attributeFilter: ['class'] });
  window.addEventListener('orientationchange', () => setTimeout(syncFollow, 400));

  $('btn-pointer').onclick = e => { pointerOn = !pointerOn; setPressed(e.currentTarget, pointerOn); drawPointer(); };
  $('btn-fit').onclick = () => { setZoom(1); stage.scrollTo(0, 0); };
  $('btn-zoom-in').onclick = () => setZoom(zoom * STEP);
  $('btn-zoom-out').onclick = () => setZoom(zoom / STEP);

  // Keyboard modes: 'none', 'osk' (our own on-page keyboard, nexus-osk.js) or 'native' (the iPhone keyboard).
  function setKeyboard(mode) {
    const input = $('keyboard-input'), native = mode === 'native';
    document.body.classList.toggle('kb-open', mode !== 'none');
    document.body.classList.toggle('osk-open', mode === 'osk');
    $('osk').hidden = mode !== 'osk';
    input.hidden = !native;
    if (native) input.focus(); else input.blur();
    setPressed($('btn-keyboard'), mode !== 'none');
    if (mode === 'none' && window.NexusInputClearMods) window.NexusInputClearMods();
  }
  window.NexusKeyboard = { set: setKeyboard };
  $('btn-keyboard').onclick = e => setKeyboard(e.currentTarget.getAttribute('aria-pressed') === 'true' ? 'none' : 'osk');

  // iOS buttons don't take focus, so tapping elsewhere would leave the phone keyboard open; close it.
  function closeKeyboard() {
    if ($('keyboard-input').hidden) return;
    setKeyboard('none');
  }
  document.addEventListener('pointerdown', e => {
    if (e.target.closest('#btn-keyboard, #keyboard-input, .kb-key')) return;
    // Sideways the picture is the only way to move the pointer while typing, so touching it keeps the keyboard open.
    if (e.target.closest('#stage') && matchMedia('(orientation: landscape)').matches) return;
    closeKeyboard();
  });
  // Tapping an extra-key button makes iOS drop focus from the hidden box; that must not close the keyboard.
  let keepKeyboardUntil = 0;
  document.querySelectorAll('.kb-key').forEach(b => {
    const keep = () => { keepKeyboardUntil = performance.now() + 600; };
    b.addEventListener('pointerdown', keep);
    b.addEventListener('touchstart', keep, { passive: true });
    b.addEventListener('mousedown', e => e.preventDefault());
  });
  $('keyboard-input').addEventListener('blur', () => {
    if (performance.now() < keepKeyboardUntil) { $('keyboard-input').focus(); return; }
    closeKeyboard();
  });

  // iOS draws the keyboard over the page. Shrink the page to the visible area while it is open so the
  // toolbar (and its Keyboard button) stays above the keyboard and you can always tap out.
  function fitToVisible() {
    const vv = window.visualViewport;
    if (!vv) return;
    const open = !$('keyboard-input').hidden && vv.height < window.innerHeight - 100;
    document.body.style.height = open ? vv.height + 'px' : '';
    if (open) window.scrollTo(0, 0);
  }
  if (window.visualViewport) {
    window.visualViewport.addEventListener('resize', fitToVisible);
    window.visualViewport.addEventListener('scroll', fitToVisible);
  }
  $('btn-keyboard').addEventListener('click', () => setTimeout(fitToVisible, 300));

  $('toolbar-toggle').onclick = e => {
    const collapsed = toolbar.classList.toggle('collapsed');
    e.currentTarget.setAttribute('aria-expanded', String(!collapsed));
    e.currentTarget.textContent = collapsed ? 'Show controls' : 'Hide controls';
  };

  // Backup for iOS page zoom on quick repeat taps.
  document.addEventListener('dblclick', e => e.preventDefault());

  new ResizeObserver(layout).observe(stage);
  layout();
})();
