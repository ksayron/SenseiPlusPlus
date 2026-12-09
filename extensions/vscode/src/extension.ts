import * as vscode from 'vscode';
import * as path from 'node:path';
import { Bridge } from './bridge';
import { State } from './contracts';
import { configureAi } from './quiz';

type Item = { kind: 'message'; label: string } | { kind: 'action'; label: string; command: string; icon: string };
const emptyState = (): State => ({ workspaceRoots: [], profile: { signedIn: false, issuer: null, ownerId: null, displayName: null } });

export class CodeUnderstanding implements vscode.TreeDataProvider<Item>, vscode.Disposable {
  state = emptyState();
  bridge?: Bridge;
  readonly changed = new vscode.EventEmitter<Item | undefined>();
  readonly onDidChangeTreeData = this.changed.event;
  readonly status = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 30);
  private connection?: Promise<void>;
  private disposed = false;
  private timer?: NodeJS.Timeout;
  private refreshing?: Promise<void>;
  constructor(readonly context: vscode.ExtensionContext) { this.status.command = 'sensei.inbox.focus'; this.status.show(); this.render(); }
  supported() { return process.platform === 'win32' && process.arch === 'x64' && vscode.workspace.isTrusted && !vscode.env.remoteName && (vscode.workspace.workspaceFolders ?? []).every(f => f.uri.scheme === 'file'); }
  async connect() {
    if (this.disposed) throw new Error('extension_stopped');
    if (!this.supported()) throw new Error('trusted_local_windows_workspace_required');
    if (this.connection) return this.connection;
    this.connection = this.start();
    try { await this.connection; } catch (e) { this.connection = undefined; throw e; }
  }
  async openAgentUi(requestedRoot?: string, sessionId?: string) {
    await this.refresh();
    const roots = this.state.workspaceRoots;
    const ru = vscode.env.language.startsWith('ru');
    const root = requestedRoot ?? (roots.length === 1 ? roots[0] : await vscode.window.showQuickPick(roots, { title: ru ? 'Репозиторий для проверки' : 'Repository for the check' }));
    if (!root) return;
    if (!roots.includes(root) || sessionId && !/^[a-f\d-]{36}$/i.test(sessionId)) throw new Error('repository_outside_workspace');
    const testing = this.context.extensionMode !== vscode.ExtensionMode.Production;
    const executable = testing && process.env.SENSEI_TEST_AGENT ? process.env.SENSEI_TEST_AGENT : path.join(this.context.extensionPath, 'agent', 'sensei-agent.exe');
    const args = testing && process.env.SENSEI_TEST_STATE ? ['--state-dir', process.env.SENSEI_TEST_STATE] : [];
    args.push('ui', '--repository', root);
    if (sessionId) args.push('--session', sessionId, '--account', 'Personal');
    const terminal = vscode.window.createTerminal({ name: 'Sensei++ agent UI', shellPath: executable, shellArgs: args, cwd: root, isTransient: true });
    terminal.show();
  }
  private async start() {
    const agent = path.join(this.context.extensionPath, 'agent', 'sensei-agent.exe');
    // Development/test overrides are process environment only, never workspace configuration.
    const testing = this.context.extensionMode !== vscode.ExtensionMode.Production;
    const executable = testing && process.env.SENSEI_TEST_AGENT ? process.env.SENSEI_TEST_AGENT : agent;
    const args = testing && process.env.SENSEI_TEST_STATE ? ['--state-dir', process.env.SENSEI_TEST_STATE] : [];
    const bridge = new Bridge(executable, args); this.bridge = bridge;
    bridge.on('disconnected', () => {
      if (this.bridge !== bridge) return;
      this.connection = undefined; this.bridge = undefined;
      this.render();
    });
    try {
      const result = await this.retryRead<{ protocolVersion: number; state: State }>(bridge, 'hello', { protocolVersion: 1, workspaceRoots: (vscode.workspace.workspaceFolders ?? []).map(f => f.uri.fsPath) });
      if (result.protocolVersion !== 1) throw new Error('protocol_version_unsupported');
      this.state = result.state; this.render();
    } catch (error) {
      if (this.bridge === bridge) this.bridge = undefined;
      bridge.dispose(); throw error;
    }
    if (this.timer) clearInterval(this.timer);
    this.timer = setInterval(() => { if (this.bridge) void this.refresh().catch(() => {}); }, 15000);
  }
  private async retryRead<T>(bridge: Bridge, method: string, params: unknown): Promise<T> {
    for (let attempt = 0; ; attempt++) {
      try { return await bridge.call<T>(method, params); }
      catch (error) {
        if (!(error instanceof Error) || error.message !== 'state_busy' || attempt >= 4) throw error;
        await new Promise(resolve => setTimeout(resolve, 100 * (attempt + 1)));
      }
    }
  }
  async call<T>(method: string, params: unknown = {}): Promise<T> {
    await this.connect();
    return method === 'state' ? this.retryRead<T>(this.bridge!, method, params) : this.bridge!.call<T>(method, params);
  }
  async cancellable<T>(title: string, method: string, params: unknown = {}): Promise<T> {
    await this.connect();
    return vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title, cancellable: true }, async (_, token) => {
      const request = this.bridge!.request<T>(method, params);
      const cancellation = token.onCancellationRequested(request.cancel);
      try { return await request.promise; } finally { cancellation.dispose(); }
    });
  }
  refresh(): Promise<void> {
    this.refreshing ??= this.call<State>('state')
      .then(state => { this.state = state; this.render(); })
      .finally(() => { this.refreshing = undefined; });
    return this.refreshing;
  }
  private render() {
    this.status.text = this.supported() ? '$(beaker) Sensei++' : '$(beaker) Sensei++ · Local Windows workspace required';
    this.status.tooltip = 'Check your understanding of staged code. Sync completed results to your knowledge profile.';
    this.changed.fire(undefined);
  }
  getTreeItem(item: Item): vscode.TreeItem {
    if (item.kind === 'action') {
      const result = new vscode.TreeItem(item.label); result.iconPath = new vscode.ThemeIcon(item.icon);
      result.command = { command: item.command, title: item.label }; return result;
    }
    return new vscode.TreeItem(item.label);
  }
  getChildren(): Item[] {
    if (!this.supported()) return [{ kind: 'message', label: 'Requires a trusted local Windows x64 workspace.' }];
    return [
      { kind: 'action', label: 'Проверить понимание staged-кода', command: 'sensei.quiz', icon: 'beaker' },
      { kind: 'action', label: vscode.env.language.startsWith('ru') ? 'Открыть интерфейс агента в браузере' : 'Open agent UI in browser', command: 'sensei.openAgentUi', icon: 'browser' },
      { kind: 'action', label: 'О Codex CLI', command: 'sensei.ai', icon: 'settings-gear' },
      { kind: 'action', label: this.state.profile.signedIn ? `Аккаунт: ${this.state.profile.displayName}` : 'Войти в Sensei++', command: 'sensei.login', icon: 'account' },
      ...(!this.bridge ? [{ kind: 'action' as const, label: 'Reconnect local agent', command: 'sensei.reconnect', icon: 'debug-restart' }] : [])
    ];
  }
  async login(account?: 'Work' | 'Personal') {
    const ru = vscode.env.language.startsWith('ru');
    const mode = account ?? (await vscode.window.showQuickPick([{ label: ru ? 'Рабочий аккаунт' : 'Work account', value: 'Work' }, { label: ru ? 'Личный аккаунт' : 'Personal account', value: 'Personal' }], { title: ru ? 'Тип аккаунта Sensei++' : 'Sensei++ account type' }))?.value;
    if (!mode) return;
    const profile = mode === 'Work' ? this.state.workProfile : this.state.profile;
    const server = await vscode.window.showInputBox({ title: 'Sensei++ server', value: profile?.issuer ?? 'https://localhost:5173/', prompt: 'HTTPS server, or explicit HTTP localhost development exception', ignoreFocusOut: true });
    if (!server) return;
    let insecure = false;
    if (server.startsWith('http:')) {
      const choice = await vscode.window.showWarningMessage('Allow HTTP for this local development server? The agent only accepts loopback addresses.', { modal: true }, 'Allow local development HTTP');
      if (!choice) return; insecure = true;
    }
    await this.cancellable('Sign in to Sensei++ in your browser', mode === 'Work' ? 'work.auth.login' : 'auth.login', { server, allowInsecureLoopback: insecure });
    await this.refresh();
  }
  async reconnect() {
    const previous = this.bridge; this.bridge = undefined; this.connection = undefined; previous?.dispose();
    await this.connect();
  }
  dispose() { this.disposed = true; if (this.timer) clearInterval(this.timer); this.bridge?.dispose(); this.status.dispose(); this.changed.dispose(); }
}

export async function activate(context: vscode.ExtensionContext) {
  const app = new CodeUnderstanding(context); context.subscriptions.push(app);
  context.subscriptions.push(vscode.window.createTreeView('sensei.inbox', { treeDataProvider: app, showCollapseAll: true }));
  const command = (name: string, action: (...args: any[]) => Promise<unknown>) => context.subscriptions.push(vscode.commands.registerCommand(name, async (...args: any[]) => {
    try { return await action(...args); }
    catch (error) {
      const code = error instanceof Error ? error.message : 'agent_operation_failed';
      if (code === 'cancelled' || code === 'agent_cancelled') return;
      if (code.endsWith('_outcome_unknown')) { await vscode.window.showWarningMessage('Sensei++ stopped waiting. The command may have completed. Check the session before submitting it again.'); return; }
      const choice = await vscode.window.showErrorMessage(`Sensei++: ${code}. Saved code-check answers are preserved.`, 'Reconnect local agent');
      if (choice) { try { await app.reconnect(); } catch { await vscode.window.showErrorMessage('Sensei++ could not reconnect. Check the bundled agent and workspace requirements.'); } }
    }
  }));
  command('sensei.quiz', () => app.openAgentUi());
  command('sensei.openAgentUi', () => app.openAgentUi());
  command('sensei.ai', () => configureAi(app));
  command('sensei.refresh', () => app.refresh());
  command('sensei.login', () => app.login());
  command('sensei.logout', async () => { const mode = await vscode.window.showQuickPick(['Work', 'Personal'], { title: vscode.env.language.startsWith('ru') ? 'Завершить подключение' : 'Sign out connection' }); if (!mode) return; const result = await app.cancellable<{ revoked: boolean }>('Signing out', mode === 'Work' ? 'work.auth.logout' : 'auth.logout'); await app.refresh(); if (!result.revoked) await vscode.window.showWarningMessage('Signed out locally. Remote revocation failed; revoke the connection in the web application.'); });
  command('sensei.reconnect', () => app.reconnect());
  context.subscriptions.push(vscode.workspace.onDidChangeWorkspaceFolders(() => { void app.reconnect().catch(() => {}); }));
  context.subscriptions.push(vscode.workspace.onDidGrantWorkspaceTrust(() => { void app.connect().catch(() => {}); }));
  if (app.supported()) { try { await app.connect(); } catch { /* Reconnect remains available. */ } }
  return app;
}
export function deactivate() { /* Owned disposables stop the local bridge. */ }
