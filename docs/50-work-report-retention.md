# Work report retention and offboarding (#69)

Implemented locally on 7 December 2026. The seven earlier local commits and the handoff remain intact. No push, merge, issue closure or remote CI run is part of this delivery.

## Result

- Work cards retain their author snapshot, attributes, unchecked HOTFIX marker and approved final review indefinitely. Retained review includes identity/revision, completion time, rules revision, limitations and submitted `Left`/`Disputed` findings with explanations. Fixed findings, proposed patches, source and local attempts are not added to the server projection.
- Final questionnaire questions, answers, criteria, scores, AI feedback and optional lead-only file notes expire. The deadline is first server acceptance in UTC plus one calendar month, with short-month/leap-year clamping. Reads hide them exactly at expiry; startup/15-minute cleanup physically deletes the separate row. Cleanup is idempotent. Original digests and receipts remain unchanged; retries cannot extend expiry or recreate answers.
- Permanent offboarding rotates the Work security stamp, revokes native grants/OAuth authorizations, ends the Personal link and delegated grants, and removes active project/repository assignments in one transaction. The manager-transfer requirement remains. Internal Work-identity deletion has the corresponding database-trigger protections. Public self-deletion is still unavailable.
- The employee screen combines current employees with a separate departed-profile projection, so departed profiles have an explicit marker and cannot be reassigned from the active selector. Authorized lead cards preserve author identification. Company management alone does not grant report details; Observers still receive only ID/title/summary and the unchecked HOTFIX marker.
- Confirmed Personal records and independent Personal credentials survive both lifecycle paths. Backups, protected local agent history and external model copies have separate retention boundaries. No local-history deletion timer is introduced. See [the precise storage and restoration policy](48-report-cards.md#contracts-and-storage).

## Migration and deployment

Stop **all** older backend instances and cleanup workers before applying `20261207155911_RetainedWorkReportReviews`. Keep them stopped throughout extraction and start only the updated backend afterward. Mixed-version rolling rollout is unsupported: an old worker can erase the only review copy before migration acquires its locks.

The new migration locks both report tables and atomically copies available schema-2 review into the retained JSONB column, then strips the expiring duplicate. Legacy question arrays and null/HOTFIX review remain valid. Expired rows awaiting cleanup are extracted too; already-cleaned review is not fabricated. IDs, timestamps, receipt paths and original digests do not change. Downgrade refuses to erase a retained review whose questionnaire row is already gone.

Build Release and use the normal migration procedure:

```powershell
dotnet build backend/src/Sensei.Host -c Release --disable-build-servers -m:1
./scripts/Start-Local.ps1 -Service Migrate
```

The ordinary development database was migrated through this procedure without reset/reseed. The two earlier report migrations were applied first, followed by the retention migration. Existing application data was preserved. Restore targets must stay isolated: migrate first, then run backup recovery finalization, which revokes restored credentials and physically removes overdue questionnaires before users can connect.

## Reproduce local acceptance

The separate `backend/tools/Sensei.ReportCards.Acceptance` host runs the real app, cookie/CSRF/OAuth mechanisms and PostgreSQL on loopback. Its **repository permission provider is a fixture**. The review/questionnaire/knowledge payloads in the rehearsal are fixtures; no live company model or VPN is used. The production host does not register this fixture.

Create a separate loopback PostgreSQL database named `sensei69_acceptance`, then apply migrations through the normal command. Do not point this tool at the ordinary database; it enforces the disposable database name and loopback connection. From the repository root:

```powershell
# Use the actual port/user of the separate local PostgreSQL server.
$env:ConnectionStrings__Sensei = 'Host=127.0.0.1;Port=62669;Database=sensei69_acceptance;Username=sensei'
./scripts/Start-Local.ps1 -Service Migrate -EnvFile .local/issue69.env
$env:SENSEI_ACCEPTANCE_OUTPUT = "$PWD/.local/issue69-accounts-final.json"
dotnet run --project backend/tools/Sensei.ReportCards.Acceptance
```

`.local/issue69.env` in this checkout contains only the disposable connection/loopback configuration. For a new checkout, create the file with the same `ConnectionStrings__Sensei`, `SENSEI_POSTGRES_PORT/DB/USER` settings and `Authentication__External__PublicOrigin=http://localhost:5173/`. No existing data needs to be deleted.

In a second terminal:

```powershell
$env:SENSEI_API_PROXY_TARGET = 'http://localhost:5069'
cd client
npm run dev -- --strictPort
```

The main UI is `http://localhost:5173`; backend is `http://localhost:5069`. The accounts file contains separate Manager, Lead, Observer, Developer and Personal credentials. The completed rehearsal's Developer is permanently offboarded. Lead/Observer/Manager/Personal remain usable for inspection. To rehearse again, choose a new accounts-output filename **in both the host and verifier**; that provisions another disposable organization without resetting the database. Restarting with the same file preserves its accounts and history.

Run the real HTTP/UI rehearsal from a third terminal:

```powershell
$env:SENSEI_ACCEPTANCE_OUTPUT = "$PWD/.local/issue69-accounts-final.json"
node scripts/Verify-ReportRetention.cjs
```

The verifier sends through native OAuth, verifies receipt replay and role projections, saves the separate Personal report through its UI, then permanently offboards only its `issue69-*` Developer through Manager UI. It verifies old cookie/access/refresh/delegated access rejection and retained lead/Personal views. Evidence and screenshots are in `.local/issue69-live/`; credentials and tokens are excluded from that evidence. The current browser path is recorded in `evidence.json`.

## Verification

- Real PostgreSQL integration: **20 passed** for `WorkReportIntegrationTests|AccountLinkIntegrationTests`. The final employee-projection change passed a further **3 affected lifecycle tests**. Includes migration of representative schema 1/2/HOTFIX/already-cleaned/expired rows, original receipts, exact expiry, leap years, repeated cleanup, unexpired other-company data, restored-backup cleanup, lead/repository/Observer isolation and both lifecycle paths with previously issued credentials.
- Main client: **68 unit/copy-policy tests**, lint and production build passed. **28 report browser cases** passed in RU/EN at desktop and 320px; **4 affected employee-offboarding cases** passed after the departed-profile fix. Inspected retained-review, departure and preview screenshots in both languages/device sizes.
- Agent client: lint/build and **8 affected review/HOTFIX browser cases** passed in RU/EN at 1440px/320px. Questionnaire completion remains the send gate; no score gate or single yes/no replacement was added.
- Live local rehearsal passed send → Lead/Observer → Personal UI save → Manager UI offboarding → retained author/card/Personal history using the running backend and real database. Expiry itself uses controlled-clock integration checks; the rehearsal does not wait a month.
- Release backend built with no warnings/errors; EF reported no pending model changes. Whitespace checks passed. Both clients retain their pre-existing bundle-size advisories.
- Updated Windows agent package: `.local/issue69/win-x64`; earlier packages remain untouched. It contains the current retention disclosures. Native model/VPN acceptance remains outside this package build.

Live corporate provider/model quality, GitLab/VPN acceptance and remote CI remain separate. The ordinary database migration and local fixture acceptance do not establish those outcomes.
