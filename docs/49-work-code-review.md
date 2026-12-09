# Work code review and unchecked HOTFIX

Issue #75 adds optional [GitLab task context](53-gitlab-task-context.md): explicitly selected issues, discussions, merge requests, wiki pages and repository documents. The approved snapshot stays pinned through review, questionnaire and report delivery; changed sources permit explicit sending with a warning.

Implemented locally from the accepted issues #64–66 plan. The existing generated questionnaire, grading, reassessment, history and report cards remain in use. The older #66 single yes/no demo and score gate were superseded by the owner's decisions: normal sending requires questionnaire completion, with scores and feedback visible to the lead.

## Use the normal flow

1. Start the Windows agent for an assigned repository, select **Work**, sign in and choose **Preview staged code**. Confirm the permitted files, masking decisions, project and repository.
2. Choose **Run code review**. The agent saves a review attempt before contacting the company model directly. A completed review contains grounded findings or an explicit empty result, with coverage limitations retained.
3. If context is requested, inspect the path and reason. Permitted committed files can be read under the pinned and current project policy. Unavailable context stays visible; provide permitted text manually or choose **Continue with available context**. Manual text never overrides rules or restrictions.
4. Record each finding as **Fixed**, **Disputed** with an explanation, or **Left unchanged** with an explanation. Original findings remain immutable; explanations are editable until the final Work send is attempted.
5. Choose **Start questionnaire**. The same approved source and pinned rules/model binding are reused. Answer 1–10 questions selected for the change, including tiny patches. After answer help, a fresh changed case is required for that evidence to change an estimate; follow-ups share the ten-question cap. Save answers and request AI feedback.
6. Prepare the existing reports, inspect the Work preview and explicitly send it. Low or unassessed scores do not introduce a passing threshold. The report includes the final questionnaire and unresolved/disputed findings with explanations and limitations. Fixed findings, patch suggestions and draft attempts stay local.

Patch suggestions are optional previews. They can span several files with a few minor edits and never change files or the Git index. Applying or accepting them is not a prerequisite for continuing. Important behavioral, security, dependency, public API and architecture fixes remain explanations for the developer. Structural guards allow at most 12 anchored line edits across 5 files, bound replacement text and suppress invalid suggestions; the model is instructed to suggest only minor Style/Clarity edits on low/informational findings.

An actual change to the staged snapshot requires a fresh normal review and questionnaire. Prior history remains on the device. Marking a finding fixed records the developer's resolution; it does not certify a repair. Reassessment preserves saved answers and only the latest completed attempt for a review can be newly sent.

## Send an unchecked HOTFIX

From the approved staged preview, choose **Prepare unchecked HOTFIX**. Enter and save a manual title and summary, inspect the Work preview and explicitly confirm sending without review or questionnaire results.

This path requires current Work/repository authorization, but no enabled model, provider response, completed review or questionnaire. It creates no fabricated answers, score, model identity or completion time. A permanent `HOTFIX` marker is retained in the report header and visible to permitted recipients, including observers, after detailed content expires. HOTFIX creates no Personal knowledge evidence.

## Storage and recovery

`CodeReviewService` stores attempts, pinned source/rules, context provenance, findings and resolution drafts in `work-code-reviews.protected`. Review preparation, review completion, pending context and incomplete/error states are separate. Refusal, invalid output, cancellation and unknown provider outcomes never count as completed review. Restart preserves an interrupted attempt and requires an explicit retry; host operation jobs alone are not durable review state.

`CodeQuizSession.ReviewRunId` links questionnaires to the review. Reviewed questionnaires use `work-reviewed-quiz-sessions.protected`; legacy Work and Personal history files remain separate. Source, HEAD and the complete staged fingerprint are rechecked before continuing; current repository access is rechecked without silently repinning rules. Review sources and supporting context are passed as untrusted JSON, with web criteria above repository criteria and host boundaries above both.

`CodeReportService` extends the existing preview/digest/receipt flow. A review draft freezes when sending is first attempted. Changed explanations invalidate an unsent preview. Uncertain sends retry the original frozen payload and ID. `HotfixReportService` uses the same explicit-preview and receipt rules with its own protected drafts, independently of questionnaires.

Work report schema 2 adds `Mode` and the final review projection while schema 1 remains readable and preserves its digest. Cards, attributes, author identification and submitted unresolved/disputed findings, explanations and review limitations are retained indefinitely. Only final questions, answers, criteria and their AI scores/feedback expire one calendar month after first server acceptance. Expiry never removes the retained review or resets a receipt. Observers retain summary-only access; HOTFIX additionally discloses its permanent unchecked marker without invented model/questionnaire results. Personal authorization, evidence and report handling remain separate and use the existing full questionnaire.

Protected local review/questionnaire/technical history has no approved deletion interval. Active-store cleanup does not erase device history, encrypted backups or external-model copies. Restore an old backup in isolation, migrate before starting any host or cleanup worker, and finalize recovery to remove overdue answers before use. See [report retention and safe migration](48-report-cards.md#contracts-and-storage).

## Build and run

Apply the additive `20261207112120_WorkTechnicalReviews` and `20261207155911_RetainedWorkReportReviews` migrations with the normal backend migration procedure and run the updated backend. Stop all older hosts/workers first so their cleanup cannot erase a review before extraction. The earlier local report-card migration is also required. Do not run the new agent against an older report API.

Build a separate package:

```powershell
./scripts/Build-AgentClient.ps1 -SkipInstall -OutputDirectory '.local/code-review/win-x64'
./.local/code-review/win-x64/sensei-agent.exe ui --repository 'D:\path\to\repository'
```

The local browser/stdio operation boundary exposes `review.list/get/start/run/provide/resolve/questions` and `hotfix.list/get/start/update/preview/send`, qualified with `work.`. The local host retains origin/session and repository/account checks; no patch-apply or shell operation is exposed.

## Verification boundaries

Tests cover real staged Git snapshots, encrypted local persistence and restart, invalid/ungrounded output, context requests/manual provenance, optional multi-file suggestions without index mutation, resolution conflicts, the unchanged questionnaire, completion-based sending, account/workspace scope, frozen retry recovery and HOTFIX with the model disabled. PostgreSQL/API tests cover schema 1/2, role projections, unchecked headers, expiry and replay. RU/EN browser fixtures exercise desktop/320px, light/night, review resolution and HOTFIX.

Automated provider responses are fixtures. These checks do not establish real company-model review quality, corporate VPN behavior or live GitLab permission-provider acceptance. Migration verification uses disposable PostgreSQL rather than the regular development database.


### Local verification on 7 December 2026

- Agent Release suite: 105 passed. After isolating reviewed questionnaire storage, the Work/bridge follow-up passed 21 tests.
- PostgreSQL report API integration: passed, including schema 1/2, unresolved findings, HOTFIX replay, role isolation and expiry. The new migration was applied only to disposable test PostgreSQL.
- Backend unit tests: 100 passed; architecture tests: 4 passed.
- Agent browser suite: 38 passed; the final affected RU/EN flows passed a further 12 checks. Main-client report browser checks passed 12 legacy cases and 16 review/HOTFIX cases across desktop and phone.
- Main-client tests/copy guard: 68 passed. Both clients passed lint and production builds. Git whitespace validation passed.
- Windows self-contained package: `.local/code-review/win-x64`. The packaged native host passed a separate isolated-state smoke for startup, bootstrap, scoped review/HOTFIX queries and current React assets. Packaged DLL and asset hashes matched their build outputs.

The existing bundle-size advisory remains in the client build output. No regular development database migration, real corporate provider/VPN acceptance, remote CI, commit or push was performed by this delivery.

## Portable Work evidence (#71)

Understanding is assessed regardless of manual or AI code authorship. Completed answers stay immutable; reassessment records prior exposure. No passing score is required for lead delivery. Prepared Personal reports and confirmed local lead deliveries have separate recovery rules. See the [accepted ADR](b2b/personal-work-knowledge.md#issue-71-understanding-portable-facts-and-preparation) and [implementation acceptance](51-portable-work-experience.md).
