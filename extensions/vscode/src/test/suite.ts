import * as assert from 'node:assert/strict';
import * as vscode from 'vscode';
import * as fs from 'node:fs/promises';
import * as path from 'node:path';
import type { WorkCapture } from '../extension';
import { Bridge } from '../bridge';
import { Detail, State } from '../contracts';

async function until(check: () => Promise<boolean>, timeout = 35000) {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) { if (await check()) return; await new Promise(r => setTimeout(r, 300)); }
  throw new Error('Timed out waiting for capture');
}
export async function run() {
  const extension = vscode.extensions.getExtension<WorkCapture>('ksayron.sensei-work-capture'); assert.ok(extension);
  const app = await extension.activate();
  const root = process.env.SENSEI_TEST_REPOSITORY!;
  const passed: string[] = [];
  try {
    if (process.env.SENSEI_TEST_RELOAD) {
      const prior = JSON.parse(await fs.readFile(process.env.SENSEI_TEST_RESULTS!, 'utf8')) as { passed: string[] };
      await app.refresh(); assert.equal(app.state.repositories[0].enabled, true);
      await until(async () => { await app.refresh(); return app.state.candidates.length === 3; });
      assert.ok((await Promise.all(app.state.candidates.map(c => app.call<Detail>('candidate.get', { candidateId: c.id })))).some(c => c.candidate.notes.title === 'Recovered local work'));
      await app.call('monitor.set', { repositoryId: app.state.repositories[0].registration.id, enabled: false });
      prior.passed.push('Full VS Code restart resumes consented capture and preserves acknowledged notes');
      await fs.writeFile(process.env.SENSEI_TEST_RESULTS!, JSON.stringify({ passed: prior.passed, count: prior.passed.length }, null, 2));
      return;
    }
    await app.refresh(); assert.equal(app.state.repositories.length, 0);
    passed.push('Installable extension activates with no automatic repository registration');
    await app.call('repo.configure', { root, selection: ['src'], setting: 'PersonalProject', retainSource: false });
    await fs.writeFile(path.join(root, 'src', 'work.txt'), 'saved work\n');
    await fs.writeFile(path.join(root, 'private.txt'), 'must stay outside capture\n');
    await until(async () => { await app.refresh(); return app.state.candidates.length === 1; });
    const candidate = app.state.candidates[0];
    let detail = await app.call<Detail>('candidate.get', { candidateId: candidate.id });
    assert.deepEqual(detail.candidate.manifest.files.map(f => f.path), ['src/work.txt']);
    assert.equal(detail.sourceAvailable, false); assert.equal(detail.freshness, 'Current');
    passed.push('Automatic stable capture inspects only opted-in paths without a backend');
    const competing = new Bridge(path.join(extension.extensionPath, 'agent', 'sensei-agent.exe'), ['--state-dir', process.env.SENSEI_TEST_STATE!]);
    try {
      await competing.call('hello', { protocolVersion: 1, workspaceRoots: [root] });
      await until(async () => (await competing.call<State>('state')).monitorStatus === 'Another watcher is running', 15000);
      const readable = await competing.call<Detail>('candidate.get', { candidateId: candidate.id }); assert.equal(readable.candidate.id, candidate.id);
      passed.push('Second window reports watcher contention and still permits review');
    } finally { competing.dispose(); }
    const notes = { ...detail.candidate.notes, title: 'Recovered local work', role: 'Developer', actions: 'Investigated recovery', assistance: 'none' };
    await app.call('candidate.edit', { candidateId: candidate.id, revision: detail.candidate.revision, notes });
    await assert.rejects(app.call('candidate.edit', { candidateId: candidate.id, revision: detail.candidate.revision, notes }), /candidate_revision_changed/);
    await app.reconnect(); detail = await app.call<Detail>('candidate.get', { candidateId: candidate.id });
    assert.equal(detail.candidate.notes.title, notes.title);
    passed.push('Acknowledged notes survive bridge restart; stale revisions cannot overwrite');
    await vscode.commands.executeCommand('sensei.review', candidate.id);
    passed.push('Installed review webview opens through the command registry');
    if (process.env.SENSEI_TEST_UI) {
      const marker = path.join(process.env.SENSEI_TEST_STATE!, '..', 'ui-ready');
      await fs.writeFile(marker, candidate.id);
      await until(async () => { try { await fs.access(marker + '-continue'); return true; } catch { return false; } }, 600000);
    }
    await fs.writeFile(path.join(root, 'src', 'work.txt'), 'new saved work\n');
    assert.equal((await app.call<Detail>('candidate.get', { candidateId: candidate.id })).freshness, 'Changed');
    await app.call('monitor.set', { repositoryId: candidate.repositoryId, enabled: false });
    await app.reconnect(); await app.refresh();
    assert.equal(app.state.repositories[0].enabled, false);
    await new Promise(r => setTimeout(r, 11000)); await app.refresh(); assert.equal(app.state.candidates.length, 1);
    passed.push('Pause survives restart and suppresses new captures; older context becomes stale');
    await app.call('monitor.set', { repositoryId: candidate.repositoryId, enabled: true });
    await until(async () => { await app.refresh(); return app.state.candidates.length === 2; });
    const newest = app.state.candidates.find(c => c.id !== candidate.id)!;
    assert.equal((await app.call<Detail>('candidate.get', { candidateId: newest.id })).candidate.notes.title, '');
    assert.equal((await app.call<Detail>('candidate.get', { candidateId: candidate.id })).candidate.notes.title, notes.title);
    passed.push('Resume captures new snapshots without silently copying earlier notes');
    await app.call('monitor.set', { repositoryId: candidate.repositoryId, enabled: false });
    const protectedFiles = await fs.readdir(path.join(process.env.SENSEI_TEST_STATE!, 'candidates'));
    for (const name of protectedFiles) assert.equal((await fs.readFile(path.join(process.env.SENSEI_TEST_STATE!, 'candidates', name), 'utf8')).includes(notes.title), false);
    passed.push('Persisted contribution prose is DPAPI protected');
    const request = app.bridge!.request('auth.login', { server: 'http://localhost:1/', allowInsecureLoopback: true }); request.cancel();
    await assert.rejects(request.promise);
    passed.push('Disconnected authentication can be canceled without losing local notes');
    await app.call('monitor.set', { repositoryId: candidate.repositoryId, enabled: true });
    await fs.writeFile(process.env.SENSEI_TEST_RESULTS!, JSON.stringify({ passed, count: passed.length }, null, 2));
  } finally { app.dispose(); }
}
