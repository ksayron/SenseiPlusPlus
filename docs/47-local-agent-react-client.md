# Local React agent client

Accepted on 6 December 2026. This Windows release provides Work and Personal code-understanding checks in a separate React SPA served by the installed .NET agent. It implements the first client slice of #61/#62. The launcher follows the active linked account. Exact matching of local Git remotes to authorized company repositories is included. Findings and the full review/demo flow remain separate work. Final cards for the current quiz, lead/observer delivery and optional Personal summaries are now implemented; see [report cards](48-report-cards.md).

## Build and launch

From the repository root, use the project's Node/npm versions and pinned .NET SDK:

```powershell
./scripts/Build-AgentClient.ps1
./.local/agent-ui/win-x64/sensei-agent.exe ui --repository 'D:\path\to\repository'
```

The script builds `agent-client`, then publishes the self-contained Windows agent with its `agent-ui` assets. Node and a development server are not required to run the published UI. Git must be available; Work generation and grading require a reachable Sensei++ server, current repository access, and an available model route allowed by the organization. Personal uses the existing Codex CLI login and the Personal concept/baseline APIs.

The command opens a one-time launch link in the default browser. Keep its terminal open. Closing the browser does not stop the host; Ctrl+C stops it and cancels running operations. Acknowledged answers remain in the existing Windows DPAPI store. Relaunch the command to reopen saved sessions.

Optional arguments:

```powershell
sensei-agent ui --repository PATH --account Work --session QUIZ_UUID
sensei-agent ui --repository PATH --port 5189 --no-browser
sensei-agent --state-dir OUTSIDE_GIT ui --repository PATH --assets BUILT_UI_DIRECTORY
```

`--account Work|Personal` is a compatibility option for older CLI/deep-link workflows. An ordinary launch follows the active linked account, or shows Sign in when none is active. A saved-session launch without `--account` preserves compatibility with existing Personal links. `--session` validates the repository and current owner before opening that saved quiz. `--no-browser` prints a launch link that can be used once within two minutes. Do not reuse a bookmark containing the consumed launch code. A custom state directory must remain outside Git, as with the existing CLI.

VS Code offers one **Open Agent** action, plus account status, sign-in/out and staged-change readiness. It discovers Git repositories within trusted local workspace folders, including a workspace folder that is itself a repository, but never adopts a Git root above them. With multiple repositories, confirm a single root in the picker; it highlights the active editor's innermost repository and shows staged-change status for each. The agent requires that exact root at launch and does not combine diffs. The browser app and extension use the same active linked account. New sign-in uses the web account that approves the connection, so deploy the matching backend and web client (the consent page is /agent/connect). Explicit sign-out does not silently activate another remembered account; saved history stays protected under its original owner. If another window changes accounts while a review is open, relaunch the agent. See [the extension README](../extensions/vscode/README.md) for packaging and verification.

## Quiz workflow

1. Select a saved quiz or preview the staged Git changes. The preview uses the existing source-selection and sensitive-content rules.
2. Inspect the preview before generating questions. In Work, select the matching authorized repository and confirm its displayed company model endpoint and rules revision. The gateway route sends source directly from the device to the company endpoint; the provider key stays in agent memory. Work can use Codex CLI as a separate route if the organization explicitly permits it. Personal sends it through Codex CLI by default. Local hosting or a locally installed CLI does not imply local model inference.
3. Answer the four existing free-text questions with code visible beside the answer. Direct question navigation preserves input. Wide windows use two columns; narrow windows stack the source and answer and allow source context to collapse.
4. Wait for **Saved locally**. Answers are saved through the agent with revision checks; browser storage contains local connection/operation identifiers and appearance preferences, not a durable copy of source or answers.
5. Request AI feedback. Saved answers remain available after a provider failure or cancellation. Completed answers stay immutable; reassessment uses the existing saved-answer/replacement behavior.
6. Grading saves the result in protected local history. Prepare report drafts, inspect the exact destination preview and explicitly send a Work report or save a Personal report. Work→Personal uses separate policy/link/consent and a second confirmation in Personal; see [report cards](48-report-cards.md). For Personal own projects, the confirmed report uses the existing synchronization operation. The existing import sends questions, answers, quoted code lines and results to the signed-in Sensei++ server. The full retained source preview is not added to that payload. A successful receipt enables the link to the server result.

Saved local checks can be read and edited while the Sensei server is unavailable, using the existing local account identity. Generation, grading and sync keep their existing server/provider requirements. A provider or infrastructure failure is never displayed as an incorrect answer.

## Work access and saved checks

The Work grant requests `openid profile offline_access work:model:invoke work:reports:write`; it never requests Personal import scopes. `/api/v1/agent/work/repositories` lists assigned repositories with verified GitLab access. `/quiz-context` rechecks membership, assignment and external permission before returning the repository, current company-model metadata, active concept identifiers and project rules. Being a company manager alone does not bypass repository assignment. Register and assign the actual backend repository, not its parent directory; SSH and HTTPS forms of the same exact GitLab host/path match.

Every model call obtains a fresh, short-lived company credential after rechecking access and the confirmed recipient revision. Rules are pinned for the check, source/answers remain untrusted input, and logout or account replacement cancels an in-flight request. Work history is stored separately in `work-code-quiz-sessions.protected` and bound to the original owner, issuer, company and repository. Generation snapshots the original preview; grading saved answers continues to use it after later Git-index changes. Work grading does not call the Personal baseline, import or estimate updater. The optional private-report action separately obtains scoped consent and uses the corporate model to propose exact experience updates.

The first usable Work flow is code preview → four questions → saved answers → local AI feedback. A failed access check needs assignment/GitLab permission recovery; it is not an incorrect answer. Final reports and lead/observer delivery for this quiz are described in [report cards](48-report-cards.md); this does not imply full code-review completion.

## Architecture decision for #61

```text
CLI / VS Code launch
        |
loopback .NET host ---- built React SPA
        |
AgentOperations (shared with the stdio bridge)
        |
Core / Sync ---- Windows DPAPI history
        |
Company model (Work) / Codex CLI (Personal) and Sensei API
```

**React with a local host** reuses the current frontend stack and practice presentation components while preserving the .NET core. Native desktop shells would add a separate packaging/runtime layer for this first Windows flow. A deployed website would require a separate browser-to-device connection and deployment lifecycle. Both alternatives are deferred in favor of the accepted local-host arrangement.

The first platform is Windows. DPAPI protection is retained. Linux/macOS storage adapters, packaging and platform acceptance are not implied by React or portable .NET APIs.

### Local authorization and operation recovery

- Kestrel listens only on numeric IPv4 loopback and an ephemeral port by default. Host headers must match the bound address. Foreign origins are rejected, and API writes require the exact local origin.
- A random, single-use launch capability expires after two minutes. The SPA removes it from the URL before rendering and exchanges it for a per-launch browser capability. This capability stays in tab session storage and is sent through a custom header; APIs do not rely on ambient browser cookies. Provider keys and Sensei OAuth tokens stay in the agent.
- Repository roots come from the validated CLI launch, not arbitrary browser filesystem access. Browser quiz reads and retained operation results are checked against the current account. The existing stdio client's local-history behavior is preserved.
- A bounded operation registry retains IDs, request digests, results and cancellation state for the host lifetime. Reusing an ID with another request fails. A lost response leaves a pending ID for status recovery; the SPA does not silently repeat generation, grading or sync. After host restart, inspect protected saved sessions before explicitly starting another model operation.
- Short protected-store lock contention receives bounded lock-acquisition retries; model/domain operations are not retried by that mechanism.
- An outdated answer revision is rejected. The current typed answer remains visible, with explicit copy/load recovery. A recovered completed result cannot silently relabel a newer draft as graded.
- API responses are not cached, HTTP logging is disabled, and the SPA uses a restrictive content security policy. No shell, arbitrary file-read or repository-mutation endpoint is exposed.

### Original source and shared UI

`CodeQuizSession.SourcePreview` is an optional, protected local snapshot of the bounded preview actually used for generation. The saved fingerprint and preview stay fixed after subsequent Git changes. Existing session records without that field remain readable and show their retained question references; current staged code is not substituted for missing historical context. History lists omit full snapshots; opening a session loads its context.

`shared/quiz-ui` is a local source package consumed by both clients. It contains progress navigation, save status, feedback surfaces, the code editor and the context/answer layout primitives. Practice uses its existing server-owned scenario adapter; the agent SPA uses the local operation adapter. Practice grading, code execution and estimates are not moved into the local agent. This release adds the free-text answer view required by the current quiz rather than introducing new exercise types.

The UI extends Sensei++ Sky, with light/night appearance, keyboard controls and equivalent RU/EN interface text. Generated questions/feedback remain model content; the existing production quiz still requests Russian content.

## Verification

Run the relevant checks from the repository root:

```powershell
dotnet test agent-spp/AgentSpp.sln -c Release
npm --prefix client test
```

From `agent-client`, run `npm run build`, `npm run lint` and `npm test`. The Playwright suite covers the explicit quiz-to-sync flow, stale-answer recovery and RU/EN desktop/320px layouts in light/night appearance. Run the existing main-client practice browser suite after changing shared components:

```powershell
# Working directory: client
npx playwright test --config playwright.ui.config.ts e2e-ui/practice-scenarios.spec.ts --workers=1
```

The connected smoke driver uses the real HTTP host, published React assets, temporary Git repository, Windows DPAPI storage and a real Edge browser. Model responses and Sensei synchronization are controlled test transports; no production account/store is changed:

```powershell
dotnet run --project agent-spp/tools/Sensei.LocalAgent.UiSmoke -c Release -- (Get-Location).Path
```

It generates a quiz, saves a draft, restarts the host, changes the Git index, reopens the original source and answers, grades and explicitly syncs once. The fixture also checks that the full preview does not enter the import payload.

On 6 December 2026, local verification passed the connected smoke, agent HTTP/storage/stdio checks, both React builds, 68 main-client unit/copy checks, six agent browser scenarios, 12 existing Practice browser scenarios, four architecture checks and two VS Code stdio tests. Representative RU/EN desktop/narrow screenshots were inspected, and the design detector reported no findings. A self-contained Windows publish succeeded. Fresh live Codex/provider behavior, installed VS Code browser-command interaction, remote CI, physical devices and other operating systems remain unverified.

The old VS Code capture tests referenced removed `candidate`/`monitor` APIs. This delivery replaces those fixtures with the current staged-quiz transport and command-registration scenarios; historical capture verification is not a current acceptance claim.

The Work follow-up passed 50 agent tests, four Work OAuth/permission integration tests, ten browser scenarios (including Work in RU/EN at 1440px and 320px), extension compile/stdio checks and a self-contained Windows publish. Representative Work preview/result screenshots were inspected. Corporate provider calls use a controlled transport in these checks; a real company account/provider check remains manual.

## Accepted first release and remaining scope

On 6 December 2026 the owner completed the real Work flow on Burmalda: Work sign-in, authorized staged-code preview, company-model questions, answers beside code, AI feedback and local results. The owner accepted this as verification of the current agent UI's main scenario and authorized merging the first release and closing #59, #61 and #62.

For #62, the accepted first release is the locally served React client over the existing code-understanding workflow, rather than the complete future Work review. Findings and clarification conversations remain tracked by #64–66. Final editable cards and delivery for the current quiz are now described in [report cards](48-report-cards.md); #67–68 retain their broader full-review acceptance scope. The four-question assessment's strictness and repeated coverage were discussed; no grading/dialogue redesign is included in this delivery. Model failures and permission failures remain separate from incorrect answers.

CLI/VS Code launch adapters are included, but a fresh manual run of the installed IDE browser command remains unverified. The broader #34/#35 acceptance is not claimed by the owner's standalone CLI/browser rehearsal. Only Windows is declared for this release.


## Staged context preview — issue #52

The existing React agent client shows every staged path as included or excluded with a reason. Detected sensitive values are masked locally (`***`) while surrounding code remains available. Binary, unsupported encoding, credentials, ignored paths, submodules, links, conflicts and size limits appear in the exclusion list. No eligible content means no generation request.

The default file selection respects the existing 100-file/2 MiB capture ceilings and the quiz's 100,000-character context ceiling. Checkboxes adjust whole-file inclusion without changing Git staging. Oversized individual files stay excluded; no hunk truncation is introduced. Selecting a file beyond a full budget may require deselecting another file first.

Sensitive-value details identify an occurrence by path and original diff line. **Inspect locally** reveals only that occurrence in a temporary local preview. **Allow this occurrence** rebuilds the outgoing preview with that occurrence permitted; identical values elsewhere remain masked. Revealing is not consent to send, and closing the dialog preserves masking. Changing the file selection clears exceptions. Changing the staged revision invalidates existing exceptions and requires a fresh preview.

`quiz.preview` accepts optional `review` decisions; `quiz.inspect` is a scoped local query. `quiz.generate` receives the same decisions and fingerprint, revalidates the staged revision and sanitized content before model processing, and rejects stale choices. The payload digest identifies the sanitized source; the preview fingerprint also binds the full manifest and consent decisions. The model sees only the included, permitted source, with an instruction that coverage may be partial.

New saved checks retain that exact preview and read-only coverage in protected local history. Existing saved answers and older checks remain readable. Work review cards, company override policies and rule editing remain separate issues. Sensitive-value detection is heuristic; it does not guarantee discovery of every secret. Uncertain recognized content is excluded rather than sent.

## Work review extension

The existing questionnaire is now preceded by staged-code review and local finding resolution, with optional minor patch previews. Normal Work sending remains completion-based. An explicit unchecked HOTFIX bypasses both review and questionnaire. See [the implementation and verification boundaries](49-work-code-review.md).

### Optional GitLab issue context
After selecting an authorized Work repository, **Task context → Assigned to me** lists its open GitLab issues. Select **All open issues** for tasks assigned to someone else. Open an issue to preview it, then select sources or excerpts and approve them explicitly. Browsing does not change an issue or send it to the model. The optional URL field accepts both GitLab issue links and issue-backed `/-/work_items/<iid>` links on the configured server. Both the API and local agent must include issue-picker support.

### Codex CLI for Work

An organization manager can opt in from the model settings. This permission is independent of the company gateway, defaults off, and does not grant repository access. The developer selects Codex CLI once in the local agent’s Work settings and uses the CLI’s existing sign-in. The device remembers the choice per server, Work account and organization. A review shows the selected model and checks it against current repository access and company policy. Installing the Sensei extension does not install or sign in to Codex CLI. A test uses a synthetic prompt without repository data and may count toward the developer’s quota.

The agent shows the selected recipient before sending staged source, selected issue context or answers. The Work server and its database schema must support the policy. Work review, questions and grading remain tied to the chosen model route and check authorization before each send. A disabled or unavailable route stops the request instead of falling back to another provider.
