import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { realpathSync, mkdtempSync, mkdirSync, writeFileSync, rmSync } from 'node:fs';
import * as path from 'node:path';
import * as os from 'node:os';
import { Bridge } from '../bridge';
import type { State } from '../contracts';

// The old contribution/candidate contracts were retired. Exercise the current wire against a real agent.
function fixture() {
  const directory = realpathSync.native(mkdtempSync(path.join(os.tmpdir(), 'sensei-bridge-')));
  const repository = path.join(directory, 'repository'); mkdirSync(repository);
  const git = (...args: string[]) => execFileSync('git', args, { cwd: repository, windowsHide: true, stdio: 'pipe' });
  git('init', '-b', 'main'); git('config', 'user.name', 'Fixture'); git('config', 'user.email', 'fixture@example.invalid');
  writeFileSync(path.join(repository, 'feature.cs'), 'before\n'); git('add', '.'); git('commit', '-m', 'baseline');
  const executable = process.env.SENSEI_TEST_AGENT ?? path.resolve(__dirname, '../../agent/sensei-agent.exe');
  const bridge = new Bridge(executable, ['--state-dir', path.join(directory, 'state')]);
  return { bridge, repository, git, dispose: async () => { bridge.dispose(); await new Promise(r => setTimeout(r, 1700)); rmSync(directory, { recursive: true, force: true }); } };
}
test('stdio quiz preview uses the index and keeps the same approved repository', async () => {
  const f = fixture();
  try {
    const hello = await f.bridge.call<{ state: State }>('hello', { protocolVersion: 1, workspaceRoots: [f.repository] });
    assert.deepEqual(hello.state.workspaceRoots, [f.repository]);
    assert.equal(hello.state.profile.signedIn, false);
    writeFileSync(path.join(f.repository, 'feature.cs'), 'staged-version\n'); f.git('add', 'feature.cs');
    writeFileSync(path.join(f.repository, 'feature.cs'), 'unstaged-version\n');
    const preview = await f.bridge.call<{ sourceText: string; fingerprint: string }>('quiz.preview', { root: f.repository });
    assert.ok(preview.sourceText.includes('+staged-version'));
    assert.equal(preview.sourceText.includes('+unstaged-version'), false);
    assert.equal(preview.fingerprint.length, 64);
  } finally { await f.dispose(); }
});
test('oversized and unknown commands fail without disconnecting the adapter', async () => {
  const f = fixture();
  try {
    await f.bridge.call('hello', { protocolVersion: 1, workspaceRoots: [f.repository] });
    await assert.rejects(f.bridge.call('quiz.answers', { content: 'x'.repeat(70000) }), /request_too_large/);
    await assert.rejects(f.bridge.call('retired.command'), /unknown_method/);
    assert.deepEqual((await f.bridge.call<State>('state')).workspaceRoots, [f.repository]);
  } finally { await f.dispose(); }
});

test('silent and cancelled calls settle once; late errors do not disconnect or replay mutations', async () => {
  const script = `
    const lines = require('node:readline').createInterface({ input: process.stdin });
    let writes = 0;
    lines.on('line', line => {
      const m = JSON.parse(line);
      const reply = data => console.log(JSON.stringify({ version: 1, id: m.id, ...data }));
      if (m.method === 'quiz.sync') { writes++; setTimeout(() => reply({ error: { code: 'late' } }), 140); }
      else if (m.method === 'quiz.preview') setTimeout(() => reply({ result: 'late' }), 140);
      else reply({ result: writes });
    });`;
  const bridge = new Bridge(process.execPath, ['-e', script], m => m === 'quiz.sync' ? 30 : 3000);
  try {
    assert.equal(await bridge.call('hello'), 0);
    await assert.rejects(bridge.call('quiz.sync'), /timeout_outcome_unknown/);
    const preview = bridge.request('quiz.preview');
    preview.cancel(); preview.cancel();
    await assert.rejects(preview.promise, /agent_cancelled/);
    await new Promise(r => setTimeout(r, 250));
    assert.equal(await bridge.call('state'), 1);
  } finally { bridge.dispose(); }
});
