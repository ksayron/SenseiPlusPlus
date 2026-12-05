# Company onboarding and management

Delivered locally on 4 December 2026 for #55 and the organization-management portion of #58. The accepted follow-up decisions add owner-consented Personal transitions, private-history recovery and platform-Admin verification of company domains. They supersede the earlier blanket prohibition on using an existing Personal email for Work.

## Delivered behavior

- Anyone can submit a company request before signing in. A pending request creates no company, identity or privilege. A platform Admin reviews it with notes, approves it to create the company and its manager invitation, or rejects it. Repeated review is rejected with version checks.
- A platform Admin can also create a company and its initial manager directly in the separate administration application. Company managers receive no platform Editor/Admin authority.
- New Work accounts have no password until the recipient activates an expiring invitation and chooses a password. Password policy, lockout, cookies, CSRF and expected-owner checks use the existing authentication system. Reissuing invalidates the previous invitation link; accepted, declined and expired links cannot activate an account.
- A company manager adds employees, sees activation state, reissues pending invitations, and creates/edits product projects. Leads manage information and direct membership in their own projects. Lead, Developer and Observer are per-person, per-project roles. Several leads are allowed. Leaving is explicit, and a manager can restore a lead after the last lead leaves. There is no team entity or inherited team permission.
- Managers register credential-free repository metadata and link the same repository to several projects. These operations do not grant source access. The [GitLab integration](gitlab-identity-and-access.md) independently verifies employee identity and effective permissions; without configured authorization it returns `Unknown` and unverified access remains denied.
- Company requests, creation, provisioning, activation, invitation reissue, domain approval/revocation and private-workspace separation produce restricted administrative history. These records use the UserAccess scope, so platform Editors cannot read applicant/employee details through Content audit history.

## Existing Personal accounts and private history

For an existing Personal email, a normal invitation changes nothing until its owner signs in and accepts it. Ignoring, declining or allowing the invitation to expire leaves Personal access intact. A manager cannot retrieve that person's activation secret from the provisioning interface.

After acceptance, the corporate email opens a separate Work identity. The private workspace retains its original ID, records and composite foreign keys. Its former corporate login is disabled and temporarily moved to an internal, non-deliverable address. Old sessions/grants are invalidated, and authenticated APIs block this archived private identity until recovery. Corporate provider bindings follow Work; they do not become a route into the private archive. Platform staff identities and accounts belonging to another company are excluded from ordinary conversion.

The owner signs in to Work, enters an unused personal email outside approved company domains, follows the verification link and chooses a Personal password. This restores the private workspace at the new personal email. Keeping the private ID stable preserves reading state, practice/interviews, private code checks, derived records and the ownership of saved offline operations without rewriting those records. The new Work ID has none of the old private history. Permanent Personal/Work linking and cross-employer history portability remain separate work.

Previously saved offline data remains on its owner's device. A server-side transition cannot erase disconnected copies. The original workspace and pending operations are preserved; switching to Work clears automatic Personal offline unlock. After private recovery, the same private owner ID can resume the saved workspace. Reauthenticate and synchronize through Personal; do not import its operations into Work.

## Company domains

A platform Admin checks domain-control evidence outside Sensei++, selects the company, records the exact domain and evidence, and confirms approval. The application records who approved it and when. A manager's mailbox is not sufficient proof of company control.

Only verified emails on that exact approved domain enroll automatically. Local password registration by itself does not verify an email. The account owner can request mailbox verification through Company invitations; completing that challenge performs the automatic transition. Already-verified eligible accounts are enrolled when the domain is approved, or at a later normal/provider sign-in. Domain matching grants no project role or repository access.

Public mail domains are rejected; approval is explicit rather than inferred from absence from a public-provider list. Domains are unique across companies, subdomains require their own approval, and existing Work/staff identities are not reassigned. Revocation stops future automatic enrollment and leaves existing records intact. Moving a claimed domain to a different company is not included.

Local acceptance exercised Admin approval with a reserved `.test` domain and recorded that it was a local test. It does not establish real-world ownership of a corporate domain or actual external mailbox delivery. No DNS verification integration is included.

## Delivery and configuration

Development and Testing explicitly use local delivery. The UI says **Local development delivery. No email was sent.** New-account activation links are available to the authorized provisioner. Existing Personal invitations are available only to the signed-in invited person; private recovery links are available only to their authenticated Work identity. All production ownership checks still apply in development. Secrets are random, time-limited, hashed for validation, and encrypted at rest where local delivery needs to recover a link. URL fragments keep activation secrets out of normal URL request logs.

Production does not expose local activation links. Configure the mail adapter through environment variables or the host's secret configuration:

```text
Onboarding__PublicOrigin=https://app.example.com
Onboarding__Mail__Host=smtp.example.com
Onboarding__Mail__Port=587
Onboarding__Mail__From=sensei@example.com
Onboarding__Mail__Username=...
Onboarding__Mail__Password=...
```

The origin must be an absolute HTTPS origin. The existing `Authentication__External__PublicOrigin` is the fallback; local development additionally permits an HTTP loopback origin. SMTP uses TLS. `Sent` means the SMTP server accepted the message, not that it reached an inbox. Missing or failed mail configuration is shown explicitly and pending invitations can be reissued. SMTP/inbox delivery was not exercised during local acceptance. Work-transition notices and personal-email recovery use the same truthful delivery state.

## Local click-through

Use separate browser profiles/private windows for Admin and employee sessions: localhost application cookies are shared across ports.

1. Open [administration](https://localhost:5175/companies). Sign in with the existing Admin credentials in `.local/admin-credentials.txt`, then select **Companies**.
2. Under **Create company**, enter the company name, manager name and manager email. Select **Create company and manager**. Under **Account activation**, open **Open local activation link** in the manager's separate browser session.
3. Choose a password and select **Activate Work account**. Open **Work**. To verify normal sign-in, use the account menu → **Sign out**, confirm **Sign out**, then sign in at [the main application](https://localhost:5173/) with that email and chosen password.
4. Open **Work → Employees**, enter the employee name/email, and select **Add employee**. For a new address, open its local activation link in that employee's separate session and choose a password. For an existing Personal address, the person signs in to Personal and opens the account menu → **Company invitations**; the manager is not given their invitation secret.
5. Open **Work → Projects**. Under **Create project**, create A and B. Select a project name to open **Project details**. Under **Direct project assignments**, select an employee and role, then **Assign to project**. Give one employee Developer in A and Lead in B; add two leads to A. Existing rows use **Save role** and **Remove from project**.
6. To replace a lead, set another member's role to Lead and save, then remove the previous lead or let that lead select **Leave project → Confirm leave project**. After every lead leaves, the manager still sees the project and can assign a new Lead. **Refresh project** recovers from a stale version; mutations never automatically retry an unknown result.
7. Under **Work → Repository registry**, enter a name and credential-free HTTPS/SSH remote, then **Register repository**. Open a project and use **Registered repository → Link repository**. Registration/linking is metadata only; it does not unlock code access.
8. For the public request route, open [Company request](https://localhost:5173/company/request), or **Request a company account** on sign-in. Submit the form. In administration → **Companies → Company requests**, choose Approve/Reject, enter review notes and select **Record review**. Approval produces the initial manager invitation.
9. For domains, in administration → **Companies → Registered companies**, select the company. Under **Company domains**, enter the domain and ownership evidence, confirm that control has been verified and select **Approve company domain**. The recipient must verify their exact mailbox before an unverified account can enroll automatically.
10. After an accepted or automatic Personal transition, open **Work → Recover private history**, enter a personal email and select **Verify personal email**. Open the owner-only local link, choose a Personal password and select **Restore Personal account**. Sign out of Work and sign in with that personal email/password to see the preserved private records.

The retained acceptance company is **Onboarding 20261204095734**. The acceptance sequence promoted Alex, exercised all lead departures, then restored Blair as A's lead. After proving recovery, the demonstration was returned to Alex as Developer in A and Lead in B, Blair and the manager as two leads in A, and Casey as Observer in A. Final direct assignment/edit attempts by Developer/Observer returned 403.

Per-account random demo credentials are in `.local/onboarding-accounts.json`. Additional invited/restored and domain-enrollment identities are in `.local/onboarding-transition-accounts.json`. These ignored local files are not production credentials and must not be published. Earlier interrupted verification attempts left additional demonstration companies; no existing company or Personal data was reset or removed.

## Verification evidence

| Check | Result and limit |
| --- | --- |
| Real UI onboarding | Admin creation, manager/three employee activation, actual password sign-in, two projects, independent roles, two leads, replacement/departure, manager recovery, a second company and public request review passed against the existing local backend. |
| Real UI privacy | Existing Personal invitation/decline/acceptance, preserved bookmark, new personal-email recovery, Admin domain approval, public-domain rejection, mailbox-proof automatic enrollment and private-history recovery passed. No intercepted APIs or SQL-seeded acceptance accounts were used. |
| Repository boundary | UI metadata registration and links to both projects passed. A real unverified grant returned 403 and accessible repositories remained empty with the installed Unknown provider. No GitLab ACL was faked. |
| Backend | 53 organization, migration and authentication integration tests passed. The final three onboarding security cases additionally cover expiration/replay/reissue, owner-only acceptance/recovery, restricted audit, Admin domain claims, mailbox proof and denied management. Disposable PostgreSQL test data is separate from the local app database. |
| Frontend | Main client: 68 existing tests including translation/copy guards. Administration: 2 tests. Relevant lint and production builds passed; the existing large-bundle warning remains. |
| Layout/copy | Real company requests, activation, invitations, company administration, employees and direct roles inspected in Sky at desktop and 320px widths, in English and Russian. A language-switch reactivity bug was fixed. The mechanical design detector returned no findings. |
| Database | Applied additive CompanyOnboarding and OnboardingOwnershipConstraints migrations. No reset or reseed. Existing owner/company composite foreign keys were retained. |

Reproduce the positive UI scenarios with Node and the installed Playwright browser:

```powershell
node scripts/verify-company-onboarding.cjs
node scripts/verify-company-account-transition.cjs
```

These scripts create fresh demonstration companies/accounts through the UI and retain their credentials/evidence under `.local`. They require the running apps and existing trusted local Admin. `SENSEI_LIVE_CLIENT`, `SENSEI_LIVE_ADMIN` and `PLAYWRIGHT_CHANNEL` can override their default HTTPS localhost URLs and Edge channel. Their direct API calls read state or test forbidden operations; successful onboarding and management mutations use UI controls.

Evidence is retained in `.local/onboarding-evidence.json`, `.local/onboarding-transition-evidence.json`, `.local/onboarding-repository-evidence.json`, `.local/onboarding-layout-evidence.json`, `.local/onboarding-api-final.log`, `.local/onboarding-security-final.log` and the corresponding screenshots.

## Remaining B2B work

The [#58 project access completion](project-access.md) adds lead repository linking, assignment removal and a safe roster with current GitLab verification source/freshness. It extends the management screens described here; local agent remote matching remains #59.

#58's onboarding delivery covers company/project management and repository metadata configuration. The separate [#56/#57 GitLab delivery](gitlab-identity-and-access.md) adds employee OAuth connections, identity review and effective permission checks; live provider acceptance remains pending. Review cards, reviewer projections, agent/review workflows, permanent Personal/Work account linking and cross-employer portability are not delivered by these changes. No issue is complete solely on fixture evidence.
