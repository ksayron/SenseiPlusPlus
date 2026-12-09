# Issue 69 completion handoff

Finish [issue #69](https://github.com/ksayron/SenseiPlusPlus/issues/69): retain Work cards and their submitted review findings after employee offboarding, while deleting final questionnaire content after one calendar month.

## Starting point

Checked on 7 December 2026. Branch: `feat/68-report-cards`; latest commit: `c9acc0f`. Seven local commits contain the context preview, report API, review/HOTFIX flow, both interfaces and documentation. They have not been pushed. The working tree was clean before this handoff was added. Keep delivery local until the owner requests publication.

Issues #64–68 are already implemented locally. Reuse their review, finding resolution, questionnaire, exact-preview and receipt flows. The accepted #66 behavior uses the existing questionnaire and completion-based sending, with no passing-score threshold. HOTFIX is a separate, explicitly unchecked operation. Do not restore the superseded single yes/no demo or add a score gate.

Read [report cards](../48-report-cards.md), [Work review](../49-work-code-review.md), [Personal/Work lifecycle](../b2b/personal-work-knowledge.md), [security/privacy](../05-security-and-privacy.md) and [administration](../37-admin-application.md).

## Existing implementation and the main gap

`WorkReport` is a retained header in `organizations.work_reports`. It stores author ID/name snapshot, tenant/project/repository IDs, title/summary, mode, model, assistance/answer exposure, check revision/fingerprint, original digest and server timestamps. There is no author/repository foreign key that would cascade-delete this history.

`WorkReportDetails` is an expiring JSONB row in `organizations.work_report_details`. Legacy schema 1 stores a question array. Schema 2 currently stores **both `questions` and `review` in this expiring row**. At expiry, reads return neither; the worker deletes the whole row. Consequently, submitted unresolved/disputed findings, explanations, review limitations and review metadata disappear after a month. Issue #69 requires retaining the card, attributes and submitted remaining findings indefinitely.

Existing expiry behavior is otherwise useful: first server acceptance sets `SubmittedAt` in UTC with PostgreSQL microsecond precision; `DetailsExpireAt = SubmittedAt.AddMonths(1)`; replay does not extend it. Reads hide expired content immediately, and an idempotent worker deletes expired detail rows on startup and every 15 minutes.

Permanent Work offboarding, manager UI and Personal-link teardown already exist. Reuse them and complete their integration with retained cards rather than building another account-deletion workflow.

## Required changes

### 1. Separate retained review data from expiring questionnaire data

Move the approved final review projection to retained storage, either a dedicated JSONB property or a separate retained row. Keep review identity/revision, completion/rules revision, coverage limitations and submitted `Disputed`/`Left` findings with their explanations. Preserve the existing header and permanent HOTFIX marker.

Restrict expiring storage to final questions, answers, criteria and AI grading feedback/results belonging to those questions. After expiry, authorized leads must still see retained findings and attributes, with no question/answer content. Fixed findings, proposed patches, draft/failed attempts and full source/history remain local.

Preserve schema 1/2 readability, authorization and exact Observer projections. Observers receive ID/title/summary, plus the existing unchecked HOTFIX marker; retaining findings must not expose them through Observer list/detail responses. Keep developer ownership checks and current lead repository permission checks. Company management alone must not grant report details.

### 2. Add a data-preserving migration

The existing migrations are `20261207092116_WorkReportCards` and `20261207112120_WorkTechnicalReviews`. Add a new migration; do not rewrite them or reset/reseed the database.

Backfill retained review data from schema 2 rows that still contain it, then remove the duplicate `review` from expiring JSON. Handle legacy question arrays, null review/HOTFIX payloads and expired rows awaiting cleanup. Perform the split atomically and coordinate rollout with the cleanup worker so it cannot erase the only review copy before extraction. Already-cleaned review content cannot be reconstructed; do not invent it or recover it from unrelated Personal records.

Keep report IDs, original submission digests, receipt paths, `SubmittedAt` and expiry timestamps unchanged. The digest remains the original full-submission identity even after content expires; do not recompute it from the retained subset. Exact retries must still return the original receipt, and conflicting reuse of an ID must still fail. An expired retry must not recreate deleted questionnaire content.

### 3. Update API and UI expiry behavior

Return the retained review independently of the questionnaire-expiry flag. In `WorkReports.tsx`, move retained findings and review attributes outside the current `detailsExpired` conditional. After expiry, render the card, author/departure marker, system attributes and retained review; show a clear message that questions and answers have expired. HOTFIX must remain explicitly unchecked without fabricated review/model/questionnaire results.

Review the agent preview disclosures and both clients' RU/EN retention copy. They currently say review details expire with answers. Read `docs/ui/interface-copy.md` before editing authored labels. Follow `AGENTS.md` for UI work and inspect narrow/desktop layouts in both languages.

### 4. Complete offboarding and authorization acceptance

Use the actual manager endpoint, `POST /api/v1/organizations/{company}/employees/{owner}/offboard`. Verify the entire lifecycle with an already-issued Work cookie, native access token, refresh token and delegated Personal review capability. Check refusal of new sign-in, token refresh, model requests, report sends and other organizational operations after permanent offboarding. Trace the existing auth mechanisms and complete session/token revocation where needed; a report-specific guard alone is insufficient.

Keep offboarding idempotent, preserve the management-transfer requirement, terminate the active Personal/Work link and delegated grants, and retain already confirmed Personal records and independent Personal access. Verify both permanent offboarding and the existing Work-identity deletion path. Authorized leads must retain report access and author identification; deleted/departed employees must not appear active in the existing employee/report views.

Use disposable test accounts/organizations for irreversible offboarding. Do not offboard the owner's actual account or reset application data for acceptance.

### 5. Document retention boundaries

Update `docs/48-report-cards.md`, `docs/49-work-code-review.md` and relevant privacy/lifecycle documentation. Distinguish retained cards/findings, active-store questionnaire cleanup, backups, protected local agent history and external model copies. No local-history deletion interval has been approved: document the boundary without introducing a new timer or promising deletion from external systems. Describe cleanup after restoring a backup before expired answers can be served again.

## Files to start with

| Area | Files |
| --- | --- |
| Storage, submit/read projections, worker | `backend/src/Sensei.Host/Reports/WorkReportEndpoints.cs` |
| Final submission contract and original digest | `shared/Sensei.Client.Contracts/ReportCardContract.cs` |
| EF migrations and snapshot | `backend/src/Sensei.Host/Persistence/Migrations/` |
| Offboarding, link teardown and grants | `backend/src/Sensei.Host/AccountLinks/AccountLinkService.cs`, `LinkEndpoints.cs`, `WorkKnowledgeService.cs` |
| Account restrictions and native authentication | `backend/src/Sensei.Host/Administration/StaffAccess.cs`, `backend/src/Sensei.Host/Authentication/` |
| Lead/Observer cards and employee management | `client/src/work/WorkReports.tsx`, `WorkPage.tsx` |
| Exact-preview retention disclosures | `agent-client/src/ReportPanel.tsx`, `HotfixPanel.tsx`, both clients' `src/i18n/en.json` and `ru.json` |
| Existing integration tests | `backend/tests/Sensei.Api.IntegrationTests/WorkReportIntegrationTests.cs`, `AccountLinkIntegrationTests.cs` |
| Existing UI tests | `client/e2e-ui/report-cards.spec.ts`, `agent-client/e2e/workspace.spec.ts` |

## Required verification

Extend the existing real-PostgreSQL tests. The current report test explicitly expects `review` to become null after expiry; replace that expectation with retained review and absent questionnaire assertions.

- Migrate representative schema 1/2 and HOTFIX rows containing existing data. Preserve exact receipts/digests; ensure questionnaire content has no retained duplicate.
- Advance a controlled server clock to just before and exactly at expiry. Cover end-of-month clamping and leap-year behavior without waiting a real month. Replay must not extend expiry or resurrect deleted answers.
- Run cleanup twice. Retained cards/findings survive both calls; expired questionnaire rows are physically gone; unexpired data survives across companies. Reads hide expired answers even before the worker runs.
- Exercise the real offboarding endpoint with linked accounts, a saved Work card and confirmed Personal records. Test old cookies/access/refresh tokens and delegated grants, then verify retained author identity, lead access and independent Personal access/history. Do not substitute a directly inserted offboarding marker for this acceptance case.
- Preserve two-lead access, Observer isolation, direct-ID cross-tenant/repository denial, HOTFIX markers, immutable ID conflicts and receipt replay.
- Cover post-expiry and departed-author UI in RU/EN on desktop and 320px. Confirm findings remain visible to leads and unavailable to observers.

Start with the affected checks:

```powershell
dotnet test backend/tests/Sensei.Api.IntegrationTests/Sensei.Api.IntegrationTests.csproj --filter 'FullyQualifiedName~WorkReportIntegrationTests|FullyQualifiedName~AccountLinkIntegrationTests'
```

From `client`, run `npm test`, lint/build and the affected `report-cards.spec.ts` Playwright cases using `playwright.ui.config.ts`. Run agent checks only for affected changes; do not repeat unrelated broad suites without a reason. Validate the EF migration/model snapshot and whitespace.

Before claiming end-to-end completion, provide a usable local backend/UI path with provisioned test accounts, apply migrations through the normal procedure without deleting existing data, and rehearse send → lead/observer views → Personal save → test-employee offboarding → retained card. Clearly distinguish controlled-clock/provider-fixture checks from real provider/VPN acceptance.

## Completion and delivery

The previous delivery passed 39 selected agent tests, the PostgreSQL report API test, 68 main-client tests and affected RU/EN browser scenarios. Its Windows package is `.local/report-cards/win-x64`. The two report migrations were tested on disposable PostgreSQL, not applied to the regular development database. Live corporate provider/VPN acceptance and remote CI remain separate delivery work.

Issue #69 is complete when retained findings survive expiry/offboarding, questionnaire content is physically removed without hidden active-store copies, stale Work credentials cannot continue operating, Personal records survive independently, and the lifecycle/retention boundaries are documented and verified. Keep changes limited to this scope. Do not redesign Practice/interviews, rebuild #64–68, publish, merge or close the issue merely because code exists. Report implementation, test and manual-acceptance outcomes separately.
