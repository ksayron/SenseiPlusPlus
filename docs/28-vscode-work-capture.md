# VS Code work capture — issue #35 increment

> Historical design/implementation record. Reflect and Experience are retired; their routes, workflows and journal storage are removed. Use [PRODUCT.md](../PRODUCT.md) for current scope and the current agent/extension READMEs for supported commands.

For the newer staged-code understanding quiz, OpenRouter settings, web synchronization and learning recommendations, see [the 26 November demo guide](33-code-understanding-demo.md). This document retains the original work-capture behavior and issue boundary.

The first IDE adapter is **VS Code on Windows x64**, selected explicitly for this increment. The current machine has desktop VS Code and the existing collection/storage adapter already targets Windows. The installable VSIX adds automatic selected Git capture, local contribution review, system-browser sign-in, sanitized preview, exact confirmation and manual Experience import over the shared agent. It does not implement structured reflection-session start/resume; [issue #35](https://github.com/ksayron/SenseiPlusPlus/issues/35) remains partially delivered.

See the [extension installation and user guide](../extensions/vscode/README.md), [collection policy](20-local-evidence-agent.md) and [authenticated import contract](21-authenticated-evidence-import.md).

## Behavior and boundaries

Each repository requires explicit scope confirmation: resolved Git root, relative selected paths, work setting and source-retention choice. Setup displays the canonical Git root even when the opened workspace folder is a subfolder. Metadata is the default; retaining encrypted local diffs is a separate disclosed choice. No workspace setting may substitute an executable or grant capture consent.

Enabled capture resumes while its trusted local workspace is open. Pause persists across restarts; closing VS Code closes its stdio bridge. The agent preserves its existing five-second polling, stable-change checks, commit checkpoints, unsupported-content markings, deduplication and source expiry. Capture sees saved Git changes, not unsaved buffers. There is no time tracking, keystroke history, AI summary, Git mutation or installed service.

The native inbox groups pending snapshots by repository and change kind, latest first. It retains older snapshots and their notes. Currency is checked when opening a review and again by the core before confirmation/delivery; a displayed currency label is a point-in-time observation. Copying notes to a newer snapshot is explicit and never carries over confirmation. Incomplete/stale working candidates require supported selected context and renewed review.

The review surface uses VS Code typography, theme tokens and focus behavior. Native trees/commands handle navigation; a focused webview handles contribution fields and preview. This extends the existing product with host conventions rather than introducing a new dashboard identity. A nonce-based script policy, local-only resources, text rendering and validated messages keep repository filenames/prose out of executable HTML. The webview uses no localStorage or persisted webview state for notes. Only an acknowledged encrypted write is labeled Saved locally; unsaved edits can be lost if the form or process is closed.

Only explicit network actions perform sign-in, concept lookup, logout/revocation or synchronization. Backend downtime does not prevent collection or local note saves. Confirmation queues without sending; reconnect and polling never drain the queue. Synchronization is restricted to selected event UUIDs, retains original account/server binding and reconciles receipts before resending. Browser approval of an imported Experience revision remains separate and authoritative.

Windows CurrentUser DPAPI protects the shared CLI store, including `ide-monitoring.protected`. This does not isolate the store from the same signed-in Windows user or an administrator. Monitoring preferences are version 1 and bind consent to registration ID, root, selection, work setting and retention; operational checkpoint advancement does not invalidate consent. CLI scope changes require renewed IDE confirmation. Deleting a candidate cancels its local delivery; server entries follow their separate lifecycle.

The single store-wide watcher lock remains. Another window/CLI watcher produces **Another watcher is running** and review remains available. It does not prove that the other watcher covers this workspace. The adapter never kills the other owner. Safe reads/note writes briefly retry `state_busy`; substantive conflicts require explicit recovery. Failed bridge initialization releases its process and cannot activate monitoring behind a failed handshake.

## Local protocol v1

The bundled `sensei-agent.exe bridge` exchanges UTF-8 JSON lines on stdin/stdout. Launch uses argument arrays with no shell. Stdout contains only protocol frames; the extension does not forward stderr. This is a local same-user process adapter, not a network listener or an authorization boundary against other applications running as that user.

```json
{"version":1,"id":"1","method":"hello","params":{"protocolVersion":1,"workspaceRoots":["D:\\Example"]}}
{"version":1,"id":"1","result":{"protocolVersion":1,"capabilities":["scopedCapture","protectedNotes","reviewedImport","cancellation"],"state":{}}}
{"version":1,"id":"2","error":{"code":"candidate_revision_changed"}}
{"version":1,"notification":"monitor","data":{"status":"Capturing"}}
```

The example's `state` is abbreviated. Actual state returns resolved workspace Git roots, scoped registrations and consent flags, candidate summaries, a credential-free account summary and scoped outbox receipts/statuses. Candidate detail contains manifest, notes and freshness; retained source is returned only by an explicit `candidate.source` request. Tokens never have response fields.

| Method | Parameters / result |
| --- | --- |
| `hello` | Protocol version and workspace root array; negotiates capabilities and returns initial state |
| `state` | Empty object; current scoped state |
| `repo.configure` | Root, explicit selection array, setting and `retainSource`; confirms scope and enables monitoring |
| `monitor.set` | Repository UUID and enabled boolean; resuming requires unchanged consent |
| `capture` | Repository UUID, kind and optional exact commit identity; delegates to existing capture |
| `candidate.get`, `candidate.source` | Candidate UUID; source is a separate explicit read |
| `candidate.edit` | Candidate UUID, expected revision and existing contribution-notes shape |
| `candidate.dismiss`, `candidate.delete`, `candidate.purge` | Candidate UUID and expected revision |
| `auth.login` | Server and optional insecure-loopback development flag; existing system-browser PKCE |
| `auth.logout`, `concepts` | Empty object; manual network actions |
| `submit.preview` | Candidate UUID; exact sanitized payload, destination and confirmation token |
| `submit.confirm` | Candidate UUID and exact token; queues without sending |
| `sync`, `outbox.cancel` | Nonempty explicit event-UUID array, maximum 100; workspace-scoped |
| `cancel` | `requestId` of an outstanding request; remains responsive during network operations |

Unknown/duplicate fields, missing required constructor parameters, unsupported protocol versions and malformed frames fail visibly. Limits are 64 Ki UTF-16 characters per request line, 4 Mi characters per response line and 32 pending operations; cancellation is accepted while the queue is full. An incomplete line at EOF is rejected. These transport limits are separate from the existing UTF-8 import and Git/source limits. Oversized responses return a visible error rather than being truncated.

HTTP operations use existing synchronization locks and do not hold the bridge's local-operation semaphore during network waits. Local polling and acknowledged note saves remain usable during a slow sign-in. Closing stdin cancels outstanding requests and polling; the extension terminates an unresponsive owned child after a short shutdown grace period.

The only local submission-record addition is optional `repositoryId`, used to scope receipt reconciliation even after candidate deletion. Older records still load; when they lack that field, the candidate supplies scope. Legacy records whose candidate was already deleted can be reconciled through the existing CLI. `ProfessionalEventImportV1`, backend routes and authentication grants are unchanged. Core `Poll` and `SubmissionService.Sync` take optional ID filters; omitted filters preserve CLI behavior.

## Build and delivery

`npm ci`, `npm test`, and `npm run package` in the extension directory create a Windows x64 VSIX. The package bundles an untrimmed self-contained agent with .NET runtime **10.0.12**, dependency metadata and supplied third-party notices. Windows runtime dependency locks are separate `packages.win-x64.lock.json` files; ordinary solution lock files are unchanged. Git is the only separate capture runtime prerequisite. No Marketplace publication, user-profile installation or GitHub issue mutation is part of this delivery.

The Windows local-agent workflow now runs extension checks, builds the VSIX, installs it into an isolated VS Code profile, tests capture/recovery/restart and uploads the artifact. Remote CI success must be verified after an authorized push.

## Validation — 15 November 2026

Local evidence is under `.tmp/ide-validation/`; these are synthetic/disposable fixtures, not evidence of real user work.

- Agent suite: 55 passing cases, including bounded/strict protocol parsing, workspace isolation, consent changes, protected note recovery, revision conflicts, safe preview/queuing, selective synchronization, slow-auth cancellation and retry after a failed handshake. Existing Git, DPAPI, CLI, source-limit and delivery-recovery coverage remains in that suite.
- Backend: eight focused authenticated-import/native-client cases passed against a new disposable PostgreSQL cluster, including actual dynamic callbacks, account changes, server restart and duplicate-free receipt recovery. Browser interaction uses the existing controlled browser transport; these are not human OS-browser consent clicks.
- Extension: TypeScript compilation and two grouping/message-validation tests passed. All ten packaged installation/extension-host scenarios passed, including full VS Code restart; the report is `.tmp/ide-validation/vscode.json`.
- Native UI: inspected the installed webview in dark and Light Modern themes and a roughly 390-pixel editor pane. Fields/buttons wrapped without horizontal overflow. Context edited through Windows accessibility automation autosaved and a separate CLI read verified the acknowledged value. Tab navigation showed a visible focus ring.
- Packaging: installable Windows VSIX produced successfully; npm audit reports no known vulnerabilities for its locked tool dependencies. No runtime npm dependencies are shipped.

Remaining manual limits: a person should exercise the complete system-browser sign-in/consent and import journey in their own deployment, verify screen-reader behavior beyond the inspected accessibility tree, and confirm the selected paths suit real work. Other operating systems, remote/WSL/virtual workspaces, additional IDEs and structured reflection-session start/resume remain outside this increment. Automated runs used the locally installed VS Code 1.146.0; the declared minimum 1.100 has not been run locally.
