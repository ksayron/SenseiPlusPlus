import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { classifyUrl, focusedSnapshot, snapshotForRequest } from './classifier.mjs';
const catalog = JSON.parse(readFileSync(new URL('../../agent-spp/tools/Sensei.ForegroundSpike/catalog.json', import.meta.url)));

test('portal matching rejects lookalikes, credentials, non-HTTPS and unrelated provider pages', () => {
  assert.equal(classifyUrl('https://chatgpt.com/c/old-answer?private=value', catalog.sites), 'chatgpt');
  for (const url of ['https://chatgpt.com.evil.test/', 'https://chatgpt.com@evil.test/', 'http://chatgpt.com/',
    'https://openai.com/docs/', 'https://gemini.google.com/app-lookalike', 'https://chatgpt.com:8443/'])
    assert.equal(classifyUrl(url, catalog.sites), null);
  assert.equal(classifyUrl('https://gemini.google.com/app/old', catalog.sites), 'gemini');
});
function api(windows, url, permitted = true) {
  return { permissions: { contains: async () => permitted }, windows: { getAll: async () => windows },
    tabs: { query: async q => { assert.equal(q.windowId, 2); assert.equal(q.lastFocusedWindow, undefined); return [{ url }]; } } };
}
test('selected tab in an unfocused window never produces a site identifier', async () => {
  const s = await focusedSnapshot(api([{ id: 2, focused: false }], 'https://chatgpt.com/'), catalog, () => 0);
  assert.equal(s.focused, false); assert.equal(s.site, null);
});
test('only the actually focused window is queried', async () => {
  const s = await focusedSnapshot(api([{ id: 1, focused: false }, { id: 2, focused: true }], 'https://claude.ai/'), catalog, () => 0);
  assert.equal(s.site, 'claude');
});
test('revoked permissions do not become an ordinary clean tab', async () => {
  const s = await focusedSnapshot(api([{ id: 2, focused: true }], 'https://chatgpt.com/', false), catalog, () => 0);
  assert.equal(s.permissions, false); assert.equal(s.site, null);
});
test('focus change during async snapshot rejects the result', async () => {
  let revision = 0;
  const mock = api([{ id: 2, focused: true }], 'https://chatgpt.com/');
  mock.tabs.query = async () => { revision++; return [{ url: 'https://chatgpt.com/' }]; };
  await assert.rejects(focusedSnapshot(mock, catalog, () => revision), /changed_during_snapshot/);
});
test('stopped observation never reads a window or tab', async () => {
  const mock = { permissions: { contains: async () => true },
    windows: { getAll: async () => { throw new Error('window_read_while_stopped'); } },
    tabs: { query: async () => { throw new Error('tab_read_while_stopped'); } } };
  const s = await snapshotForRequest(mock, catalog, () => 0, false);
  assert.equal(s.site, null); assert.equal(s.focused, false); assert.equal(s.permissions, true);
});
