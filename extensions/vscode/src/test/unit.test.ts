import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, mkdirSync, writeFileSync, rmSync } from 'node:fs';
import * as path from 'node:path';
import * as os from 'node:os';
import { Bridge } from '../bridge';
import type { State } from '../contracts';

// The old contribution/candidate contracts were retired. Exercise the current wire against a real agent.
function fixture() {
  const directory = mkdtempSync(path.join(os.tmpdir(), 'sensei-bridge-'));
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
