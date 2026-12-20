# Practice scenarios and independent estimates

The schema-2 online web runtime replaces the schema-1 practice entry points. The built-in catalogue has 53 bilingual exercises. Published action sequences from Practice builder appear in the same catalogue. Existing editorial packs are not published or marked reviewed by this change.

## Run locally

1. Build the isolated executor: `docker build -t sensei-practice-runner:2 backend/practice-runner`.
2. Build the backend and apply EF migrations with the normal local database configuration. Migration `20261205222001_PracticeScenariosAndAssessmentReset` deliberately deletes the old invalid test assessments and queues. Its explicit table allowlist preserves accounts, account links, organizations, settings, concept/material identities and reading state. Reversing the migration cannot recover deleted test results.
3. Start the backend and client with `scripts/Start-Local.ps1`. Development enables `PracticeRunner:Enabled`; the image must already exist. Open `/practice`.

Run connected acceptance with `./scripts/Test-ConnectedPractice.ps1` after installing the existing backend/client dependencies and building the executor image. It creates/migrates a separate `sensei_practice_*` database, installs scenario concepts through the API fixtures, then runs the browser against a real backend and Docker executor. The main application database is not used for test accounts or attempts.

Outside Development/Testing, the new routes require `Practice:PreviewEnabled=true`. This is an explicit draft preview, not editorial publication. The C# worker separately requires `PracticeRunner:Enabled=true` and access to a Linux Docker engine. Native clients and offline schema-1 session/sync writes receive `410 practice_schema_retired`; reading remains available. No offline fallback executes new scenarios.

## Runtime contract

`GET /api/v1/practice/scenarios?locale=ru|en` lists scenarios with their course, chapter, assessed concept, format, step count, estimated difficulty and compiler requirement. Difficulty is a display heuristic based on format and number of steps. The detail endpoint returns the authored article and primary sources. `POST /runs` uses an operation UUID as run identity and pins the full server-only definition, localization, content digest and transfer variant. Existing runs keep their pinned definition after content edits.

The run index groups unfinished sessions and completed results separately. The client initially displays three of each. A versioned `DELETE /api/v1/practice/runs/{id}` discards an ungraded draft. A queued or running code job, a graded result or a completed session prevents deletion.

Run commands are `save`, `hint`, `reference`, `experiment`, `submit`, and `next`. They require a strong `If-Match` token from `HttpContract.VersionToken(version)`, plus an operation UUID. Receipts bind that UUID to the owner, run and request digest. Reusing it with another payload fails. Drafts, help, predictions, event traces and feedback persist server-side. The client never sends correctness or help weights. Hidden answers are omitted from run presentations.

Graph state contains prepared component connections, acknowledgement timing and atomic deduplication. Failure experiments require a prediction and distinguish stopping before the write from stopping after commit but before ack. Changing the model invalidates its experiment coverage. Both windows must be tried during learning. The final refund simulation lets learners try the handler before submitting it for grading. The ungraded builder uses a separate board.

Code tests are queued from the saved source. Results bind the run, step, source digest and test version. Edits invalidate an older passing job. Learning permits repeated tests; transfer submission locks the source and runs its checks once. An infrastructure failure/cancellation permits retrying the same saved source. A transfer result and its practice evidence commit together, even if the browser closes.

## C# execution boundary

Only the trusted host controller invokes Docker. It supplies a fixed project, prebuilt contract assembly and test harness; the learner can edit only `Solution.cs`. No project file, package reference, command, filename or container option comes from the learner.

Each job gets a fresh non-root container, no network, a read-only image, no capabilities, no privilege escalation, no host mounts/socket/application secrets, 1 CPU, 1 GiB RAM without additional swap, 96 process/thread slots, and bounded temporary filesystems (128 MiB work, 16 MiB temporary). Core dumps are disabled. Output is drained but retained up to 8 KiB. A 45-second deadline and cancellation remove the container; its sleep process also has a 90-second bound. The build disables compiler/build servers.

The controller compiles C# and checks harness observations: singleton identity, one distinct WorkUnit per operation, exactly one execution, disposal before returning, concurrent calls, and disposal/recovery after an exception. A printed “tests passed” string is not accepted. Compilation or test failure is distinct from an unavailable executor, cancellation or resource failure. Containers provide a local execution boundary; deployment to a public hostile-code service needs its own host/kernel isolation assessment.

## Two estimate channels

Practice uses only completed transfer cases. Learning, reading and self-review do not update it. Correctness stays separate from evidence weight: no help `1`, hint `0.5`, revealed reference `0.25`. The estimate is the weighted mean of the latest result per scenario family, bounded to 20 families per concept. One assisted correct result can therefore yield 100%; that percentage is an estimate, not certification.

Work experience uses exact agent-proposed next values. Own-project checks fetch the current experience value/version and reset epoch, then ask the model for an explicit update against that baseline. Practice values are not sent. Question scores are retained for feedback but never substituted for the experience update. The server checks the baseline with compare-and-swap and rejects a stale epoch, stale value/version or missing proposal. A stale report must be reassessed.

Own-project and approved corporate updates use the same retained experience state and sanitized report lineage. Corporate capabilities, consent and privacy boundaries remain in place. Replacement and deletion invalidate dependent reports. Raw own-project answers remain in their existing code-check history. The profile exposes `practiceEstimate` and `experienceEstimate`; the compatibility `estimate` field means practice only.

## Content and review

Authored definitions live in `PracticeCatalogue.cs`; registered evaluators implement graph, choice and C# actions. Authored expressions are never executed by the web API. The article uses stable material key `backend-source:rabbitmq`; its content and sources participate in the pinned definition digest. The library acknowledgement material links to the draft article and mini-lesson. New content/localization changes create a different digest and remain Draft pending review.

Primary references: [RabbitMQ acknowledgements](https://www.rabbitmq.com/docs/confirms), [RabbitMQ reliability](https://www.rabbitmq.com/docs/reliability), [.NET service lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes), [HTTP idempotency](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2.2).

## Verification record

Verified during implementation: backend build without warnings; transfer-policy unit tests; three real Docker executor tests, including two valid solutions, lifetime/disposal failures, cancellation/output flooding and the container boundary; two practice API tests against an isolated PostgreSQL database; 39 Release agent tests; 68 client tests, lint and production build; RU/EN light/dark graph/editor browser flows on desktop and phone.

On 6 December 2026, the reset migration was verified against disposable PostgreSQL and then applied to the main application database, including its three pending prerequisite migrations. All 24 reset tables were empty afterward. Counts and content fingerprints of all 57 pre-existing tables outside the reset allowlist were unchanged: 555 accounts, 12 organizations, 249 material identities, 472 localizations, 551 concepts and 10 reading-state records were retained.

The targeted PostgreSQL practice, reset, publication, reading and account-link checks passed. Obsolete schema-1 write expectations were updated to explicit retirement checks while retaining historical-content pinning and publication guards. A connected browser run completed all three scenarios with real server persistence, draft recovery, C# compilation/testing and transfer grading; only practice changed. Test accounts and results stayed in a separate database.

A real external model-provider call remains unverified. Draft content has not received human editorial approval; it remains Draft. Native/offline execution is outside this release. These are release boundaries, not passed checks.
