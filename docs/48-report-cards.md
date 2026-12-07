# Final check reports

Implemented locally on 7 December 2026 from the accepted report-card plan and integrated with the [Work review implementation](49-work-code-review.md). Issues #67–68 use the final reviewed questionnaire, unresolved findings and explanations, coverage limitations and a separate unchecked HOTFIX path. The accepted #64–66 decisions retain the existing questionnaire and completion-based sending, superseding the original single yes/no demo and pass-score gate. One card represents one final check, without introducing a tracker task spanning several checks. Account linking and private transfer build on #70–71; retention/lifecycle is described under #69.

## Use the feature

1. Complete the Work review, resolve findings and finish the existing questionnaire, or complete a Personal code check. The saved answers and AI results remain immutable. The separate unchecked HOTFIX flow requires no model or questionnaire.
2. Choose **Prepare reports**. The configured model describes the implementation using the saved source preview. Review and edit the title and summary; use **Save report drafts** to retain edits on this Windows device. Leaving unsaved edits requires confirmation.
3. For Work, open **Preview Work report**. It names the server/company/project/repository and shows final questions, answers, criteria, scores, feedback, model, assistance and prior answer exposure. Reviewed reports include unresolved/disputed findings with explanations, coverage limitations and pinned review/rules revisions. Read-only submission attributes and **All submitted fields** expose the exact payload, including IDs and the staged fingerprint. Fixed findings, suggested patches and failed/draft attempts stay local. Confirm this exact preview to send. The receipt links to `/work?project=...&report=...`.
4. Independently, prepare the Personal result. Own-project checks preview the existing code-check import plus the generic presentation and experience changes; confirmation performs the existing import once. Its existing question/answer/code-reference disclosure still applies.
5. From Work, request Personal authorization and open the returned link in the linked Personal account. The existing company transfer policy must permit the operation. Check authorization, prepare the private assessment, inspect every change (including decreases and unknowns), and send it to Personal for confirmation. In Personal Profile, confirm the whole pending report. Work sending neither requires nor performs this save.
6. Personal Profile shows the generic title/summary beside the existing experience changes, provenance and assistance. **Copy bullet** copies only the summary. Interviews has no new integration.

The Work report and Personal presentation are separate outputs. The Work summary is fixed before Personal baseline values enter private assessment. The Work recipient never receives those values, Personal history or Practice results. The Personal description contains no employer/repository/internal names, corporate questions, answers, source or links. Structural and known-name/source checks are limited; exact owner review remains required.

Summary generation receives the final review projection and coverage limitations as untrusted data alongside the original approved code and saved questionnaire. It must distinguish unresolved model claims from implemented fixes and retain material uncertainty. The owner can edit prose; editing never removes read-only review attributes or the HOTFIX marker. An explicit HOTFIX preview uses the same recipient/attribute disclosure and separate unchecked confirmation. Its marker appears in the project list and detail even when the title/summary omit the word HOTFIX.

Changing an explanation, presentation or source invalidates an unsent confirmation. Draft writes check the complete expected saved state under the device lock, and freezing a review checks its expected revision. After the first dispatch attempt, preview and retry recover the original payload and digest even if local Git changes; they cannot create a new report from that confirmation. A verified receipt completes that original operation.

Work provenance is agent-reported. The server authenticates the sender, current repository access, schema, digest and idempotent identity; it does not independently rerun the review, attest model results or establish understanding. Read-only UI attributes prevent accidental edits in this UI, without making claims from an arbitrary native client independently trustworthy.

## Recipients and access

| Recipient | Projection |
| --- | --- |
| Lead | Title/summary, author snapshot and departure marker, report mode, recipient IDs/fingerprint/check revision, model, completion/submission/expiry, assistance/answer exposure, review limitations/unresolved findings/explanations and final questions/answers/criteria/scores/AI feedback. |
| Observer | Only report ID, title and summary, returned by a separate server projection; unchecked HOTFIX additionally retains its mode marker. |
| Developer | Their own Work reports, while current project/repository permission allows access. |
| Personal | Generic presentation, current report's previous/new experience values, explanations and assistance. No corporate final payload. |

An active Work account and direct project membership are required. Lead/developer detail access additionally rechecks repository assignment and provider permission; a company manager has no implicit report-detail grant. Two permitted leads see the same report. Losing membership/repository permission denies direct-ID access. The UI clears privileged data during revalidation and on read failure. Browser responses are `no-store`.

Native publication uses the new explicit `work:reports:write` OAuth scope alongside `work:model:invoke`. Existing agents must sign out and reconnect Work to acquire it; refreshing an older grant cannot silently authorize publication. The browser consent page discloses final report submission. Personal transfer retains its separate, review-scoped capability and binds new integrated requests to the original Work owner.

## Contracts and storage

`shared/Sensei.Client.Contracts/ReportCardContract.cs` defines a strict `WorkReportSubmission` with a dedicated final question projection. Never serialize `CodeQuizSession`, `CodeQuizImport`, `SourcePreview` or `CodeReference` into Work submission. The local guard rejects recognized source copies, code/secret patterns and invalid fields rather than silently editing an assessed answer. A changed answer needs a new assessment; a changed stage invalidates the unsent preview.

The stable row is `organizations.work_reports`; final question/answer/criterion/feedback content is a separate `organizations.work_report_details` row. `SubmittedAt` is the first server acceptance time in UTC, normalized to PostgreSQL microsecond precision so the first and replayed receipts agree. `DetailsExpireAt = SubmittedAt.AddMonths(1)`, including normal end-of-short-month clamping. Replays do not extend it. Reads stop returning final content at expiry; an idempotent worker deletes expired detail rows every 15 minutes. Header/summary/author identity remain, including after Work offboarding or identity deletion. Detail text is not copied into header/audit/receipt logs. Backup and protected local history are separate retention boundaries.

Optional `presentation` metadata is added to the strict existing own-project import and private knowledge report. Null metadata is omitted, preserving legacy report digests and readability. New digests bind the presentation to the exact confirmation. Personal withdrawal erases its report payload and the optional presentation in the retained own-project quiz copy; its original digest remains an idempotency tombstone. It does not delete unrelated saved answers or Practice results. Original-summary records are not backfilled with invented text.

New additive migration: `20261207092116_WorkReportCards`. It creates only the two report tables and indexes; it changes no Practice data or existing accounts. Apply through the normal backend migration procedure before running this backend release. Verification applied it to disposable PostgreSQL, not the regular development database.

## Agent integration

`CodeReportService` stores drafts, frozen preview, attempted-send state and verified receipts in per-check DPAPI documents. A lost response is retried using the identical payload and ID; neither the local host operation registry nor a server receipt is treated as permission to regenerate or edit a possibly accepted submission. Draft editing and private assessment do not modify a sent Work report.

Work private assessment derives topic-tagged evidence automatically from the saved quiz and up to five relevant local attempts. Null scores remain unassessed. It uses `WorkKnowledgeAssessment` through `WorkQuizAdapter` with the original Work binding and corporate model recipient/revision; no Personal Codex/OpenRouter fallback is introduced. Full quiz criteria (up to 4000 characters) are retained. A generic hints/AI checkbox becomes `AssistanceUsed`, without inventing the type of help. Reassessment marks prior answer exposure. Values are proposed by that same agent and applied exactly against pinned versions; task scores are not averaged into concept estimates.

The local bridge exposes `report.get/generate/update/preview/send` and `report.knowledge.connect/poll/assess/submit`. No capabilities or model credentials are returned to the SPA. Work and Personal actions have separate consent, preview, operation result and recovery. Private capability access adds only a receipt read for its authorized review, not general profile/history access.

## Build and validation

Build a separate Windows package without replacing another installed agent:

```powershell
./scripts/Build-AgentClient.ps1 -SkipInstall -OutputDirectory '.local/report-cards/win-x64'
./.local/report-cards/win-x64/sensei-agent.exe ui --repository 'D:\path\to\repository'
```

Verification covers actual PostgreSQL persistence, browser-cookie and native OAuth authorization, projection isolation, receipt replay/conflict, expiry/cleanup, departed author and revoked access. The agent's staged-Git/model/HTTP harness covers corporate binding, separate private evidence, a lost Work receipt, a blocked private description that leaves Work usable, and a stale stage. Own-project API tests cover exact values, decreases, Practice isolation, presentation history and withdrawal without a hidden presentation copy.

UI tests cover RU/EN, desktop/tablet/320px, light/night, Personal copy and decreases, Work/Observer detail boundaries, expiry and access-loss refresh. Both clients' lint/build, client tests/copy guard and architecture checks are part of validation. Provider/model outputs in these automated scenarios are fixtures: no live corporate provider/VPN, real GitLab/OAuth-provider round trip or external model quality is established by them.

### Issues #67–68 follow-up verification, 7 December 2026

- 39 selected Release agent tests passed, covering Work review/report/Personal transfer and existing code-check behavior. The report case verifies final review context in summary generation, changed explanation/digest rejection, changed Git before confirmation, and recovery of the identical frozen payload after a lost response and later Git change.
- The PostgreSQL report API integration passed with native OAuth/cookie authentication, two leads, exact Observer projections, cross-company/direct-ID denial, immutable receipt replay/conflict, schema 1/2 and unchecked HOTFIX list/detail/expiry.
- 17 agent and 28 main-client browser scenarios passed in RU/EN on desktop and 320px. After adding explicit recipient/attribute and collapsed-list HOTFIX assertions, the affected 16 main-client cases passed; the final four reviewed-preview agent cases passed after bounding the expanded JSON viewer. Representative screenshots were inspected in two bounded rounds.
- Both clients passed lint and production builds; all 68 main-client unit/copy tests passed. The UI detector returned no findings and `git diff --check` passed. Existing bundle-size advisories remain.
- The self-contained Windows package at `.local/report-cards/win-x64` was rebuilt. Its isolated-state smoke passed native startup, HTTP 200 for the current React assets, HTTP 401 for the unauthenticated local API, one-time bootstrap and repository-bound session. The test host was stopped afterward.

Changes remain local and uncommitted. No regular development database migration, live corporate provider/VPN acceptance, remote CI, push or issue closure was performed by this follow-up.
