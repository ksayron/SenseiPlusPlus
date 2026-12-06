import { spawnSync } from 'node:child_process';
import { mkdirSync, existsSync, writeFileSync, readFileSync, readdirSync, copyFileSync } from 'node:fs';
import os from 'node:os';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
const extension = fileURLToPath(new URL('..', import.meta.url));
const root = path.resolve(extension, '../..');
function run(executable, args, cwd = root) {
  const result = spawnSync(executable, args, { cwd, stdio: 'inherit', shell: false, windowsHide: true });
  if (result.status !== 0) throw new Error(`${path.basename(executable)} failed (${result.status})`);
}
mkdirSync(path.join(extension, 'artifacts'), { recursive: true });
// Ship the same React client with the bundled agent.
const npmCli = process.env.npm_execpath;
if (!npmCli) throw new Error('Run packaging through npm run package');
run(process.execPath, [npmCli, 'ci', '--ignore-scripts', '--no-audit'], path.join(root, 'agent-client'));
run(process.execPath, [npmCli, 'run', 'build'], path.join(root, 'agent-client'));
// Explicit output; no trimming: preserve OpenIddict reflection/integration behavior.
run('dotnet', ['publish', 'agent-spp/src/Sensei.LocalAgent.Cli', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:RuntimeFrameworkVersion=10.0.12', '-p:PublishTrimmed=false', '-p:NuGetLockFilePath=packages.win-x64.lock.json', '-p:RestoreLockedMode=true', '-o', path.join(extension, 'agent')]);
if (!existsSync(path.join(extension, 'agent', 'sensei-agent.exe'))) throw new Error('Published agent is missing');
writeFileSync(path.join(extension, 'agent', 'SENSEI-NOTICE.txt'), 'The agent includes .NET runtime components and NuGet libraries. Third-party notices and dependency identities are included in this directory.\n');
const packages = process.env.NUGET_PACKAGES ?? path.join(os.homedir(), '.nuget', 'packages');
const dependencies = JSON.parse(readFileSync(path.join(extension, 'agent', 'sensei-agent.deps.json'), 'utf8')).libraries;
const components = Object.entries(dependencies).filter(([, value]) => value.type === 'package').map(([name]) => name);
components.push('Microsoft.NETCore.App.Runtime.win-x64/10.0.12', 'Microsoft.AspNetCore.App.Runtime.win-x64/10.0.12');
for (const component of components) {
  const [name, version] = component.split('/');
  const source = path.join(packages, name.toLowerCase(), version.toLowerCase());
  if (!existsSync(source)) throw new Error(`Missing license metadata for ${component}`);
  const destination = path.join(extension, 'agent', 'notices', `${name}-${version}`); mkdirSync(destination, { recursive: true });
  for (const file of readdirSync(source)) {
    if (/^(license|notice|third.party.notices)(\.|$)/i.test(file) || file.endsWith('.nuspec')) copyFileSync(path.join(source, file), path.join(destination, file));
  }
}
writeFileSync(path.join(extension, 'agent', 'notices', 'components.json'), JSON.stringify(components, null, 2));
const metadata = JSON.parse(readFileSync(path.join(extension, 'package.json'), 'utf8'));
run(process.execPath, [path.join(extension, 'node_modules/@vscode/vsce/vsce'), 'package', '--target', 'win32-x64', '--no-dependencies', '--out', path.join(extension, 'artifacts', `sensei-work-capture-${metadata.version}-win32-x64.vsix`)], extension);
