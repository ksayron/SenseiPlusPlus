# Sensei++ for VS Code

Version 0.2 adds **code-understanding checks**: preview the current staged feature, generate four grounded questions through Codex CLI, save your answers locally, get feedback, and sync the completed result into your Sensei++ knowledge profile and learning recommendations.

## Check a new feature

1. Open a trusted local Git project on Windows x64 and stage the feature you want to understand.
2. Open **Sensei++** in the activity bar, then **Проверить понимание staged-кода**. Automatic work-capture setup is not required for this workflow.
3. Sign in to your Sensei++ installation once. An older connection needs a fresh sign-in to approve `code-checks:write`.
4. Install Codex CLI and sign in using `codex login`. The agent uses the default Codex configuration; **Проверить соединение** makes a real model request.
5. Preview the staged diff, then explicitly send it through Codex CLI to generate questions. The code check reads the saved Git index, not unstaged edits. Unsupported/binary/sensitive source is rejected; keep the staged feature small.
6. Answer the questions. Acknowledged answers are protected locally with Windows DPAPI and remain available in **Мои проверки** after a restart or a provider failure.
7. Complete the check to see each answer's feedback and assessment criteria. Then **Синхронизировать результат** and open the web result under the same account.

The raw staged diff is sent through Codex CLI only after the generation action. Sync sends questions, their quoted code references, answers and assessment results to Sensei++; review them before syncing. Codex uses its existing login and account limits; failures never become a zero knowledge score. Answer quotations are optional: a missing or inaccurate quote does not reject the assessment. Only exact matches are displayed as quotations; inaccurate ones are omitted with a note. Question IDs, bounded scores and feedback remain validated.

The web **Learn → Code checks** page shows recent checks, concept impact, combined knowledge estimates, specialization/stack preferences and links to available recommended lessons. One check contributes once per concept; repeated delivery or regeneration of the same stage does not multiply its weight. Code checks remain labeled as client-reported AI assessments; objective curriculum coverage still uses ordinary learning attempts.

See the [complete demo guide](../../docs/33-code-understanding-demo.md).

## Selected work capture

Automatically collect stable **saved Git changes** within explicitly selected paths. Review your contribution in VS Code, then preview and queue a sanitized draft. A separate manual sync imports it into Sensei++ Experience as **Client reported · Not assessed**.

## Install and start

Requires desktop VS Code 1.100+, Windows x64 and Git on PATH. The Windows VSIX bundles its .NET agent and runtime; no SDK is required. Use **Extensions: Install from VSIX**, then open a trusted local Git workspace.

1. Run **Sensei++: Set Up Selected Work Capture**.
2. Choose your workspace folder, explicit paths relative to the Git root (separated by semicolons), work setting and source policy. Review the scope before enabling.
3. Save changes. The agent polls every five seconds and verifies stable changes before adding a snapshot. Open the **Sensei++ / Work Inbox** activity view to review.
4. Add contribution notes. **Saved locally** means the agent has acknowledged an encrypted write. Unsaved edits remain in the open form; resolve save failures before closing it.
5. Sign in using the system browser, inspect **Preview sanitized draft**, then **Queue this reviewed draft**.
6. Run **Sensei++: Sync Selected Confirmed Drafts**, select the exact queued items, and open the resulting Experience draft.

Capture and queuing never upload evidence. The backend import accepts only reviewed prose, optional concept IDs and coarse event data. Code, repository paths and commit identities have no upload fields. Review all prose for sensitive material.

## Capture controls

- **Pause or Resume Capture** persists the choice for each repository. Enabled capture resumes when that trusted local workspace reopens. Closing VS Code stops its bridge; no service is installed.
- Metadata is the default. Retained diffs require explicit opt-in, use Windows CurrentUser DPAPI, and expire after 30 days. Expiry runs when the agent is active. Same-user processes and administrators are outside this protection boundary.
- Registrations, notes, credentials and monitoring preferences share the CLI's `%LOCALAPPDATA%\Sensei++\LocalAgent` store. Changing capture scope through the CLI requires renewed confirmation in IDE setup.
- Only one watcher owns a store. **Another watcher is running** allows review but does not promise capture for this window. Stop the other watcher yourself or pause its capture before retrying here.
- Snapshots group by repository and change kind. Older snapshots and their notes remain. **Recapture saved changes**, then **Copy notes to latest snapshot**, deliberately copies notes and requires another review.
- Incomplete, unsupported or stale working snapshots cannot be imported. Narrow the selected paths or resolve unsupported content and recapture. Untracked files are marked unreviewed; unsaved editor buffers are excluded.
- A conflict preserves the current form. Copy any unsaved prose you need, then **Reload saved notes** to resolve it. The extension never overwrites a newer revision automatically.

## Offline and authentication

Local capture/review works with the backend stopped. Failed sync leaves local items pending or delivery-unknown. Reconnect never sends them automatically. Sign back into their original server/account before manual synchronization. Receipt reconciliation avoids duplicate imports when the server accepted a request but its response was lost.

Use **Inspect Queued Drafts** to inspect status, cancel pending local delivery, or open an imported draft. Cancellation cannot delete an accepted server entry. **Sign Out** removes local credentials; if remote revocation fails, revoke the connection in the web application.

Remote/WSL/container workspaces, browser VS Code, virtual filesystems, other operating systems and additional IDEs are not supported in this increment. Freeform reflection sessions, AI work summaries, time tracking and Marketplace publication remain follow-up work. The code-check workflow above is separate from unscored Experience drafts.

## Development and packaging

From this directory, with Node 22+ (CI uses Node 24), Git and the pinned .NET SDK:

```powershell
npm ci
npm test
npm run package
```

The VSIX is written to `artifacts/sensei-work-capture-0.2.3-win32-x64.vsix`. Packaging uses separate checked-in `packages.win-x64.lock.json` files and a self-contained, untrimmed agent publish. Production always starts the bundled executable; workspace settings cannot substitute commands or executables.

```powershell
$env:VSCODE_EXECUTABLE = 'D:\Soft\Microsoft VS Code\Code.exe'
$env:SENSEI_TEST_VSIX = (Resolve-Path artifacts/sensei-work-capture-0.2.3-win32-x64.vsix).Path
npm run test:integration
```

The runner installs into an isolated extensions directory/profile, creates a disposable repository/store outside Git, and checks real extension-host capture and recovery. Fixtures remain in the OS temp directory for inspection. No real user repository is registered by tests. Test process environment overrides for agent/store are accepted only in nonproduction extension modes.

See the repository's `docs/28-vscode-work-capture.md` for protocol and validation details.
