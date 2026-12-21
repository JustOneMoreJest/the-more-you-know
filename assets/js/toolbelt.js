// Renders the Tool Belt from tools/registry.json. To add a tool, add an entry there; no code change needed.
// Uses textContent only (never innerHTML), so registry values cannot inject markup.
(async function () {
  const list = document.getElementById('tool-list');
  const note = document.getElementById('tool-note');
  const STATUS = {
    planned: 'Planned',
    'in-development': 'In development',
    implemented: 'Implemented',
    tested: 'Tested',
    verified: 'Verified'
  };

  try {
    const res = await fetch('tools/registry.json', { cache: 'no-cache' });
    if (!res.ok) throw new Error('HTTP ' + res.status);
    const { tools } = await res.json();
    if (!Array.isArray(tools) || tools.length === 0) throw new Error('No tools listed');

    for (const tool of tools) {
      const li = document.createElement('li');
      const card = document.createElement(tool.enabled ? 'a' : 'div');
      card.className = 'tool-card';
      if (tool.enabled) card.href = tool.path;

      const title = document.createElement('h3');
      title.textContent = tool.name;
      const desc = document.createElement('p');
      desc.textContent = tool.description;
      const badge = document.createElement('span');
      badge.className = 'badge';
      badge.textContent = STATUS[tool.status] || tool.status;

      card.append(title, desc, badge);
      li.append(card);
      list.append(li);
    }
    note.hidden = true;
  } catch (err) {
    note.textContent = 'Could not load the tool list (' + err.message + '). If you opened this file directly, serve it over http(s) instead.';
  }
})();
