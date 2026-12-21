// Nexus interface shell: layout and controls only. No networking, no remote input.
// The controls change the preview surface so the layout and touch targets can be reviewed.
(function () {
  const $ = id => document.getElementById(id);
  const surface = $('surface');
  const toolbar = $('toolbar');
  let zoom = 1;
  const MIN = 0.5, MAX = 4, STEP = 0.25;

  function setPressed(btn, on) { btn.setAttribute('aria-pressed', String(on)); }

  function applyZoom() {
    const fit = surface.classList.contains('fit');
    surface.style.transform = fit ? '' : `scale(${zoom})`;
    setPressed($('btn-fit'), fit);
  }

  $('btn-fit').onclick = () => {
    surface.classList.add('fit');
    zoom = 1;
    applyZoom();
  };
  $('btn-zoom-in').onclick = () => { surface.classList.remove('fit'); zoom = Math.min(MAX, zoom + STEP); applyZoom(); };
  $('btn-zoom-out').onclick = () => { surface.classList.remove('fit'); zoom = Math.max(MIN, zoom - STEP); applyZoom(); };

  $('btn-scroll').onclick = e => {
    const on = e.currentTarget.getAttribute('aria-pressed') !== 'true';
    setPressed(e.currentTarget, on);
    $('status').textContent = on ? 'Not connected (scroll mode on)' : 'Not connected';
  };

  $('btn-keyboard').onclick = e => {
    const on = e.currentTarget.getAttribute('aria-pressed') !== 'true';
    setPressed(e.currentTarget, on);
    const input = $('keyboard-input');
    input.hidden = !on;
    if (on) input.focus(); else input.blur();
  };

  $('toolbar-toggle').onclick = e => {
    const collapsed = toolbar.classList.toggle('collapsed');
    e.currentTarget.setAttribute('aria-expanded', String(!collapsed));
    e.currentTarget.textContent = collapsed ? 'Show controls' : 'Hide controls';
  };
})();
