# Curated learning content and publication

## Current reading catalogue — 3 December 2026

The authored replacement is a reference library for practising developers, not an
introductory course or examination syllabus. See [the reading-library notes](content/reading-library.md)
for the structure, language policy and verification. Historical first-pack and fixture
records below describe earlier deliveries; they do not prescribe English-only content.

The backend expansion contains 447 concepts and 472 material localizations across
18 subjects. See [backend coverage and sources](content/backend-library.md) for
the current inventory and explicit language gaps. Each available language uses
the same concept identity; missing Russian sources are reported, not generated.
The following language notes describe the preserved original 80 readings.
Russian readings use the Russian Metanit source, with concise original explanations
and attribution rather than full article reproduction. English readings are companion
adaptations. Russian Microsoft references supplement the topics without a Metanit
reference. Navigation sections group concepts rather than adding assessed skills.
Prerequisites explain useful background; they never lock access or require completing
a course. Reading records remain unscored. Exercise selection and grading are unchanged.

English v1 definitions remain in `Content/Reading/history/packs.en.v1.json`. The corrected
English series uses revision 2; new Russian series use revision 1. Each language revision
retains its own digest and review/publication lifecycle. Actual release state is recorded
in the reading-library notes, separately from these authored definitions.

The original 80 language revisions were Published in the main database with Codex AI review
attribution. Use `--reading-library=validate|install|publish` through `Start-Local.ps1`
for this catalogue. Publishing requires `--reviewer` and `--notes` for the exact contents;
validation and installation do not constitute review. The historical first-pack CLI
examples below are not the current startup/default catalogue: `--learning-content`
now requires an explicit `--definition`, and `--learning-curriculum` is disabled.

Issue #8 extends the existing Phase 1 engine. Materials, exercises, hints, families, sessions and immutable attempts are reused. It does not add another learning engine or enable AI assessment.

## Version and review boundaries

`LearningPackVersion` owns a normalized, SHA-256-digested definition: the lesson, original source summaries, source-check dates, exercises, authored hints, objective answers, rubric criteria, accepted alternatives and misconceptions. The installed definition is immutable, including while it is a draft. Corrections create a new revision; logical exercise/family/concept identities remain stable across revisions.

An installed revision begins as **Draft**. A trusted maintainer records an identified reviewer, actual review notes and the exact content digest to reach **Reviewed**. Only that reviewed digest can become **Published**. Review is of the complete bundled set, including every reference and rubric; subordinate versions cannot be attached or changed after review. Source checks and successful tests do not constitute a human review. No learner-facing endpoint can review or publish content.

`ScenarioVersion` binds one existing `ExerciseVersion` to a `RubricVersion`. `ReferenceVersion` records the source URL, section, intended source version, check date and original summary. `RubricReference` uses composite foreign keys so a criterion cannot silently point to another pack's sources. Hints remain part of the immutable exercise version.

Each curated attempt stores its exact scenario and rubric IDs alongside its existing exercise version. A composite foreign key enforces that combination. Older fixture attempts keep null curated pins and are not retrospectively labeled as reviewed. PostgreSQL triggers retain curated versions, prohibit content edits, enforce state order and protect attempt pins. The original fixture library and its IDs remain intact.

New topic/material browsing, available-family counts, roadmap coverage availability and session selection admit only published curated revisions. Existing fixture behavior remains available. Starting a new session chooses the latest eligible published exercise revision; a newer draft does not displace a published version. Historical sessions and attempts resolve their original versions. New sessions record `selection-v1-variants` for the within-family tie-breaker; existing session policy records are retained.

## First pack and review artifact

The bundled pack is `dotnet-background-scopes`, revision 1, content locale `en`, targeting .NET 10 / EF Core 10. Its editable source is `backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/dotnet-background-scopes.v1.json`.

Read the [complete review copy](content/dotnet-background-scopes-v1-review.md) before approval. It includes the lesson, code, all five questions, hints, accepted answers, rubric criteria, alternatives, misconceptions and official source links. Authorship assistance is disclosed as Codex. No human reviewer is fabricated or preinstalled.

The five exercises occupy four families: an explanation/self-review, two related prediction variants sharing one family, an ordering question and a concurrency bug inspection. A five-item preview therefore reports four eligible families. A session never duplicates that family to fill a requested count. Equally ranked variants prefer the owner's less-practiced version, making the changed scenario reachable in later sessions without inflating family breadth. The explanation saves reasoning and an explicit self-review; it is not automatically graded. Existing material, practice and feedback screens render the pack without a new visual system.

## Maintainer commands

Build the Release solution and apply the additive migration first. The existing local launcher loads the ignored root `.env` without printing credentials. From PowerShell 7 in the repository root:

```powershell
dotnet restore backend/Sensei.sln --locked-mode -m:1
dotnet build backend/Sensei.sln -c Release --no-restore -m:1
& ./scripts/Start-Local.ps1 -Service Migrate

# Validate the bundled definition and print its pack ID/digest; creates no review.
& ./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-content=validate')

# Install the immutable draft; repeating the same definition is safe.
& ./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-content=install')
& ./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-content=inspect')

# Run only after the named reviewer has actually approved these exact contents.
& ./scripts/Start-Local.ps1 -Service Backend -BackendArguments @(
    '--learning-content=review', '--digest=EXACT_DIGEST',
    '--reviewer=ACTUAL_REVIEWER', '--notes=ACTUAL_REVIEW_FINDINGS'
)
& ./scripts/Start-Local.ps1 -Service Backend -BackendArguments @(
    '--learning-content=publish', '--digest=EXACT_DIGEST'
)
```

`--pack=UUID` selects an installed revision for inspect/review/publish. `--definition=ABSOLUTE_JSON_PATH` supplies another authored definition for validation/installation. The bundled JSON remains the default. These are local maintainer commands with database authority, not anonymous or ordinary-account content administration. The command exits without starting a web listener. Do not enter a real reviewer name merely to bypass the gate.

After publishing, sign in and find **Scoped dependencies in background workers** in Explore topics. Read its material, start practice, save a response and inspect the feedback. For the explanation, enter notes before revealing its checklist and choose a self-review rating. Future pack corrections require a new JSON revision and a fresh review.

## Read contracts and answer disclosure

- `GET /api/v1/learning/packs` lists published pack summaries using the existing cursor envelope.
- `GET /api/v1/learning/packs/{id}` returns a published manifest's reference metadata and scenario/version identities. Draft/reviewed revisions return 404. It does not disclose rubric criteria, hints or evaluator answers.
- `GET /api/v1/learning/attempts/{id}/rubric` resolves the authenticated owner's saved attempt to its exact rubric and cited reference versions. Another owner's attempt, an unknown ID or an older uncurated fixture returns 404.

The existing session presentation still excludes evaluator answers and rubrics before answering/reveal. Rubrics are available through the attempt endpoint only after an attempt exists. UI message catalogs remain separate from the pack's `Locale`; no UI translations or answer-language grading claims are introduced.

## Verification

`ContentPublicationTests` checks digest-specific review, required reviewer attribution, monotonic transitions and timestamp boundaries. `ContentPublicationIntegrationTests` covers valid authored definitions, idempotent draft installation, hidden drafts, rejected publication bypasses, reviewed dependency immutability, honest family counts, pre-answer disclosure, owner isolation, and exact historical rubric retrieval after a new revision. Existing migration tests also migrate a pre-learning database forward and verify retained identities/history.

Verified locally on 5 November 2026:

- Locked restore and Release solution build passed with zero build warnings/errors; EF reports no pending model changes.
- A fresh PostgreSQL 18.3 database passed all **95 integration tests**, alongside **62 unit** and **4 architecture** tests in one complete solution run. This includes forward migration from the historical schema and the new publication/pinning/variant tests.
- Client lint, **24 unit cases** and the production build passed. All **54 desktop/narrow browser journeys** passed against the final backend build, using Edge on Windows and a separate disposable browser database. The new lesson and self-review screenshots were inspected at desktop/narrow sizes.
- Bundled-definition validation, two idempotent draft installations, and the documented launcher argument forwarding passed. The actual bundled revision is still **Draft**, with digest `A75D70A587C3D589ABED38868258EEBC26ED514052AA3A9523757CE1EACD57F6`; synthetic review/publication tests use separate test keys and explicitly synthetic reviewer labels.

Evidence: `.tmp/issue8-clean-build.log`, `.tmp/issue8-clean-tests.log`, the three `backend/tests/*/TestResults/issue8-clean.trx` files, `.tmp/issue8-browser-final.log`, `.tmp/issue8-browser-evidence/`, and `.tmp/issue8-launcher-check.log`.

Docker startup was unavailable on this host. SQL verification instead used an isolated loopback-only native PostgreSQL 18.3 cluster on port 15438, in `.tmp/issue8-postgres/`. Its test binaries came from the [Zonky PostgreSQL test-binary distribution](https://github.com/zonkyio/embedded-postgres-binaries) through Maven Central; the publisher's checksum was checked. Archive SHA-256: `E1E2BB484F775C0B70FBDE39C69451A7A4925629A85D622F557FE6F60DE37BA1`. No Docker verification is claimed for this change. Normal CI retains its existing PostgreSQL container workflow.

The first shipped definition remains a draft until actual reviewer approval is supplied. Issue #8 is not represented as fully closed or published. No application database or real provider registration was changed; no live inference was performed. GitHub CI for this issue branch has not been run. Provider qualification, scheduled practice, downloadable offline packs, a content-authoring UI and broader curriculum remain separate work.
