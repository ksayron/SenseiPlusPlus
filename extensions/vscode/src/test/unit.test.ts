import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { realpathSync, mkdtempSync, mkdirSync, writeFileSync, rmSync, unlinkSync, symlinkSync } from 'node:fs';
import * as path from 'node:path';
import * as os from 'node:os';
import { Bridge } from '../bridge';
import { agentUiArgs } from '../launch';
import { discoverRepositories, innermostRepository } from '../repositories';
import { activeProfile, type Profile, type State } from '../contracts';

// The old contribution/candidate contracts were retired. Exercise the current wire against a real agent.
function fixture() {
  const directory = realpathSync.native(mkdtempSync(path.join(os.tmpdir(), 'sensei-bridge-')));
  const repository = path.join(directory, 'repository'); mkdirSync(repository);
  const git = (...args: string[]) => execFileSync('git', args, { cwd: repository, windowsHide: true, stdio: 'pipe' });
  git('init', '-b', 'main'); git('config', 'user.name', 'Fixture'); git('config', 'user.email', 'fixture@example.invalid');
  writeFileSync(path.join(repository, 'feature.cs'), 'before\n'); git('add', '.'); git('commit', '-m', 'baseline');
  const executable = process.env.SENSEI_TEST_AGENT ?? path.resolve(__dirname, '../../agent/sensei-agent.exe');
  const state = path.join(directory, 'state');
  const bridge = new Bridge(executable, ['--state-dir', state]);
  return { bridge, repository, git, executable, state, dispose: async () => { bridge.dispose(); await new Promise(r => setTimeout(r, 1700)); rmSync(directory, { recursive: true, force: true }); } };
}
test('stdio quiz preview uses the index and keeps the same approved repository', async () => {
  const f = fixture();
  try {
    const hello = await f.bridge.call<{ state: State }>('hello', { protocolVersion: 1, workspaceRoots: [f.repository] });
    assert.deepEqual(hello.state.workspaceRoots, [f.repository]);
    assert.equal(hello.state.profile.signedIn, false);
    assert.deepEqual(await f.bridge.call('stage.status', { root: f.repository }), { hasStagedChanges: false });
    writeFileSync(path.join(f.repository, 'feature.cs'), 'unstaged-before-adding\n');
    assert.deepEqual(await f.bridge.call('stage.status', { root: f.repository }), { hasStagedChanges: false });
    writeFileSync(path.join(f.repository, 'feature.cs'), 'staged-version\n'); f.git('add', 'feature.cs');
    assert.deepEqual(await f.bridge.call('stage.status', { root: f.repository }), { hasStagedChanges: true });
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
    const unrelated = path.join(path.dirname(f.repository), 'other-repository');
    mkdirSync(unrelated);
    execFileSync('git', ['init', '-b', 'main'], { cwd: unrelated, windowsHide: true, stdio: 'pipe' });
    await assert.rejects(f.bridge.call('stage.status', { root: unrelated }), /repository_outside_workspace/);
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

test('the stage launcher does not pass account choices and production ignores test overrides', () => {
  const repo = 'C:/fixture/repo with spaces & symbols';
  const env = { SENSEI_TEST_STATE: 'C:/fixture/state', SENSEI_TEST_UI: 'headless' };
  assert.deepEqual(agentUiArgs(repo, false, env), ['ui', '--repository', repo, '--exact-repository']);
  assert.deepEqual(agentUiArgs(repo, true, env),
    ['--state-dir', env.SENSEI_TEST_STATE, 'ui', '--repository', repo, '--exact-repository', '--no-browser']);
});

test('the sidebar shows the negotiated identity and never falls back after explicit sign-out', () => {
  const personal: Profile = { signedIn: true, displayName: 'Personal', issuer: 'https://example.test/', ownerId: 'personal' };
  const work: Profile = { ...personal, displayName: 'Work', ownerId: 'work' };
  const state: State = { workspaceRoots: [], profile: personal, workProfile: work };
  assert.equal(activeProfile(state)?.profile, work);
  assert.equal(activeProfile({ ...state, activeAccount: 'Personal' })?.profile, personal);
  assert.equal(activeProfile({ ...state, activeAccount: null }), null);
  assert.equal(activeProfile({ ...state, activeAccount: 'Work', workProfile: { ...work, signedIn: false } }), null);
});

test('nested discovery excludes enclosing Git, junctions and generated trees; removed marker fails closed', async () => {
  const f = fixture();
  try {
    const parent = path.join(f.repository, 'product');
    const child = path.join(parent, 'nested worktree');
    mkdirSync(parent);
    f.git('worktree', 'add', '-b', 'child', child);
    const generated = path.join(parent, 'node_modules', 'generated');
    mkdirSync(generated, { recursive: true });
    execFileSync('git', ['init', '-b', 'main'], { cwd: generated, windowsHide: true, stdio: 'pipe' });
    const sibling = path.join(f.repository, 'sibling');
    mkdirSync(sibling);
    execFileSync('git', ['init', '-b', 'main'], { cwd: sibling, windowsHide: true, stdio: 'pipe' });
    symlinkSync(sibling, path.join(parent, 'junction'), process.platform === 'win32' ? 'junction' : 'dir');

    assert.deepEqual(await discoverRepositories([parent]), [child]);
    const explicit = await discoverRepositories([f.repository]);
    assert.ok(explicit.includes(f.repository) && explicit.includes(child));
    assert.equal(innermostRepository(explicit, path.join(child, 'feature.cs')), child);
    const hello = await f.bridge.call<{ state: State }>('hello', { protocolVersion: 1, workspaceRoots: [parent, child] });
    assert.deepEqual(hello.state.workspaceRoots, [child]);

    unlinkSync(path.join(child, '.git')); // Remove only the generated worktree marker file.
    assert.equal(realpathSync.native(execFileSync('git', ['rev-parse', '--show-toplevel'], { cwd: child, encoding: 'utf8' }).trim()), f.repository);
    await assert.rejects(f.bridge.call('stage.status', { root: child }), /repository_root_required/);
    assert.throws(() => execFileSync(f.executable, ['--state-dir', f.state, 'ui', '--repository', child, '--exact-repository', '--no-browser'],
      { cwd: child, timeout: 10000, windowsHide: true, stdio: 'pipe', encoding: 'utf8' }),
    (error: unknown) => /repository_root_required/.test(String((error as { stderr?: string }).stderr)));
  } finally { await f.dispose(); }
});
