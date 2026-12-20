import * as vscode from 'vscode';
import * as path from 'node:path';
import { Bridge } from './bridge';
import { activeProfile, State } from './contracts';
import { agentUiArgs } from './launch';
import { discoverRepositories, innermostRepository, isExactRepositoryCandidate } from './repositories';

const copy = (en: string, ru: string) => vscode.env.language.startsWith('ru') ? ru : en;
type Item = { label: string; icon?: string; command?: string; detail?: string; tooltip?: string; repository?: string };
const emptyState = (): State => ({ workspaceRoots: [], activeAccount: null, profile: { signedIn: false, issuer: null, ownerId: null, displayName: null } });

export class CodeUnderstanding implements vscode.TreeDataProvider<Item>, vscode.Disposable {
  state = emptyState();
  bridge?: Bridge;
  readonly changed = new vscode.EventEmitter<Item | undefined>();
  readonly onDidChangeTreeData = this.changed.event;
  readonly status = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 30);
  private connection?: Promise<void>;
  private disposed = false;
  private generation = 0;
  private repositoryCandidates: string[] = [];
  private timer?: NodeJS.Timeout;
  private refreshing?: Promise<void>;
  private refreshingStage?: Promise<void>;
  private stage = new Map<string, boolean | null>();
  private authPending = false;
  constructor(readonly context: vscode.ExtensionContext) { this.status.command = 'sensei.inbox.focus'; this.status.show(); this.render(); }
  supported() { return process.platform === 'win32' && process.arch === 'x64' && vscode.workspace.isTrusted && !vscode.env.remoteName && (vscode.workspace.workspaceFolders ?? []).every(f => f.uri.scheme === 'file'); }
  async connect(candidates?: string[]) {
    if (this.disposed) throw new Error('extension_stopped');
    if (!this.supported()) throw new Error('trusted_local_windows_workspace_required');
    if (this.connection) return this.connection;
    const attempt = this.start(this.generation, candidates);
    this.connection = attempt;
    try { await attempt; } catch (error) { if (this.connection === attempt) this.connection = undefined; throw error; }
  }
  private workspacePaths() { return (vscode.workspace.workspaceFolders ?? []).map(f => f.uri.fsPath); }
  async refreshWorkspace() {
    await this.connect();
    const generation = this.generation;
    const candidates = await discoverRepositories(this.workspacePaths());
    if (generation === this.generation && JSON.stringify(candidates) !== JSON.stringify(this.repositoryCandidates)) {
      await this.reconnect(candidates);
    }
    await this.refreshSidebar();
  }
  async openAgentUi(requested?: string) {
    await this.refreshWorkspace();
    const roots = this.state.workspaceRoots;
    if (!roots.length) {
      await vscode.window.showInformationMessage(copy(
        'No Git repository was found in the workspace. Open the repository folder directly.',
        'В рабочей области не найден Git-репозиторий. Откройте папку репозитория напрямую.'
      ));
      return;
    }
    const root = requested ?? (roots.length === 1 ? roots[0] : await this.chooseRepository(roots));
    if (!root) return;
    await this.refresh();
    if (!this.supported() || !this.state.workspaceRoots.includes(root) || !await isExactRepositoryCandidate(root)) {
      throw new Error('repository_outside_workspace');
    }
    const testing = this.context.extensionMode !== vscode.ExtensionMode.Production;
    const executable = testing && process.env.SENSEI_TEST_AGENT ? process.env.SENSEI_TEST_AGENT : path.join(this.context.extensionPath, 'agent', 'sensei-agent.exe');
    vscode.window.createTerminal({
      name: copy('Sensei++ Local Agent', 'Локальный агент Sensei++'),
      shellPath: executable, shellArgs: agentUiArgs(root, testing, process.env), cwd: root, isTransient: true
    }).show();
  }
  private chooseRepository(roots: readonly string[]): Promise<string | undefined> {
    const workspaceRoots = this.workspacePaths();
    const editor = vscode.window.activeTextEditor?.document.uri;
    const suggested = innermostRepository(roots, editor?.scheme === 'file' ? editor.fsPath : undefined);
    const picker = vscode.window.createQuickPick<vscode.QuickPickItem & { root: string }>();
    picker.title = copy('Choose one repository for the agent', 'Выберите один репозиторий для агента');
    picker.matchOnDetail = true;
    picker.items = roots.map(root => {
      const label = path.basename(root) || root;
      const workspaceRoot = workspaceRoots.some(folder => path.relative(folder, root) === '');
      return {
        label: workspaceRoot ? label + copy(' (workspace root)', ' (корень рабочей области)') : label,
        description: this.stageLabel(this.stage.get(root)), detail: root, root
      };
    });
    return new Promise(resolve => {
      const accept = picker.onDidAccept(() => { resolve(picker.selectedItems[0]?.root); picker.hide(); });
      const hide = picker.onDidHide(() => { resolve(undefined); accept.dispose(); hide.dispose(); picker.dispose(); });
      picker.show();
      const preferred = picker.items.find(item => item.root === suggested);
      if (preferred) picker.activeItems = [preferred];
    });
  }
  private async start(generation: number, candidates?: string[]) {
    const roots = candidates ?? await discoverRepositories(this.workspacePaths());
    if (this.disposed || generation !== this.generation) return;
    this.repositoryCandidates = roots;
    const agent = path.join(this.context.extensionPath, 'agent', 'sensei-agent.exe');
    // Development/test overrides are process environment only, never workspace configuration.
    const testing = this.context.extensionMode !== vscode.ExtensionMode.Production;
    const executable = testing && process.env.SENSEI_TEST_AGENT ? process.env.SENSEI_TEST_AGENT : agent;
    const args = testing && process.env.SENSEI_TEST_STATE ? ['--state-dir', process.env.SENSEI_TEST_STATE] : [];
    const bridge = new Bridge(executable, args); this.bridge = bridge;
    bridge.on('disconnected', () => {
      if (this.bridge !== bridge) return;
      this.connection = undefined; this.bridge = undefined;
      this.state = emptyState(); this.stage.clear(); this.render();
    });
    try {
      const result = await this.retryRead<{ protocolVersion: number; state: State }>(bridge, 'hello', { protocolVersion: 1, workspaceRoots: roots });
      if (result.protocolVersion !== 1) throw new Error('protocol_version_unsupported');
      if (this.bridge !== bridge) return;
      this.state = result.state; this.render();
    } catch (error) {
      if (this.bridge === bridge) { this.bridge = undefined; this.state = emptyState(); this.stage.clear(); this.render(); }
      bridge.dispose(); throw error;
    }
    if (this.timer) clearInterval(this.timer);
    this.timer = setInterval(() => { if (this.bridge) void this.refreshSidebar().catch(() => {}); }, 15000);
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
    if (!this.bridge) throw new Error('agent_disconnected');
    return method === 'state' || method === 'stage.status' ? this.retryRead<T>(this.bridge, method, params) : this.bridge.call<T>(method, params);
  }
  async cancellable<T>(title: string, method: string, params: unknown = {}): Promise<T> {
    await this.connect();
    return vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title, cancellable: true }, async (_, token) => {
      if (!this.bridge) throw new Error('agent_disconnected');
      const request = this.bridge.request<T>(method, params);
      const cancellation = token.onCancellationRequested(request.cancel);
      try { return await request.promise; } finally { cancellation.dispose(); }
    });
  }
  refresh(): Promise<void> {
    this.refreshing ??= (async () => {
      await this.connect();
      const bridge = this.bridge;
      if (!bridge) throw new Error('agent_disconnected');
      const state = await this.retryRead<State>(bridge, 'state', {});
      if (this.bridge === bridge) { this.state = state; this.render(); }
    })().finally(() => { this.refreshing = undefined; });
    return this.refreshing;
  }
  async refreshSidebar() { await this.refresh(); await this.refreshStage(); }
  refreshStage(): Promise<void> {
    this.refreshingStage ??= (async () => {
      const bridge = this.bridge;
      for (const root of this.state.workspaceRoots) {
        if (!bridge || this.bridge !== bridge) return;
        const result = await this.retryRead<{ hasStagedChanges: boolean }>(bridge, 'stage.status', { root }).catch(() => null);
        if (this.bridge !== bridge) return;
        this.stage.set(root, typeof result?.hasStagedChanges === 'boolean' ? result.hasStagedChanges : null);
        this.render();
      }
    })().finally(() => { this.refreshingStage = undefined; });
    return this.refreshingStage;
  }
  private render() {
    this.status.text = '$(check) Sensei++';
    this.status.tooltip = this.bridge ? this.accountLabel() : copy('Local agent disconnected', 'Нет связи с локальным агентом');
    this.changed.fire(undefined);
  }
  private accountLabel() {
    const active = activeProfile(this.state);
    if (!active) return copy('Not signed in', 'Вход не выполнен');
    const account = active.account === 'Work' ? copy('Work account', 'Рабочий аккаунт') : copy('Personal account', 'Личный аккаунт');
    return active.profile.displayName ? account + ': ' + active.profile.displayName : account;
  }
  getTreeItem(item: Item): vscode.TreeItem {
    const result = new vscode.TreeItem(item.label);
    if (item.icon) result.iconPath = new vscode.ThemeIcon(item.icon);
    if (item.command) result.command = { command: item.command, title: item.label, arguments: item.repository ? [item.repository] : undefined };
    if (item.detail) result.description = item.detail;
    if (item.tooltip) result.tooltip = item.tooltip;
    return result;
  }
  private stageLabel(stage: boolean | null | undefined) {
    return stage === true ? copy('Staged changes', 'Есть подготовленные изменения') :
      stage === false ? copy('No staged changes', 'Нет подготовленных изменений') :
      stage === null ? copy('Staged status unavailable', 'Статус индекса недоступен') :
      copy('Checking staged changes', 'Проверка индекса Git');
  }
  getChildren(): Item[] {
    if (!this.supported()) return [{ label: copy('Requires a trusted local Windows x64 workspace.', 'Требуется доверенная локальная рабочая область Windows x64.') }];
    if (!this.bridge) return [
      { label: copy('Local agent disconnected', 'Нет связи с локальным агентом'), icon: 'debug-disconnect' },
      { label: copy('Reconnect', 'Переподключить'), command: 'sensei.reconnect', icon: 'debug-restart' }
    ];
    const account = activeProfile(this.state);
    const items: Item[] = [
      { label: this.accountLabel(), icon: 'account' },
      this.authPending ? { label: copy('Updating sign-in', 'Обновление сеанса'), icon: 'sync~spin' } :
        { label: account ? copy('Sign out', 'Выйти') : copy('Sign in', 'Войти'), command: account ? 'sensei.logout' : 'sensei.login', icon: account ? 'sign-out' : 'sign-in' },
      { label: copy('Open Agent', 'Открыть агент'), command: 'sensei.openAgentUi', icon: 'play' }
    ];
    const roots = this.state.workspaceRoots;
    if (!roots.length) items.push({ label: copy('No local Git repository', 'Нет локального Git-репозитория'), icon: 'repo' });
    for (const root of roots) {
      const stage = this.stage.get(root);
      items.push({
        label: path.basename(root) || root, detail: this.stageLabel(stage), tooltip: root,
        icon: stage === undefined ? 'sync~spin' : 'git-commit',
        command: 'sensei.openRepository', repository: root
      });
    }
    return items;
  }
  async login() {
    if (this.authPending) return;
    this.authPending = true; this.render();
    try {
      await this.refresh();
      if (activeProfile(this.state)) return;
      const server = await vscode.window.showInputBox({
        title: 'Sensei++', value: this.context.globalState.get<string>('sensei.lastServer') ?? 'https://localhost:5173/',
        prompt: copy('Sensei++ server URL', 'Адрес сервера Sensei++'), ignoreFocusOut: true
      });
      if (!server) return;
      let insecure = false;
      if (/^http:/i.test(server.trim())) {
        const allow = copy('Allow local HTTP', 'Разрешить локальный HTTP');
        const choice = await vscode.window.showWarningMessage(copy(
          'Allow unencrypted HTTP for this local development server? The agent only accepts loopback addresses.',
          'Разрешить HTTP без шифрования для локального сервера разработки? Агент принимает только адреса обратной петли.'
        ), { modal: true }, allow);
        if (!choice) return;
        insecure = true;
      }
      await this.cancellable(copy('Sign in to Sensei++ in the browser', 'Вход в Sensei++ в браузере'), 'auth.login.auto', { server: server.trim(), allowInsecureLoopback: insecure });
      await this.refresh();
      const issuer = activeProfile(this.state)?.profile.issuer;
      if (issuer) await this.context.globalState.update('sensei.lastServer', issuer);
    } finally { this.authPending = false; this.render(); }
  }
  async logout() {
    if (this.authPending) return;
    this.authPending = true; this.render();
    try {
      await this.refresh();
      if (!activeProfile(this.state)) return;
      const result = await this.cancellable<{ revoked: boolean }>(copy('Signing out of Sensei++', 'Выход из Sensei++'), 'auth.logout.active');
      await this.refresh();
      if (!result.revoked) await vscode.window.showWarningMessage(copy(
        'Signed out on this device. The server did not revoke the connection. Revoke it in Sensei++ settings.',
        'На этом устройстве выполнен выход. Сервер не отозвал подключение. Отзовите его в настройках Sensei++.'
      ));
    } finally { this.authPending = false; this.render(); }
  }
  async reconnect(candidates?: string[]) {
    ++this.generation;
    const previous = this.bridge; this.bridge = undefined; this.connection = undefined;
    this.state = emptyState(); this.stage.clear(); this.render();
    previous?.dispose();
    await this.connect(candidates);
    await this.refreshStage();
  }
  dispose() { this.disposed = true; if (this.timer) clearInterval(this.timer); this.bridge?.dispose(); this.status.dispose(); this.changed.dispose(); }
}
interface GitRepository { state: { onDidChange: vscode.Event<void> } }
interface GitApi {
  repositories: GitRepository[];
  onDidOpenRepository: vscode.Event<GitRepository>;
  onDidCloseRepository: vscode.Event<GitRepository>;
}
async function watchGit(context: vscode.ExtensionContext, app: CodeUnderstanding) {
  const extension = vscode.extensions.getExtension<{ getAPI(version: 1): GitApi }>('vscode.git');
  if (!extension) return;
  const git = (await extension.activate()).getAPI(1);
  let timer: NodeJS.Timeout | undefined;
  const listeners = new Map<GitRepository, vscode.Disposable>();
  const changed = () => {
    if (timer) clearTimeout(timer);
    timer = setTimeout(() => { void app.refreshStage(); }, 300);
  };
  const watch = (repo: GitRepository) => {
    if (!listeners.has(repo)) listeners.set(repo, repo.state.onDidChange(changed));
  };
  git.repositories.forEach(watch);
  context.subscriptions.push(git.onDidOpenRepository(repo => { watch(repo); changed(); }));
  context.subscriptions.push(git.onDidCloseRepository(repo => { listeners.get(repo)?.dispose(); listeners.delete(repo); changed(); }));
  context.subscriptions.push({ dispose() { if (timer) clearTimeout(timer); listeners.forEach(listener => listener.dispose()); } });
}

export async function activate(context: vscode.ExtensionContext) {
  const app = new CodeUnderstanding(context); context.subscriptions.push(app);
  context.subscriptions.push(vscode.window.createTreeView('sensei.inbox', { treeDataProvider: app }));
  const command = (name: string, action: (...args: unknown[]) => Promise<unknown>) => context.subscriptions.push(vscode.commands.registerCommand(name, async (...args: unknown[]) => {
    try { return await action(...args); }
    catch (error) {
      const code = error instanceof Error ? error.message : 'agent_operation_failed';
      if (code === 'cancelled' || code === 'agent_cancelled') return;
      if (code.endsWith('_outcome_unknown')) {
        await app.refresh().catch(() => {});
        await vscode.window.showWarningMessage(copy('Sensei++ stopped waiting. Check whether the account changed before retrying.', 'Время ожидания истекло. Перед повтором проверьте, изменился ли сеанс.'));
        return;
      }
      if (name === 'sensei.login' && ['sign_in_required', 'server_rejected_request', 'unknown_method'].includes(code)) {
        await vscode.window.showErrorMessage(copy('Could not sign in. Check the server URL and make sure it supports automatic account selection.', 'Этот агент или сервер Sensei++ не поддерживает автоматический выбор аккаунта при входе.'));
        return;
      }
      const reconnect = copy('Reconnect local agent', 'Переподключить локальный агент');
      const disconnected = ['agent_disconnected', 'agent_start_failed', 'protocol_version_unsupported'].includes(code);
      const message = copy('Sensei++ could not complete the action.', 'Не удалось завершить действие в Sensei++.') + ' (' + code + ')';
      const choice = await vscode.window.showErrorMessage(message, ...(disconnected ? [reconnect] : []));
      if (choice === reconnect) {
        try { await app.reconnect(); }
        catch { await vscode.window.showErrorMessage(copy('Could not reconnect to the local agent.', 'Не удалось переподключить локальный агент.')); }
      }
    }
  }));
  command('sensei.openAgentUi', () => app.openAgentUi());
  command('sensei.refresh', () => app.refreshWorkspace());
  command('sensei.openRepository', root => typeof root === 'string' ? app.openAgentUi(root) : Promise.resolve());
  command('sensei.login', () => app.login());
  command('sensei.logout', () => app.logout());
  command('sensei.reconnect', () => app.reconnect());
  context.subscriptions.push(vscode.workspace.onDidChangeWorkspaceFolders(() => { if (app.supported()) void app.reconnect().catch(() => {}); }));
  context.subscriptions.push(vscode.workspace.onDidGrantWorkspaceTrust(() => { void app.refreshSidebar().catch(() => {}); }));
  context.subscriptions.push(vscode.window.onDidChangeWindowState(state => { if (state.focused && app.supported()) void app.refreshSidebar().catch(() => {}); }));
  if (app.supported()) {
    try { await app.connect(); void app.refreshStage(); } catch { /* Reconnect remains available. */ }
    void watchGit(context, app).catch(() => { /* Polling remains available. */ });
  }
  return app;
}
export function deactivate() { /* Owned disposables stop the local bridge. */ }
