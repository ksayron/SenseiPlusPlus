# Sensei++ for VS Code

Version 0.2 adds **code-understanding checks**: preview the current staged feature, generate four grounded questions through Codex CLI, save your answers locally, get feedback, and sync the completed result into your Sensei++ knowledge profile and learning recommendations.

## Open the local React client

**Sensei++: Open agent UI in browser** opens the bundled agent's React SPA for the
selected trusted local Windows repository. Its VS Code terminal keeps the host
alive; Ctrl+C stops it. It shares protected quiz history with the existing
webview. See [the local-client ADR and verification](../../docs/47-local-agent-react-client.md).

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

## Offline and authentication

Answers are protected locally with Windows DPAPI. Completed checks synchronize only after an explicit action. Failed synchronization preserves local results for retry. Sign in to the original account before retrying. Signing out removes local credentials; use web settings to revoke a connection.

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

The runner installs into an isolated extensions directory/profile, creates a disposable repository/store outside Git, and checks the current staged-quiz adapter and command registration across restart. Fixtures remain in the OS temp directory for inspection. No real user repository or model account is used by tests. Test process environment overrides for agent/store are accepted only in nonproduction extension modes.

See the repository's `docs/28-vscode-work-capture.md` for protocol and validation details.
