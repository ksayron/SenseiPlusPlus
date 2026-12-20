import * as assert from 'node:assert/strict';
import * as vscode from 'vscode';
import * as fs from 'node:fs/promises';
import { execFileSync } from 'node:child_process';
import * as path from 'node:path';
import type { CodeUnderstanding } from '../extension';

async function waitForBundledUi(pid: number) {
  // The host chooses an ephemeral port. Match the test terminal's process and
  // only probe the loopback address, without reading the bootstrap secret.
  const deadline = Date.now() + 15_000;
  while (Date.now() < deadline) {
    const table = execFileSync('netstat.exe', ['-ano', '-p', 'tcp'], { encoding: 'utf8', windowsHide: true });
    const addr = table.split(/\r?\n/).map(line => line.trim().split(/\s+/)).find(row =>
      row[0] === 'TCP' && /^127\.0\.0\.1:\d+$/.test(row[1]) && row[2] === '0.0.0.0:0' && row.at(-1) === String(pid))?.[1];
    if (addr) {
      const origin = 'http://' + addr;
      const page = await fetch(origin, { signal: AbortSignal.timeout(3000) });
      assert.equal(page.status, 200);
      const html = await page.text();
      const bundledScript = /src="(\/assets\/[^"]+\.js)"/.exec(html)?.[1];
      assert.ok(bundledScript, 'No bundled React script in agent page');
      assert.equal((await fetch(origin + bundledScript, { signal: AbortSignal.timeout(3000) })).status, 200);
      assert.equal((await fetch(origin + '/api/v1/session', { signal: AbortSignal.timeout(3000) })).status, 401);
      return;
    }
    await new Promise(resolve => setTimeout(resolve, 300));
  }
  assert.fail('The VS Code terminal did not start the bundled loopback UI');
}

export async function run() {
  const extension = vscode.extensions.getExtension<CodeUnderstanding>('ksayron.sensei-work-capture'); assert.ok(extension);
  const app = await extension.activate();
  const root = process.env.SENSEI_TEST_REPOSITORY!;
  const second = process.env.SENSEI_TEST_SECOND!;
  const ancestor = process.env.SENSEI_TEST_ANCESTOR!;
  const passed: string[] = [];
  try {
    assert.ok(vscode.workspace.workspaceFolders?.length, 'VS Code did not open the disposable Git workspace');
    await app.refresh();
    // The runner may pass an 8.3 alias while the adapter returns the long repository path.
    const actualRoots = await Promise.all(app.state.workspaceRoots.map(p => fs.realpath(p)));
    assert.deepEqual(new Set(actualRoots), new Set([await fs.realpath(root), await fs.realpath(second)]));
    await assert.rejects(app.call('stage.status', { root: ancestor }), /repository_outside_workspace/);
    assert.equal(app.state.profile.signedIn, false);
    assert.equal(app.state.activeAccount, null);
    assert.ok(app.getChildren().some(item => item.command === 'sensei.login'));
    assert.ok(!app.getChildren().some(item => item.command === 'sensei.logout'));
    assert.equal(app.getChildren().filter(item => item.command === 'sensei.openAgentUi').length, 1);
    passed.push('Installed code-understanding adapter activates in the isolated local workspace');
    if (!process.env.SENSEI_TEST_RELOAD) {
      assert.deepEqual(await app.call('stage.status', { root }), { hasStagedChanges: false });
      await fs.writeFile(path.join(root, 'src', 'work.txt'), 'staged feature\n');
      execFileSync('git', ['add', 'src/work.txt'], { cwd: root, windowsHide: true });
      await fs.writeFile(path.join(second, 'src', 'work.txt'), 'second staged feature\n');
      execFileSync('git', ['add', 'src/work.txt'], { cwd: second, windowsHide: true });
    }
    assert.deepEqual(await app.call('stage.status', { root }), { hasStagedChanges: true });
    assert.deepEqual(await app.call('stage.status', { root: second }), { hasStagedChanges: true });
    await app.refreshSidebar();
    assert.ok(app.getChildren().some(item => item.icon === 'git-commit' && item.tooltip === app.state.workspaceRoots[0]));
    passed.push('Sidebar shows signed-out account, one agent action and current Git index status');
    const preview = await app.call<{ sourceText: string }>('quiz.preview', { root });
    assert.ok(preview.sourceText.includes('+staged feature'));
    assert.ok(!preview.sourceText.includes('second staged feature'));
    const secondPreview = await app.call<{ sourceText: string }>('quiz.preview', { root: second });
    assert.ok(secondPreview.sourceText.includes('+second staged feature'));
    assert.ok(!secondPreview.sourceText.includes('outside staged change'));
    passed.push('Each child repository has an independent staged preview; the enclosing Git repository is denied');
    await app.reconnect();
    assert.equal((await app.call<{ sourceText: string }>('quiz.preview', { root })).sourceText, preview.sourceText);
    passed.push('Bridge restart reconnects to the same repository');
    const commands = await vscode.commands.getCommands(true);
    assert.ok(!commands.includes('sensei.quiz'));
    assert.ok(commands.includes('sensei.openAgentUi'));
    assert.ok(commands.includes('sensei.login') && commands.includes('sensei.logout'));
    {
      const row = app.getChildren().find(item => item.repository === app.state.workspaceRoots.find(candidate => path.relative(candidate, second) === ''));
      assert.ok(row);
      const action = app.getTreeItem(row).command!;
      const command = action.command;
      const previous = new Set(vscode.window.terminals);
      await vscode.commands.executeCommand(command, ...(action.arguments ?? []));
      const terminal = vscode.window.terminals.find(candidate => !previous.has(candidate));
      assert.ok(terminal, `${command} did not open the agent terminal`);
      try {
        const options = terminal.creationOptions as vscode.TerminalOptions;
        const args = options.shellArgs;
        assert.ok(Array.isArray(args));
        assert.equal(await fs.realpath(args[args.indexOf('--repository') + 1]), await fs.realpath(second));
        assert.ok(args.includes('--exact-repository'));
        assert.ok(!args.includes('--account'));
        assert.ok(args.includes('--no-browser'));
        assert.equal(path.basename(options.shellPath!), 'sensei-agent.exe');
        const pid = await terminal.processId;
        assert.ok(pid, 'VS Code did not start the agent terminal process');
        await waitForBundledUi(pid);
        passed.push('The chosen child serves its exact repository in the bundled browser UI without an account override');
      } finally { terminal.dispose(); }
    }
    await fs.writeFile(process.env.SENSEI_TEST_RESULTS!, JSON.stringify({ passed, count: passed.length, browserLaunchManuallyVerified: false }, null, 2));
  } finally { app.dispose(); }
}
