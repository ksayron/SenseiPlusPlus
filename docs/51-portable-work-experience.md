# Portable Work experience — issue #71

The product owner accepted the contract and implementation scope on 7 December 2026. This records the local implementation; it does not assert that these working-tree changes have been published, merged or deployed. The [ADR](b2b/personal-work-knowledge.md) defines ownership, privacy and migration boundaries. Existing unrelated working-tree changes were preserved.

## A. Typed portable evidence

Implementation issue: [#80](https://github.com/ksayron/SenseiPlusPlus/issues/80).

A code change can establish observed technology without establishing assessed understanding. Manual and AI authorship use the same understanding criteria. Reports retain distinct facts for technology observations, explanations received, reported corrections, reasoned finding disputes, answer/model assistance, assessed understanding and optional independent application. Reported actions and unknown outcomes never become verified business results. The agent proposes exact concept values; the server validates them without converting all facts into a universal score.

Acceptance criteria:

- [x] Schema 2 validates typed per-concept evidence and optional reported activities; schema 1 retains its original serialization and digest.
- [x] Only unexposed, unassisted understanding evidence supports an estimate change. After answer help, a fresh changed case is additionally required. Independent writing is not required.
- [x] Observation-only saved reports contribute labelled public technology evidence, history and suggestions without creating a numeric estimate.
- [x] Personal excludes corporate code, Q/A, finding text, URLs/internal names and raw attempts. Structural checks remain limited; the owner reviews the exact complete permitted payload.
- [x] RU/EN report views distinguish facts, assistance/exposure, proposed values and history-only outcomes; Practice and company access remain separate.

Implementation: shared `WorkKnowledgeContract`, agent `WorkKnowledgeAssessment`/`CodeReportService`, backend `WorkKnowledgeProjection`, Personal Profile and agent report preview.

## B. Adaptive understanding quiz

Implementation issue: [#81](https://github.com/ksayron/SenseiPlusPlus/issues/81).

Acceptance criteria:

- [x] Tiny changes participate; valid questionnaires contain 1–10 questions. Complexity guides count; padding to a fixed minimum is not required.
- [x] Original graded answers remain immutable. Per-question assistance and prior exposure survive restart and report generation.
- [x] Helped answers request a fresh changed case, linked to the original question. An exposed rubric or repeated answer is not fresh evidence.
- [x] Follow-ups share the ten-question maximum. At the cap, finish feedback without fabricating eligible evidence or changing unsupported estimates.
- [x] Reassessment records exposure and cannot bypass the fresh-case rule. Lead delivery requires completion, not a pass score.
- [x] Both one- and ten-question sessions validate; zero and eleven are rejected without persisting a bad session.

Implementation: shared `CodeQuizContract`/`ReportCardContract`, agent `CodeQuizService`, local-agent quiz UI. Practice redesign and AI detection remain outside #71.

## C. Prepared Personal reports after Work access ends

Implementation issue: [#82](https://github.com/ksayron/SenseiPlusPlus/issues/82).

Acceptance criteria:

- [x] Preparation occurs only after a sanitized immutable report reaches the original Personal pending inbox under valid Work access, company policy, linking and review-scoped consent. Local-only drafts do not qualify.
- [x] Store immutable authorization, preparation time, policy version and pinned snapshot; later snapshot refresh does not mutate the prepared report.
- [x] The original Personal owner can confirm the exact prepared report after authorization expiry, restriction, unlinking, policy withdrawal, offboarding, Work deletion or security-stamp rotation. Another owner receives no access.
- [x] New staging still fails after permission ends. No automatic Personal local queue or rerouting exists.
- [x] Bind the exact report and application effect to preview. Changed values, versions or family head require a refreshed preview (412).
- [x] If any dependency is stale, save the whole report as `HistoryOnly`, with every proposal unapplied and current estimates preserved. No partial application/rebase occurs.
- [x] Repeated confirmation is idempotent. Declining/deleting history-only data does not roll back estimates. Applied report withdrawal retains its dependency-aware recovery.
- [x] Legacy pending migration reconstructs only recorded preparation, leaves unknown provenance unknown and refuses destructive downgrade.

Implementation: backend `WorkKnowledgeService`, immutable `PreparationJson`, migration `20261207184613_PortableWorkEvidence`, Personal confirmation UI.

## D. Confirmed team-lead report delivery

Implementation issue: [#83](https://github.com/ksayron/SenseiPlusPlus/issues/83).

Acceptance criteria:

- [x] Explicit sending confirmation freezes a protected local queue entry before the first network attempt, with the exact payload, digest and original account/server/company/project/repository.
- [x] A temporarily unavailable/restricted account retains the report. Retry runs with backoff while the web/IDE agent runs and after restart. A stopped agent cannot deliver in the background.
- [x] Lost receipts replay the original identity. Account switching hides another owner's entries and never reroutes delivery. Concurrent delivery uses a per-report lock.
- [x] Generic authentication/network/403 failures stay waiting; only an authoritative permanent-revocation reason blocks automatic attempts. Revoked credentials may yield only an ambiguous 401, which remains waiting for the original account; the agent does not infer permanent departure from it.
- [x] Keep developer-reported completion, device confirmation and first server receipt separate. Unknown legacy confirmation remains unknown. HOTFIX never invents quiz completion.
- [x] Sending confirmation is dispatch metadata, preserving exact legacy payload digests. Server receipt/retention continues from first acceptance.
- [x] Personal transfer is independent and never automatically queued. No new local retention interval is introduced.

Implementation: protected `WorkReportOutbox`, report/HOTFIX services, local web/IDE retry pump, Work report detail dates and RU/EN queue UI.

## Verification

Verification uses real Git staging and a model/HTTP harness in the agent tests, real PostgreSQL plus cookie/native authorization in backend integration tests, and controlled API fixtures in browser tests. Browser fixtures verify interactions and layout; they do not establish live provider or corporate-network behavior.

- Full local-agent suite: 115 passed before the final legacy-date test; the focused final outbox run passed all 4 cases, including the added legacy-date case. The final affected Work quiz, knowledge and delivery run passed all 36 tests after the remaining code changes.
- Selected account-link and Work-report integration suite: 29 passed against an isolated native PostgreSQL test database. Prepared-report cases cover all seven permission endings, exact preview refresh, history-only save/deletion and observed technology without a score.
- Main client: 68 unit/copy tests passed. Both clients build and lint successfully; existing chunk-size warnings remain.
- EF reports no pending model changes. The additive migration preserves original payload digests and rejects downgrade when preparation/confirmation data exists.
- EN/RU desktop and phone browser coverage includes fresh cases, queued lead delivery, post-departure history-only save and observed-only suggestions. See test sources for exact assertions.

The seeded legacy-preparation migration test passed against a separate disposable database, including post-revocation confirmation and guarded downgrade. Final EN/RU runs passed all 8 Personal history/observation cases, 4 fresh-case cases and 4 queued-lead cases across desktop and phone. Those layouts were visually inspected. No live external model, corporate VPN/provider round trip, production deployment or migration of the regular development database was performed.

Test sources: `agent-spp/tests/Sensei.LocalAgent.Tests/{AdaptiveQuizTests,WorkReportOutboxTests,WorkQuizTests,WorkKnowledgeTests}.cs`, `backend/tests/Sensei.Api.IntegrationTests/PortableWorkKnowledgeTests.cs`, `client/e2e-ui/account-link-knowledge.spec.ts`, `agent-client/e2e/workspace.spec.ts`.
