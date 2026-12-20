import { runTests, downloadAndUnzipVSCode } from '@vscode/test-electron';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, mkdirSync, writeFileSync, readdirSync, readFileSync, existsSync } from 'node:fs';
import * as path from 'node:path';
import * as os from 'node:os';

async function main() {
  const extension = path.resolve(__dirname, '../..');
  const root = mkdtempSync(path.join(os.tmpdir(), 'sensei-vscode-'));
  const ancestor = path.join(root, 'ancestor-git');
  const parent = path.join(ancestor, 'product workspace');
  const repository = path.join(parent, 'client');
  const second = path.join(parent, 'server with spaces');
  mkdirSync(parent, { recursive: true });
  const git = (cwd: string, ...args: string[]) => execFileSync('git', args, { cwd, windowsHide: true, stdio: 'pipe' });
  const init = (directory: string, file: string, contents: string) => {
    mkdirSync(path.dirname(path.join(directory, file)), { recursive: true });
    git(directory, 'init', '-b', 'main'); git(directory, 'config', 'user.name', 'Extension fixture');
    git(directory, 'config', 'user.email', 'fixture@example.invalid');
    writeFileSync(path.join(directory, file), contents);
    git(directory, 'add', '--', file); git(directory, 'commit', '-m', 'baseline');
  };
  init(ancestor, 'outside.txt', 'ancestor only\n');
  writeFileSync(path.join(ancestor, 'outside.txt'), 'outside staged change\n');
  git(ancestor, 'add', '--', 'outside.txt');
  init(repository, 'src/work.txt', 'before\n');
  init(second, 'src/work.txt', 'second before\n');
  // test-electron starts VS Code through cmd.exe on Windows. Give it a
  // space-free workspace file while retaining spaces in the repository path.
  const workspace = path.join(root, 'sensei.code-workspace');
  writeFileSync(workspace, JSON.stringify({ folders: [{ path: parent }] }));
  const vscodeExecutablePath = process.env.VSCODE_EXECUTABLE ?? await downloadAndUnzipVSCode('stable');
  let extensionPath = extension;
  const extensionsDir = path.join(root, 'extensions');
  if (process.env.SENSEI_TEST_VSIX) {
    if (!vscodeExecutablePath) throw new Error('Set VSCODE_EXECUTABLE to verify installed VSIX');
    const installation = path.dirname(vscodeExecutablePath);
    const cli = [installation, ...readdirSync(installation).map(name => path.join(installation, name))].map(base => path.join(base, 'resources', 'app', 'out', 'cli.js')).find(file => existsSync(file));
    if (!cli) throw new Error('VS Code command-line entry point was not found');
    execFileSync(vscodeExecutablePath, [cli, '--user-data-dir', path.join(root, 'install-profile'), '--extensions-dir', extensionsDir, '--install-extension', process.env.SENSEI_TEST_VSIX, '--force'], { env: { ...process.env, ELECTRON_RUN_AS_NODE: '1' }, windowsHide: true, stdio: 'inherit' });
    extensionPath = path.join(extensionsDir, readdirSync(extensionsDir).find(name => name.startsWith('ksayron.sensei-work-capture-'))!);
  }
  console.log(`Isolated extension fixture: ${root}`);
  const options = {
    vscodeExecutablePath,
    extensionDevelopmentPath: extensionPath,
    extensionTestsPath: path.join(__dirname, 'suite.js'),
    extensionTestsEnv: { SENSEI_TEST_REPOSITORY: repository, SENSEI_TEST_SECOND: second, SENSEI_TEST_ANCESTOR: ancestor, SENSEI_TEST_STATE: path.join(root, 'state'), SENSEI_TEST_RESULTS: path.join(root, 'results.json'), SENSEI_TEST_UI: 'headless' },
    launchArgs: [workspace, '--user-data-dir', path.join(root, 'profile'), '--extensions-dir', extensionsDir, '--disable-extensions', '--disable-workspace-trust', '--skip-welcome', '--skip-release-notes', '--disable-gpu', '--no-sandbox']
  };
  await runTests(options);
  console.log(readFileSync(path.join(root, 'results.json'), 'utf8'));
  writeFileSync(path.join(repository, 'src', 'work.txt'), 'saved after VS Code restart\n');
  await runTests({ ...options, extensionTestsEnv: { ...options.extensionTestsEnv, SENSEI_TEST_RELOAD: '1' } });
  const report = readFileSync(path.join(root, 'results.json'), 'utf8');
  console.log(report);
  if (process.env.SENSEI_TEST_REPORT) { mkdirSync(path.dirname(process.env.SENSEI_TEST_REPORT), { recursive: true }); writeFileSync(process.env.SENSEI_TEST_REPORT, report); }
}
main().catch(error => { console.error(error); process.exitCode = 1; });
