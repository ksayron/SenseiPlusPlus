# Offline PWA learning and synchronization

Implemented locally on 10 November 2026. This record supersedes earlier statements that the web client has no offline database. Physical-phone acceptance remains open; the automated mobile checks use browser emulation.

## Product behavior

Open **Learn → Offline library**, explicitly enable device storage and download the library while signed in. Wait for **Ready for offline use**. The installed shell and account-scoped IndexedDB data support restarting the browser without the API, studying materials, all six existing exercise interactions, hints/reference/reveal, self-review, notes, session lifecycle, goals and downloaded roadmap traversal.

The initial downloadable pack is `personal-library`: a versioned bundle of the currently available fixture and published curated content, including roadmap definitions. It does not publish drafts or create human approvals. Downloading subsets, native applications, private experience/journal packs, organization content and new exam formats remain separate work. The existing deliberately missing-illustration fixture is represented by its explicit text fallback in the offline pack; real required illustrations must be packaged and verified.

The offline library also provides concept interests and a distinct profile self-assessment: `Unfamiliar`, `PartlyFamiliar`, `Confident`. These change practice priority; they do not become objective evidence. Goals, interests, roadmap context, available content and provisional review dates influence local session selection. Every family appears at most once in a session, and shortages remain visible.

Saved device work is provisional until confirmed by the server. Objective evaluation runs locally against the downloaded definition; the server reevaluates the original answer against the same exercise/scenario/rubric versions. Self-review, assistance, answer-aware retry and objective correctness remain distinct. No sync command creates optional AI work.

## Storage, packages and authority

- The build generates a service worker containing the versioned public shell, local fonts, application chunks and install icons. Private API/authentication responses are never placed in Cache Storage. Public hashed shell resources ignore `Vary` on cache lookup, so preview-server CORS headers cannot break offline module loading.
- IndexedDB schema version 2 keeps workspaces isolated by owner. An answer/draft operation and its local sequence are committed in one read/write transaction. Browser restarts retain immutable packages, pending operations, canonical snapshots, received receipts, resolved conflicting edits and image blobs. Migration from schema 1 adds defaults without deleting user records.
- Package download stages bytes in memory, verifies the manifest's UTF-8 byte count, SHA-256, schema, evaluator/policy compatibility, exercise/material dependencies and all required embedded assets, then activates a version in one IndexedDB transaction. Failure retains the old active package and pending work. Old package versions remain available for historical/pending sessions; selection of new sessions uses the active manifest only.
- Required images are supplied by the maintainer in `Learning:Offline:Assets` as `Url`, `ContentType`, `Base64`. Supported formats are PNG/JPEG/WebP/AVIF. Their bytes and hashes travel inside the authenticated package, without server-side URL fetching or third-party browser requests. Original external reference links still require a connection.
- An offline-enabled account can open its saved learning before any network response. New online sign-in still requires server authentication. A missing/expired session does not erase local work; synchronization rechecks `/auth/me` and the current owner before sending operations. Browser session cookies may disappear after a complete browser shutdown, requiring sign-in before sync.
- Sign-out or local locking removes the selected offline owner and broadcasts the change. Another account cannot view or submit the previous account's cached work through the application. Pending work is retained under its original owner; sign-out offers export/sync. Same-origin browser storage is not encryption or protection from a compromised device.
- Storage failures never acknowledge a device save. The library requests persistent browser storage where supported, shows content size/site usage, and offers JSON export. Removal with pending work requires a current export and an explicit removal action. Export authorization becomes stale when new local operations are created.

## Synchronization contract

All routes require the existing authenticated principal. Cookie mutations retain antiforgery protection and `X-Expected-Owner` validation; existing online learning routes retain their ETag/`If-Match` contract. The generated OpenAPI document includes the new contracts.

| Route | Behavior |
| --- | --- |
| `GET /api/v1/learning/offline-packs/` | Current available package manifest, content version and immutable version pins |
| `GET /api/v1/learning/offline-packs/personal-library` | Authenticated manifest plus exact content bytes; records the versions issued to this owner |
| `POST /api/v1/sync/devices` | Register an opaque, owner-bound UUID device ID |
| `POST /api/v1/sync/push` | At most 50 operations; each receives `accepted`, `rejected`, `conflict` or `deferred` |
| `GET /api/v1/sync/pull?cursor=…` | Next owner-ordered projection page, opaque cursor, tombstones and `hasMore` |
| `GET /api/v1/sync/snapshot` | A consistent complete owner snapshot and current watermark for initial download/reset |

Operations contain UUID, schema version, device ID, local sequence, recorded device time, kind, aggregate ID, optional `baseVersionToken`, payload and dependency IDs. Device information is provenance, not authentication or a trustworthy clock. The client batches by count and encoded byte size below the existing 256 KiB body limit.

Accepted command data, evidence and a durable `(owner, operationId)` receipt commit together. A lost response can be retried unchanged; altered content under the same ID conflicts. A failed domain operation rolls back before its safe rejection receipt is stored. Dependent operations defer rather than disappear. A bounded predecessor chain keeps dependencies small even with frequent draft saves.

The supported commands are `session.create`, `session.command`, `goal.save`, `goal.archive`, `roadmap.enroll`, `roadmap.update`, `profile.assessment`, `profile.interest` and `material.view`. Acknowledgement, factual approval, evidence-status changes and organization administration remain authoritative online operations.

Snapshot capture and package construction use PostgreSQL repeatable-read transactions with bounded serialization retries. Owner locks order learning commands, snapshots and feed watermarks. The initial feed retains 100 ordered complete projection pages; it deliberately favors correctness for the personal application over a delta-compression framework. It captures the latest committed state on pull, including retained learning history. Old/unknown/foreign cursors require a fresh snapshot; operation receipts do not expire with this feed window. The client fetches all available pages before atomically replacing its snapshot/cursor and acknowledging accepted operations. Pending input is preserved and rebased.

Different devices can upload distinct active sessions: the old unique-active-session database index was replaced by an owner index. The ordinary online start command still offers recovery of an existing session. Client-generated session/item/attempt IDs stay stable through replay, with server validation of owner, issued content, scope and answer provenance.

Goals, profile assessment, interests and roadmap edits use separate base versions. Different identifiers merge independently. Concurrent edits preserve the server version and original local payload; the conflict screen shows both. Applying a local edit to the current version creates new operation IDs and retains the original conflict in the export. Archival/deactivation tombstones prevent stale writes from restoring removed data. Rejecting a conflicting session edit preserves its original input for export instead of overwriting completed answers.

Foreground sync runs on launch, focus/resume, network restoration and local changes, with a manual **Sync now** action. Background Sync API availability is not required. An in-flight operation cannot send under a newly selected owner; deleting device storage also prevents later in-flight responses from repopulating it.

## Review policy

`Learning:Offline:ReviewIntervals` configures increasing positive day counts; defaults are **1, 3, 7, 14, 30**. The version is `review-v1:<intervals>`. A first unassisted correct objective answer starts step 1. A later due success in a distinct session advances a step; an objective error resets to step 1. An early success does not advance. Assisted successes and answer-aware retries do not advance, and flashcard self-review does not create an objective schedule. Only the first eligible objective observation per concept/session participates.

Authoritative dates use server receipt time. Offline dates remain provisional; device time cannot establish spaced successes, so local projection retains the last confirmed step (or resets after an objective error) until the server admits an advance. The existing owner/concept **72-hour positive self-review allowance** is unchanged and remains separate from review scheduling. No aggregate technology mastery percentage or knowledge decay is introduced.

## Run and verify

Apply migrations against the intended local database before starting the updated backend. The migration chain adds owner-bound preferences, devices, issued packages, receipts, snapshot heads/feed pages and permits independent device sessions. It does not remove existing answers or PostgreSQL/RabbitMQ volumes.

```powershell
dotnet build backend/Sensei.sln -c Release --no-restore -m:1
./scripts/Start-Local.ps1 -Service Migrate
# Run in separate terminals, using the existing private .env configuration:
./scripts/Start-Local.ps1 -Service Backend
./scripts/Start-Local.ps1 -Service Client -Offline
```

`-Offline` builds and serves the production PWA at the configured local origin. Ordinary `-Service Client` remains Vite development mode. Returning to development removes only the public shell worker/cache and retains IndexedDB. Phone use needs a trusted HTTPS origin reachable for the initial download/sync; plain LAN HTTP is not an install/offline-worker deployment. No public tunnel or paid service is provisioned.

Automated browser tests use an isolated PostgreSQL database specified by `SENSEI_OFFLINE_TEST_POSTGRES`, apply migrations first, then run:

```powershell
cd client
npm run build
npm run test:offline
```

The test default is a disposable database on localhost port 15432; it is not created automatically. Windows verification used installed Edge via `PLAYWRIGHT_CHANNEL=msedge`; CI installs Playwright Chromium. Shared schedule vectors live in `shared/offline-policy-v1.json` and are consumed by C# and TypeScript tests.

Recorded local verification: backend build; 64 unit, 4 architecture and 99 PostgreSQL API integration tests passed; 12 backup tests passed with 5 environment-dependent backup cases skipped. Client lint/build and 36 unit tests passed. Twelve production-PWA browser scenarios passed on desktop and Pixel 7 viewport emulation: full browser shutdown/relaunch offline, lesson/practice/hint/self-review, goals/preferences/roadmap persistence, exactly-once replay, interrupted update, storage failure, lost push response, cursor reset, expired sign-in, owner switch, schema upgrade and conflict/tombstone recovery. The UI retains Coastal/Coastal Night and existing components; the targeted design detector reported no findings. These are local results, not GitHub CI results.

Forty existing online-learning browser scenarios also passed across desktop/narrow layouts. A separate desktop acceptance check verified that both isolated API (5063) and preview (4173) processes had stopped, reopened the cached application without simulated offline mode, created a practice session, saved a draft, fully closed the browser and reopened the same saved draft. Evidence is in `client/test-results/offline/servers-stopped-save.png` and `servers-stopped-restart.png`; ordinary offline journey screenshots are stored per viewport beside the test traces. No application data/volumes from the main local database were used for this verification.

Remaining acceptance: no physical phone was connected (ADB listed an emulator only). Physical airplane-mode/backend-off testing, Safari/iOS storage behavior, production hosting and a full screen-reader audit are unverified. Browser storage eviction remains possible and is disclosed in the interface. Native Android/Windows clients, offline experience journals, organizations, exam formats, multidimensional estimates and decay remain outside this delivery.

## Demo rehearsal — 17 November 2026

The current production build passed the complete **12/12** desktop/Pixel 7 emulation suite against a fresh PostgreSQL 18 database, in 1m6s. The first separately repeated desktop restart/reconciliation case also passed. The earlier 90-second timeout from the 16 November readiness audit did not recur; no root-cause fix for that earlier timeout is claimed.

The checked scenarios cover browser close/reopen offline, materials/practice, saved input, exactly-once reconciliation, failed download/storage, lost response, cursor reset, expired login, owner switch, schema upgrade and explicit conflict/archive handling. Logs: `.tmp/demo-content-20261117/offline-rehearsal.log` and `offline-full.log`; artifacts: `client/test-results/offline-rehearsal-full/`. The API and preview remained running during this automated suite while Playwright disabled browser networking; the separate historical server-stopped check above was not repeated here. Physical-device acceptance remains open.

Browser fixtures now use a strict preview port so an occupied port fails immediately. Database-backed online browser files run sequentially against their shared catalogue. These local orchestration changes do not establish remote CI or hosted-device acceptance.

An additional regression check passed **2/2** (desktop/narrow): `navigator.onLine` remains true while every API/health response is deliberately held pending. Downloaded learning opens, a preference and practice draft save locally, and their exact operation IDs survive reload without waiting for the server. The test releases its intercepted requests during cleanup. This simulates a stalled server rather than physically stopping the host process. Evidence: `.tmp/demo-content-20261117/offline-server-stalled.log` and `client/test-results/offline-server-stalled/`.

The closing verification then passed the complete expanded suite **14/14** in one run, including both stalled-response cases, against the production build after Docker/PostgreSQL had restarted. Log: `.tmp/demo-content-20261117/closing-offline-final.log`; artifacts: `client/test-results/closing-offline-final/`. A preceding startup attempt failed while Docker Desktop was off and is retained in `closing-offline.log`; it is not counted as a pass. The parallel online verification used a separate database/host/port and passed **72/72**. The main local database retained all 27 Draft curriculum revisions.
