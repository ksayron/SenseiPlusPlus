/* No localStorage/webview state: acknowledged notes live only in the protected agent store. */
(() => {
  const api = acquireVsCodeApi();
  const fields = ['title', 'context', 'role', 'actions', 'alternatives', 'outcome', 'uncertainty', 'assistance'];
  const get = id => document.getElementById(id);
  let timer;
  let dirty = false;
  let editVersion = 0;
  let saves = [];
  ['title', 'context', 'role', 'actions', 'assistance'].forEach(id => { get(id).required = true; });
  function invalidate() { get('confirm').disabled = true; get('preview').hidden = true; }
  function notes() { return { ...Object.fromEntries(fields.map(k => [k, get(k).value])), conceptIds: get('conceptIds').value.split(',').map(s => s.trim()).filter(Boolean) }; }
  function send(type) {
    if (type === 'preview' && !get('notes').reportValidity()) return;
    if (['save', 'preview', 'latest'].includes(type)) {
      clearTimeout(timer);
      saves.push(editVersion); get('save-status').textContent = 'Saving…';
      api.postMessage({ type, notes: notes() });
    } else api.postMessage({ type });
  }
  get('notes').addEventListener('submit', e => e.preventDefault());
  function changed() {
    dirty = true; editVersion++; invalidate(); api.postMessage({ type: 'dirty' });
    get('save-status').textContent = 'Unsaved changes…';
    clearTimeout(timer); timer = setTimeout(() => send('save'), 500);
  }
  get('notes').addEventListener('input', changed);
  document.querySelectorAll('[data-action]').forEach(button => button.addEventListener('click', () => send(button.dataset.action)));
  window.addEventListener('message', ({ data: m }) => {
    if (!m || typeof m.type !== 'string') return;
    switch (m.type) {
      case 'loaded':
        clearTimeout(timer); saves = []; dirty = false; invalidate();
        fields.forEach(k => { get(k).value = m.detail.candidate.notes[k]; });
        get('conceptIds').value = m.detail.candidate.notes.conceptIds.join(', ');
        get('snapshot').textContent = `${m.detail.candidate.manifest.kind} · ${m.detail.freshness} · Revision ${m.detail.candidate.revision} · ${m.detail.candidate.manifest.complete ? 'Complete' : 'Incomplete'}`;
        get('limitations').textContent = m.detail.candidate.manifest.limitations.join('\n');
        get('files').textContent = m.detail.candidate.manifest.files.map(f => `${f.status} ${f.path}${f.unreviewedReason ? ' · ' + f.unreviewedReason : ''}`).join('\n');
        get('source-button').disabled = !m.detail.sourceAvailable;
        get('source').hidden = true; get('source').textContent = '';
        get('save-status').textContent = 'Saved locally'; get('error').textContent = ''; break;
      case 'saved':
        if (saves.shift() === editVersion) { dirty = false; get('save-status').textContent = 'Saved locally'; get('error').textContent = ''; }
        break;
      case 'failed':
        saves.shift(); invalidate(); get('save-status').textContent = m.conflict ? 'Conflict — your edits remain in this form' : 'Save or action failed';
        get('error').textContent = `${m.code}. ${m.conflict ? 'Review your edits, then reload saved notes to resolve the revision conflict.' : 'Retry the action or reconnect the local agent from the Command Palette.'}`; break;
      case 'preview':
        if (!dirty) { get('preview').textContent = JSON.stringify(m.preview, null, 2); get('preview').hidden = false; get('confirm').disabled = false; } break;
      case 'queued': invalidate(); get('save-status').textContent = 'Queued locally. Use Sync Selected Confirmed Drafts to send.'; break;
      case 'source': get('source').textContent = m.sourceText ?? 'No retained source is available.'; get('source').hidden = false; break;
      case 'concepts': get('conceptIds').value = m.ids.join(', '); changed(); break;
      case 'message': get('save-status').textContent = m.text; break;
    }
  });
  api.postMessage({ type: 'ready' });
})();
