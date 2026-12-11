import * as assert from 'node:assert/strict';
import * as vscode from 'vscode';
import * as fs from 'node:fs/promises';
import { execFileSync } from 'node:child_process';
import * as path from 'node:path';
import type { CodeUnderstanding } from '../extension';

export async function run() {
  const extension = vscode.extensions.getExtension<CodeUnderstanding>('ksayron.sensei-work-capture'); assert.ok(extension);
  const app = await extension.activate();
  const root = process.env.SENSEI_TEST_REPOSITORY!;
  const passed: string[] = [];
  try {
    await app.refresh();
    // The runner may pass an 8.3 alias while the adapter returns the long repository path.
    const actualRoots = await Promise.all(app.state.workspaceRoots.map(p => fs.realpath(p)));
    assert.deepEqual(actualRoots, [await fs.realpath(root)]);
    assert.equal(app.state.profile.signedIn, false);
    passed.push('Installed code-understanding adapter activates in the isolated local workspace');
    if (!process.env.SENSEI_TEST_RELOAD) {
      await fs.writeFile(path.join(root, 'src', 'work.txt'), 'staged feature\n');
      execFileSync('git', ['add', 'src/work.txt'], { cwd: root, windowsHide: true });
    }
    const preview = await app.call<{ sourceText: string }>('quiz.preview', { root });
    assert.ok(preview.sourceText.includes('+staged feature'));
    passed.push('Preview reads the approved staged feature rather than unstaged edits');
    await app.reconnect();
    assert.equal((await app.call<{ sourceText: string }>('quiz.preview', { root })).sourceText, preview.sourceText);
    passed.push('Bridge restart reconnects to the same repository');
    const commands = await vscode.commands.getCommands(true);
    assert.ok(commands.includes('sensei.quiz')); assert.ok(commands.includes('sensei.openAgentUi'));
    await vscode.commands.executeCommand('sensei.quiz');
    passed.push('Quiz webview and standalone browser-launch commands are registered');
    await fs.writeFile(process.env.SENSEI_TEST_RESULTS!, JSON.stringify({ passed, count: passed.length, browserLaunchManuallyVerified: false }, null, 2));
  } finally { app.dispose(); }
}
