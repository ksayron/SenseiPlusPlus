import * as fs from 'node:fs/promises';
import * as path from 'node:path';

export const discoveryLimits = { depth: 5, directories: 320, entries: 6000, roots: 20 } as const;
const excluded = new Set(['node_modules', 'vendor', 'bin', 'obj', 'dist', 'build', 'out', 'target', 'coverage', 'artifacts', 'packages-cache']);
const key = (value: string) => process.platform === 'win32' ? value.toLowerCase() : value;

export function inside(root: string, candidate: string): boolean {
  const relative = path.relative(root, candidate);
  return relative === '' || (relative !== '..' && !relative.startsWith('..' + path.sep) && !path.isAbsolute(relative));
}

export function innermostRepository(roots: readonly string[], editorFile: string | undefined): string | undefined {
  if (!editorFile) return;
  return [...roots].sort((a, b) => b.length - a.length).find(root => inside(root, editorFile));
}

export async function isExactRepositoryCandidate(directory: string): Promise<boolean> {
  try {
    if (!(await fs.lstat(directory)).isDirectory()) return false;
    if (key(await fs.realpath(directory)) !== key(path.resolve(directory))) return false;
    const marker = await fs.lstat(path.join(directory, '.git'));
    return marker.isDirectory() || marker.isFile(); // Ordinary repositories, worktrees and submodules.
  } catch { return false; }
}

// Never use rev-parse to discover roots: inside a parent Git workspace it
// would silently return the enclosing repository instead of a child project.
export async function discoverRepositories(workspaces: readonly string[]): Promise<string[]> {
  const known = new Set<string>();
  const pending: { directory: string; workspace: string; depth: number }[] = [];
  for (const folder of workspaces.slice(0, discoveryLimits.directories)) {
    try {
      if (!(await fs.lstat(folder)).isDirectory()) continue;
      const directory = await fs.realpath(folder);
      if (known.has(key(directory))) continue;
      known.add(key(directory));
      pending.push({ directory, workspace: directory, depth: 0 });
    } catch { /* Unavailable workspace. */ }
  }
  const roots: string[] = [];
  let entries = 0;
  for (let slot = 0; slot < pending.length && roots.length < discoveryLimits.roots; ++slot) {
    const { directory, workspace, depth } = pending[slot];
    try {
      const physical = await fs.realpath(directory);
      if (key(physical) !== key(directory) || !inside(workspace, physical)) continue;
      if (await isExactRepositoryCandidate(physical)) roots.push(physical);
      if (depth === discoveryLimits.depth || entries >= discoveryLimits.entries || pending.length >= discoveryLimits.directories) continue;
      const stream = await fs.opendir(physical);
      for await (const entry of stream) {
        ++entries;
        if (entry.isDirectory() && !entry.name.startsWith('.') && !excluded.has(entry.name.toLowerCase())) {
          const child = path.join(physical, entry.name);
          if (!known.has(key(child))) {
            known.add(key(child));
            pending.push({ directory: child, workspace, depth: depth + 1 });
          }
        }
        if (entries >= discoveryLimits.entries || pending.length >= discoveryLimits.directories) break;
      }
    } catch { /* Skip missing, inaccessible or junction directories. */ }
  }
  return roots.sort((a, b) => b.split(path.sep).length - a.split(path.sep).length || a.localeCompare(b));
}
