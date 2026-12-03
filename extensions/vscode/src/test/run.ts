import { runTests, downloadAndUnzipVSCode } from '@vscode/test-electron';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, mkdirSync, writeFileSync, readdirSync, readFileSync, existsSync } from 'node:fs';
import * as path from 'node:path';
import * as os from 'node:os';

async function main() {
  const extension = path.resolve(__dirname, '../..');
  const root = mkdtempSync(path.join(os.tmpdir(), 'sensei-vscode-'));
  const repository = path.join(root, 'repository'); mkdirSync(path.join(repository, 'src'), { recursive: true });
  const git = (...args: string[]) => execFileSync('git', args, { cwd: repository, windowsHide: true, stdio: 'pipe' });
  git('init', '-b', 'main'); git('config', 'user.name', 'Extension fixture'); git('config', 'user.email', 'fixture@example.invalid');
  writeFileSync(path.join(repository, 'src', 'work.txt'), 'before\n');
  writeFileSync(path.join(repository, 'private.txt'), 'unselected source\n'); git('add', '.'); git('commit', '-m', 'baseline');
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
    extensionTestsEnv: { SENSEI_TEST_REPOSITORY: repository, SENSEI_TEST_STATE: path.join(root, 'state'), SENSEI_TEST_RESULTS: path.join(root, 'results.json'), SENSEI_TEST_UI: process.env.SENSEI_TEST_UI ?? '' },
    launchArgs: [repository, '--user-data-dir', path.join(root, 'profile'), '--extensions-dir', extensionsDir, '--disable-extensions', '--disable-workspace-trust', '--skip-welcome', '--skip-release-notes', '--disable-gpu', '--no-sandbox']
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
