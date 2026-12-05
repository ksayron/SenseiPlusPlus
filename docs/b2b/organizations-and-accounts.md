# Companies, projects and account separation

## Personal/Work linking and portable knowledge — 5 December 2026

Issues #70/#71 now have an accepted ADR and local implementation of explicit replaceable account links, company policy, scoped review-agent consent, confirmed private assessment transfer, separate Work-derived estimates and retained history. See [the decision, API, usable review path and acceptance boundaries](personal-work-knowledge.md). This supersedes the future-tense linking paragraph below; full Work review/exercise generation and lead cards remain separate work.

## Project access delivery update — 5 December 2026

Issue #58 completes lead linking of manager-registered repositories and the per-project assignment/permission roster. See [project access behavior, API and verification](project-access.md). The accepted model still has direct project membership and no team entity. GitLab permission checks retain the existing five-minute policy and live-provider acceptance boundary.

## Onboarding delivery update — 4 December 2026

Company requests, Admin review/direct creation, initial manager and employee provisioning, activation/sign-in and company/project management screens are now delivered locally. See [the onboarding guide, acceptance evidence and exact click-through steps](company-onboarding.md). The earlier slice descriptions below remain the historical #54/#36 foundation record.

The accepted follow-up policy permits an existing Personal corporate email to move to Work after its owner accepts an invitation, or automatically after verified-mailbox matching on a platform-Admin-approved company domain. Unaccepted invitations leave Personal access unchanged. Private history is preserved in its original workspace and recovered through a verified personal email; company roles receive no private access. This supersedes the earlier blanket no-transition rule and the earlier statement that provisioning/activation UI is absent.

The GitLab.com provider now implements employee OAuth identity connections, audited pending mappings and five-minute effective repository permissions. See [the GitLab contract and live acceptance boundary](gitlab-identity-and-access.md). Without configured authorization it returns Unknown and withholds access. Live GitLab OAuth acceptance is still pending; fixture success does not complete that criterion. Review-card functionality is not included.

Implementation scope for #54 and #36, reflecting the owner's 4 December 2026 clarification. This record supersedes historical team/curator/member proposals for this slice. It does not claim that the rest of B2B plan #53 has shipped.

## Account boundary

`identity.users.account_type` is `Personal` or `Work`, independently of suspension/bans, platform staff authority and project role. Personal accounts have no organization; Work accounts have exactly one. Existing accounts migrate to Personal without converting or moving their records. Public local and external registration create Personal accounts; profile updates cannot change type or company. The authentication session adds `accountType` and nullable `organizationId`.

Work accounts receive the published knowledge base, private reading marks/bookmarks/positions, account settings and their organizational workspace. Personal Practice, Interviews, optional assessments, existing personal code-check import/history, evidence, knowledge estimates and personal offline synchronization are unavailable to Work accounts through API as well as navigation. Work reading does not create knowledge evidence. Organization membership and management do not expose another person's reading history.

The web Work landing lists company and directly accessible projects, with the person's project role. The existing Sky design, light/night appearance and English/Russian copy are retained. Work accounts open Learn; the minimal Work page has no management forms, review-card workflow or invented task statuses. Account settings can update display name. Other project/company management UI remains #58.

Work accounts require an online session. They cannot enable or unlock a persisted offline workspace or start the existing personal agent OAuth consent flow. Personal workspaces and pending operations remain stored under their original owner IDs. Selecting Work clears the automatic Personal offline-unlock pointer without deleting that account's data. Missing type fields in older Personal offline snapshots remain compatible.

Personal/work linking (#70) will be a separate explicit 1:1 relationship between separate account IDs, never a shared login, profile mutation or automatic data transfer. Employer changes and permitted experience transfer remain #71; the retired Experience journal is not restored.

## Organization model

There is no team entity. People join projects directly; a grouping or directory cannot confer project or repository access.

A company has one explicitly assigned organization manager, employees, product projects and a repository registry. Company managers are Work accounts within that same company. Trusted provisioning creates the company, Work identities/credentials and manager assignment; there is no public company-creation, employee-activation or self-service conversion endpoint in this slice. #55 owns those production workflows and safe activation.

A project membership assigns one of `Lead`, `Developer`, `Observer` to a person. The same employee can be Developer in A and Lead in B; a project may have multiple leads. Managers create/manage company projects; leads manage project information, membership and repository links in their own projects. Developers/observers cannot manage membership. A person can leave their project. Leads can appoint replacement leads before leaving, but leaving without a replacement is permitted. Zero leads never triggers automatic promotion: only the organization manager can restore leadership.

Repositories belong to a company and are linked to projects. Several repositories can serve one product, and one monorepo can serve several products. A nested repository with its own remote is a distinct registered repository. Remotes are credential-free HTTPS/SSH configuration; the backend does not fetch them. Repository identity/remotes cannot be changed through a rename operation. Provider identity, canonical remote matching and local filesystem discovery remain #56/#57/#59.

## Authorization and database integrity

Every organization service operation resolves the authenticated actor's current Work account, company, account restrictions and current role. Cross-company or inaccessible project IDs return 404. An authenticated person lacking a management capability on an accessible project receives 403. Personal requests to organization endpoints and Work requests to personal-only functions receive `account_type_forbidden` (403). Organization management never grants platform Editor/Admin.

Company-level PostgreSQL transaction locks serialize configuration and membership changes. Permissions are reread after acquiring the lock, so a queued mutation cannot rely on a lead role revoked while it waited. Mutations use strong `If-Match`; membership, repository links and assignments use the parent project's ETag and increment that project's version. Missing/stale ETags retain the existing 428/412 behavior.

The additive `OrganizationsAndAccountTypes` migration creates the organization schema and account columns. Composite company/project/repository foreign keys prevent cross-company joins. Two explicit PostgreSQL composite foreign keys bind manager/project-member `(owner_id, organization_id)` to the unique identity `(id, organization_id)` index. They are migration SQL because making the nullable identity company column an EF alternate key would incorrectly disallow Personal accounts. Both composite constraints must be retained in later schema work. Repository assignments depend on both project membership and repository links; removing either removes the associated assignments.

Repository read access is the intersection of active Work identity, direct project membership, a non-Observer role, direct project/repository assignment and an `Allowed` decision from `IExternalRepositoryPermissions`. Organization/project leadership alone is insufficient. External `Denied` and `Unknown` decisions withhold access; every read calls the provider, which may reuse a verified GitLab decision for at most five minutes. GitLab.com requires effective membership and code-download permission even for public repositories. Local Work restrictions and disconnect apply immediately. These APIs serve permitted repository metadata, not repository source files.

Managers can administer the company repository registry as configuration metadata without receiving source access. Leads can inspect their linked repository IDs/names. Observers see only safe project metadata, never rosters or repository configuration. Downgrading a member to Observer removes direct repository assignments, so later promotion cannot silently revive a previous grant. Private attempts, local drafts and final review cards are not included in these response types; #68 owns the future card projections.

## API contract

All organization routes are authenticated and cookie-only in this slice, under `/api/v1/organizations`. Existing CSRF, expected-owner headers, no-store responses, Problem Details and cursor envelopes apply. Owner/company authority is never taken from a client role claim or owner header.

| Route suffix | Operations and authority |
| --- | --- |
| `/current`, `/{company}` | Read the current company; manager may rename `/{company}` with its ETag |
| `/{company}/employees?project={id}` | Company manager, or a lead of the supplied project; safe employee selector |
| `/{company}/projects` | List directly accessible projects (all company projects for manager); manager may create |
| `/{company}/projects/{project}` | Read safe project metadata; manager/lead may update |
| `.../{project}/members` | Manager/lead list; PUT/DELETE `.../members/{owner}` assigns/removes; self-removal permits leaving |
| `/{company}/repositories` | Manager registry list/create; PUT `.../repositories/{repo}` renames |
| `.../{project}/repository-links` | Manager/lead list linked IDs/names; PUT/DELETE `.../repository-links/{repo}` links/unlinks |
| `.../{project}/repositories/{repo}/members/{owner}` | Manager/lead PUT/DELETE grants/revokes direct assignment; grants require verified external permission for the recipient |
| `.../{project}/repositories`, `.../{project}/repositories/{repo}` | List/read repositories allowed by the full access intersection |

Project and repository creates return 201, `Location`, ETag and `versionToken`. Project/company/repository reads and mutations return the current ETag. Membership/link/assignment mutations return the updated project and its ETag. List cursors are bound to actor, company, project and relevant filters. Remote strings are not provider ACLs or proof of repository ownership.

## Verification and remaining acceptance

`OrganizationIntegrationTests` uses real cookie sessions and disposable PostgreSQL. It checks company/project isolation, independent roles, multiple leads, last-lead departure/recovery, privilege separation, database constraints, repository ACL intersection/revocation, observer downgrade, stale versions and role revocation while a request waits on the company lock. It also checks private reading/bookmarks and that reading creates no evidence.

Bearer tests issue genuine OAuth tokens, then deliberately alter the account type through trusted fixture SQL to simulate previously issued credentials. Personal scopes cannot bypass the persisted Work restriction. This fixture operation is not an account-conversion API.

`OrganizationMigrationTests` migrates a disposable database to the previous schema, inserts a personal account, learning session, private code check and offline grant, then applies the new migration and compares retained records.

`client/e2e-ui/work-accounts.spec.ts` exercises Work/Personal navigation, forbidden direct routes, material bookmarks, settings, language/theme variants, error recovery, empty projects and preservation of pending Personal records during account switching. Browser data is intercepted fixture data; these checks do not verify live GitLab, provisioning/email, or a deployed Work account. Final product acceptance remains the owner's manual review.

### Verified locally on 4 December 2026

- Host and client production builds passed; frontend lint passed. Vite still reports its existing large-bundle warning.
- 99 backend unit tests and 68 frontend tests passed, including the translation and copy guards.
- The complete PostgreSQL API run passed 143 of 144 cases. Its remaining authentication fixture assumed its topic was on the first catalogue page; that lookup now filters by its stable key, and the affected test passed a separate targeted rerun. No application code changed after that full run.
- All ten organization/account/migration cases passed in the full run. Historical migration seeding and administration fixtures were updated for the current schema, valid reading-only packs and catalogue pagination without changing product behavior.
- 66 distinct targeted browser scenarios passed across the existing profile, reading, agent and language flows plus the new Work-account flows. The corrected language cases and Work flows passed their final targeted reruns at desktop, tablet and 320px widths. Browser APIs were intercepted fixtures.
- Representative English/Russian Work and account-settings screenshots were inspected at desktop and phone widths in the existing Sky appearance. The mechanical design detector returned no findings.
- OpenAPI contains the account-type/company session fields and 14 organization route templates. Staged and unstaged diffs passed whitespace checks. No production migration, real company provisioning or GitLab integration was performed.
