# Sensei++ for VS Code

1. Open and trust a local Git repository. This VSIX targets Windows x64. On Linux x64, use the [standalone agent](../../agent-spp/Linux.md).
2. In the **Sensei++** activity view, check the active account and whether the Git index contains changes. Select **Sign in** to connect in the browser, or **Sign out** to disconnect the active account. First-time sign-in from this release requires the matching Sensei++ web app and server with automatic account selection.
3. Select **Open Agent**. Choose one repository if your workspace has several. The picker shows the staged status of each repository and highlights the innermost repository for the active file; nothing opens until you confirm. You can also click its status row. The agent opens the browser view for the signed-in account without asking you to choose a mode. Its VS Code terminal keeps the host running; Ctrl+C stops it. Saved answers stay on the device.

**Work** uses the linked Work account and its access to the selected repository. The browser UI handles company model settings, GitLab task context, staged code reviews, HOTFIX, and report submission. If the company allows Codex CLI, select it once in the agent’s Work settings and use your existing Codex sign-in. The VSIX does not install Codex, and Work requires a Sensei server with CLI policy support. Test the connection with a sample prompt before submitting staged code. **Personal** runs staged code-understanding checks and tracks learning results. The sidebar's staged status describes the Git index only. It does not start a review, send source code, or confirm that a project is authorized for review.

## Repositories inside a folder

The extension recognizes a workspace folder with its own Git root and searches up to five directory levels for nested repositories, including worktrees. Per scan it considers up to 320 directories, 6,000 entries and 20 repository roots. It skips symlinks and junctions, hidden directories and common generated directories such as `node_modules`, `bin`, `obj` and `dist`. If a repository is missing from the list, open its own folder directly or add it as a workspace folder, then refresh the view.

An enclosing Git repository outside the workspace never becomes a review target. If the workspace folder is itself a Git repository, it remains a separate choice, labeled **workspace root** in the picker. Each launch opens only the selected repository. If it stops being a Git root, the agent stops rather than falling back to its parent.

## Development and packaging

Use Node 22+, Git and the repository's pinned .NET SDK:

```powershell
npm ci
npm run package
npm test
```

The VSIX is written to `artifacts/sensei-work-capture-0.2.14-win32-x64.vsix`. Packaging uses checked-in Windows runtime locks and bundles the current agent and React client. Production does not accept executables or commands from workspace settings.

```powershell
$env:VSCODE_EXECUTABLE = 'D:\Soft\Microsoft VS Code\Code.exe'
$env:SENSEI_TEST_VSIX = (Resolve-Path artifacts/sensei-work-capture-0.2.14-win32-x64.vsix).Path
npm run test:integration
```

The integration runner uses an isolated VS Code profile and disposable Git repository and state. Keep its temporary directory outside Git. These tests do not use a real model account.
