# C# foundations to distributed systems — curriculum increment

Historical release: the [26 November publication record](content/csharp-engineering/publication-2026-11-26.md) describes the former 23-topic curriculum. It was retired from the main database on 2 December 2026, including its roadmaps, exercises and evidence, under the owner's explicit reset. The current replacement is the [bilingual developer reference library](content/reading-library.md). Commands and verification below are historical; `--learning-curriculum` is now disabled.

Prepared locally on 16 November 2026; beginner/demo revision prepared on 17 November. Content language: **English**, explicitly selected by the owner.

The [complete curriculum and review index](content/csharp-engineering/README.md) contains **23 current lessons, 138 scenarios, 23 manual labs** and an ordered prerequisite graph. The original 20-pack v1 catalog remains unchanged. This is the first survey/practice spine of the requested beginner-to-senior-topic path. It does not claim that a short survey constitutes a complete beginner education or establishes senior engineering ability.

The [17 November demo review](content/csharp-engineering/demo-review-2026-11-17.md) identifies seven exact release candidates, their full review copies and a five-step beginner roadmap. It records Codex editorial findings separately from the pending human publication review.

## Learning path and scope

| Track | Topics |
|---|---|
| Foundations | Run/change/repair a first program; expressions/types; conditions/loops; methods/input validation; values/references/null; objects/interfaces/generics; collections and cost; LINQ execution; exceptions and resource ownership |
| Backend | Async/cancellation; shared concurrent state; behavior-focused tests; HTTP/middleware; DI/scopes; SQL/EF querying, transactions and durable constraints |
| Engineering | Identity/resource authorization/browser security; performance and observability; architectural boundaries and trade-offs |
| Systems | Cache-aside, scale and partitioning; delivery/idempotency/outbox; replica lag/quorums/consensus; retry budgets/circuit breakers/sagas; submission-service system-design capstone |

The [research record](content/csharp-engineering/research.md) compares highly starred learning, .NET and system-design repositories. Repository popularity guided discovery and breadth. Technical answer keys cite primary references, not star counts. No external README, diagram, Anki deck or implementation was imported into the learner content. Original summaries and examples were authored with Codex assistance; references retain URL, section/version and check date.

For additional depth, expand Git, full syntax practice, numerical behavior, SQL modeling/joins/index plans, networking, GC/memory, algorithms, deployment/CI, SLOs and formal consistency models into focused packs and larger projects. The short survey exposes those areas only where its stated objectives say so.

## Adaptation to existing formats

| Existing format | Use in this curriculum |
|---|---|
| Flashcard | Explain a mechanism or defend a design under stated assumptions; write first, reveal checklist, self-review. Text is saved without automatic technical grading. |
| Prediction | Trace code or a failure timeline; perform a capacity/quorum calculation with explicit units/assumptions. |
| MultipleChoice | Select supported guarantees and reject attractive overclaims. |
| Ordering | Follow a specified lifecycle or protocol with explicit dependencies; no arbitrary universal architecture ordering. |
| Matching | Distinguish responsibilities and nearby concepts. |
| BugSpotting | Identify a concrete defect in code or a protocol; include correct snippets where **No issue** is the right answer. |

Each lesson has five objective scenario families plus one explanation family, with authored hints, feedback, a criterion, references and stated assumptions. Answer choices use a deterministic shuffle; their position does not encode the answer. Three/five-item topic sessions work; ten-item sessions truthfully report limited family breadth. Open system-design judgment is not reduced to a universal binary grade. The mini-labs are manual assignments; the app does not claim to execute a user's solution.

## Files and reproducible authoring

- Editable source: `scripts/Build-LearningCurriculum.py` and `scripts/learning_curriculum_demo.py` (standard-library Python only).
- Runtime resources: `backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Curriculum/`.
- Full human-readable lesson/question/key/rubric copies: `docs/content/csharp-engineering/review/`.
- Research metadata: `docs/content/csharp-engineering/research/`.

```powershell
python scripts/Build-LearningCurriculum.py
python scripts/Build-LearningCurriculum.py --check
python scripts/Test-LearningDemo.py
dotnet build backend/Sensei.sln -c Release --no-restore -m:1
```

The optional `difficulty` field is omitted when absent. The original background-worker pack's immutable digest remains `A75D70A587C3D589ABED38868258EEBC26ED514052AA3A9523757CE1EACD57F6`. New beginner/intermediate/advanced packs label both concepts and exercises correctly. No schema migration is added.

## Install and review

The existing human-review boundary remains in force: generation, source checks and passing tests do not constitute human approval. **Distributed packs are Draft; this increment does not auto-publish them or substitute a synthetic reviewer for the owner.** Existing fixture content and its history remain intact.

Use the existing local launcher with the intended database already migrated. It reads the private `.env` without printing credentials:

```powershell
# Validate the bundled set and print exact per-pack and curriculum digests.
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-curriculum=validate')

# Install immutable drafts; rerunning resumes safely after interruption.
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-curriculum=install')

# Inspect the separate five-step beginner demo instead of the full catalog.
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-curriculum=validate', '--scope=beginner-demo')
```

Read a pack's complete review copy and record real identified review notes for that exact digest. The existing `--learning-content=review` and `publish` commands accept `--pack=PACK_UUID` and `--digest=DIGEST`; `review` additionally needs `--reviewer=NAME` and substantive `--notes=...`. Use the IDs/digests printed by validation, not an old example. Packs can be reviewed/published independently and then appear as topics; no learner-facing review endpoint is introduced.

```powershell
# Example placeholders: replace only after reviewing the exact named pack.
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-content=review', '--pack=PACK_UUID', '--digest=PACK_DIGEST', '--reviewer=REAL_NAME', '--notes=ACTUAL_REVIEW_NOTES')
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-content=publish', '--pack=PACK_UUID', '--digest=PACK_DIGEST')

# After every included pack is published, activate the connected roadmap.
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-curriculum=activate', '--digest=CURRICULUM_DIGEST')
```

Activation checks every installed pack's exact digest and Published state. The roadmap identity binds the ordered manifest and all content digests; repeating activation does not duplicate stages or prerequisites. A changed pack or manifest produces a different roadmap identity rather than editing existing enrollment history. Prerequisite edges point from prerequisite to dependent, matching the existing catalogue. Roadmap thresholds retain the existing three objective families/two sessions/.8 correctness policy; they measure limited practice evidence, not professional seniority.

## Validation — initial 16 November increment

Verified locally on 16 November 2026:

- Release backend solution build: passed, zero warnings/errors.
- Curriculum and publication integration tests against PostgreSQL 18: **10/10 passed**, including all six answer formats, immutable revision compatibility, hidden/idempotent draft installation, exact-publication activation gates and the 20-stage prerequisite graph.
- Backend unit tests: **64 passed**; architecture tests: **4 passed**.
- Browser checks: **4/4 passed** across desktop and Pixel 7 narrow viewports. The beginner and capstone lessons render without page overflow; an objective answer and its feedback survive reload. Screenshots were inspected locally.
- Reproducible generated-content check, mobile contract check and client lint: passed.
- Seven representative C# traces were compiled and executed separately; their results match the answer keys. This does not execute the manual labs or every learner solution.

Automated publication uses **renamed synthetic copies in disposable databases**, never human approval of the distributed originals. Remote CI and the full application regression suite were not run for this increment. Passing these checks does not replace editorial review or establish completeness of the learning path.

## Local installation — 16 November

All **20 original packs are installed as Draft** in the local Compose database. Its schema was behind the checked-out application: a pre-install PostgreSQL dump was saved privately under `.tmp/curriculum-validation/sensei-before-curriculum-20261116.dump`, then the five existing pending migrations were applied successfully. This increment introduced no migration.

No original pack was reviewed or published, and the learner roadmap has not been activated. The content becomes learner-visible through the existing review/publication workflow above. For Wednesday's demo, review the first-program/value-semantics slice first, then one backend or systems slice; the full roadmap requires every included pack to be published.

Validated curriculum digest: `486F0AA57118E39BEF74B10BB5ED9DB53F7F0FF43AFF35C691236FC7AFF58C58`.

Bound roadmap ID: `866c5b71-2fc6-028c-5d80-c230cd778277`.

The local installation log also records each pack UUID and digest in `.tmp/curriculum-validation/local-install.log`. Run validation again before recording a real review; do not approve a different revision using these identifiers.

## Demo revision — 17 November

The current default catalog is revision 2: **23 lessons / 138 exercises**. Four existing packs have new immutable revision 2 definitions; three beginner bridge packs have revision 1. All 20 original v1 definitions and the original catalog retain their exact identities and digests. The loader can still load catalog revision 1 for historical compatibility checks.

The full current catalog digest is `7CFED85C288AB604649ED7762F2ABD6E24C1D83DE5AF1D6951FEA330946C4219`, roadmap `7a5cdd6f-4512-754d-7e1b-8360ad4bc11b`.

The separate `--scope=beginner-demo` uses the exact first five current packs. Its digest is `67B2DD05B564F6E02102B2816149DA7C31C75F79EE419F6B0C9433B4FB1C9AFD`, roadmap `de780509-d9bc-534e-9c4a-693b12e3a1bc`. It can activate after those five exact revisions are published, without requiring all systems packs. Async and messaging can be demonstrated as independent topics after their own reviews.

All 23 current packs were installed locally as Draft, retaining the four replaced v1 drafts (27 installed revisions total). A private pre-install dump is retained in `.tmp/demo-content-20261117/sensei-before-demo-content-20261117.dump`. No migration was added or required. No original reviewer or approval was fabricated; publication and roadmap activation remain pending under the project's existing human-review policy.

Local checks for this revision:

- Release backend build: zero warnings/errors.
- Curriculum/publication integration checks: **12 passed** against PostgreSQL 18, including historical catalog digest, prerequisites and draft-safe discovery metadata.
- Exact learner examples: **26 runnable cases passed**, plus the intended CS1002 compiler error.
- Backend unit tests: **64 passed**; architecture tests: **4 passed**.
- Client unit tests: **36 passed**; lint and production build passed.
- Generated-content check passed.
- Final browser run on a fresh isolated database: **18/18 passed** on desktop and Pixel 7 narrow viewports. This covers all seven revised/new demo topics plus the capstone, durable feedback, wrong-answer history, an answer-aware correction and unchanged objective evidence after that correction. The narrow first-lesson and correction-summary screenshots were inspected.
- Full API integration regression on a separate fresh PostgreSQL 18 database: **119/119 passed**, no skips, in 4m14s. Remote CI was not run.
- After the [mobile reading refinement](31-mobile-learning-reading.md), curriculum and authentication browser checks passed **30/30**, including the same 18 curriculum checks. Separate production-PWA acceptance passed **12/12**; original drafts remain excluded from learner downloads.
- The final complete sequential online suite passed **72/72** on a fresh database; the complete production-PWA suite passed **14/14**. An earlier online run had two fixture-path failures when launched from the repository root. Paths now resolve relative to the test module; the targeted confirmation and final full run both passed. Logs: `closing-online.log` and `closing-offline-final.log`. See the [demo rehearsal](32-wednesday-demo.md) for all current evidence and limits.

Evidence is under `.tmp/demo-content-20261117/` and `client/test-results/curriculum-demo-final/`; only synthetic renamed packs are published by automated acceptance tests. A first browser run had 17 passes and one HTTP 500 from topic browsing; the final run uses a fresh isolated browser database and checks HTTP responses explicitly. The initial failure did not recur; no root-cause fix is asserted, and it remains recorded rather than counted as a pass.
