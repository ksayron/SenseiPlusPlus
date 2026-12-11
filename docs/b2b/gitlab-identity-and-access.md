# GitLab identity and repository access — ADR 56

Decision accepted on 4 December 2026 for issues [56](https://github.com/ksayron/SenseiPlusPlus/issues/56) and [57](https://github.com/ksayron/SenseiPlusPlus/issues/57).

## Contract

The first release targets GitLab.com. Each employee connects their own GitLab
account from an existing authenticated Work account. This is a company integration,
not another sign-in method, a Personal-account link or a provisioning mechanism.
Sensei never creates GitLab users or changes GitLab ACLs. Self-managed GitLab,
SCIM/SSO, task import, remote matching in a local agent and review cards are outside
this delivery.

Company managers configure an OAuth application's client ID and secret. The host
sets `GitLab__PublicOrigin` (or the existing `Authentication__External__PublicOrigin`)
to its externally reachable origin. Production requires HTTPS. Register exactly
`<origin>/api/v1/organizations/<company UUID>/gitlab/callback` in the GitLab app.
The confidential authorization-code flow requests `read_api`, uses PKCE S256,
one-time state, a browser correlation cookie, the original Work owner and security
stamp, ten-minute expiry and the connection/configuration version.
Saving configuration requires an authenticated company manager; if the manager has enrolled an authenticator, a fresh factor check is required. Linking, manual review and disconnect still require recent
authentication. All writes require CSRF protection.
Callbacks cannot change the signed-in Sensei account or choose a different owner.

`read_api` permits reading the employee's accessible GitLab API resources, beyond
the registered repositories. Sensei uses it for stable identity verification (without enumerating private email addresses),
membership and code permission metadata. No repository source is fetched by this
integration. It requests neither `api` write scope nor `read_repository` Git scope.

The stable binding is `(organization, configured GitLab instance ID, provider user ID)` with
one owner per provider identity in a company. A username or email change does not
create a different identity. A connection retains its claimed provider ID after
disconnect; assigning a different identity is not silently supported by reconnect.
Conflicting bindings are rejected, not merged or transferred.

## Identity mapping

| Case | Result |
| --- | --- |
| Signed-in Work owner completes the browser-bound OAuth flow; active GitLab user and immutable numeric ID verified, no conflicting binding | Connected. Username and matching email are not proof and are not required. |
| Historical pending identity | No access and no automatic migration. Owner may explicitly reconnect the same GitLab ID. |
| Manager explicitly approves a pending mapping with a reason and current version | Connected; actor, organization, stable identity and reason audited. |
| Manager explicitly rejected a historical pending mapping | Credentials cleared. An ordinary reconnect, disconnect or configuration edit does not lift that denial. |
| Provider identity already belongs to another Work owner in this company | Reject; no account takeover. |
| OAuth account is blocked/inactive, a callback is replayed, owner/stamp changes or evidence is malformed | Withhold access; replay/invalid callbacks cannot replace credentials. |

The legacy manager review API exists only for historical pending rows; normal new connections have no approval queue. Linking never grants a repository role or repository permission. Conflicting IDs are rejected under a transaction lock and per-instance unique key.

## Effective repository access

Work review/HOTFIX requires an active Work account in the company, a **Lead or Developer** role in the Sensei project, and a company-registered repository linked to that project. When the repository is already pinned to its immutable project ID on the selected, enabled GitLab instance, the employee's own verified GitLab access replaces a duplicate Sensei repository assignment. The manager's access or public visibility does not stand in for the employee's access. Manager-only and Observer roles are not contributors.

A manually linked but **unpinned** repository is not automatically eligible, even with a familiar GitLab URL. Import/verify the provider pin first, or use the pre-existing assigned path and its required external check. Other provider paths retain their existing rules. Merely discovering a GitLab group, project or issue does not create a Sensei project role or change report recipients. Authors, leads and observers retain the original report visibility and redaction rules.

The external adapter requires both:

1. GitLab's `project.userPermissions.downloadCode`, with an active `currentUser`
   whose stable ID equals the connection; and
2. the connected user's effective membership returned by
   `/api/v4/projects/:id/members/all/:user_id`, including inherited/shared membership.

Both requirements apply to public repositories. Removing effective membership
removes Work access even if the repository remains public. Custom roles permitting
individual file views without clone/download permission are conservatively denied
in this first slice. Numeric role thresholds and a successful public project lookup
are insufficient evidence.

## HTTP boundary

All routes below use `/api/v1/organizations/{company}/gitlab`, cookie
authentication and the persisted Work/company boundary. Non-GET mutations require
CSRF. An enrolled manager must pass step-up for configuration changes; unenrolled managers do not acquire a new password prompt. Saving unchanged settings preserves existing authorizations. `start`, manual review and disconnect still require recent sign-in.

| Route | Authority and result |
| --- | --- |
| GET/PUT `/configuration` | Company manager; reads secret-presence only, updates with strong `If-Match`. The initial virtual configuration has version 1. |
| POST `/start` | Employee; returns the GitLab authorization redirect and sets the correlation cookie. |
| GET `/callback` | Same Work owner and browser; consumes one-time state. The legacy Settings URL forwards Work users to Work → Integrations → GitLab with the same result code. |
| GET/DELETE `/connection` | Employee's own connection status or immediate local disconnect with provider-revocation confirmation. |
| POST `/sync` | Employee; force-checks currently eligible linked repositories (enabled GitLab pin or legacy assignment) for their own Lead/Developer projects and returns named permission decisions, timestamps and versions. |
| GET `/pending` | Company manager; only this company's pending employee identity proofs. |
| POST `/pending/{owner}` | Company manager; `approve`, required `reason` and observed `version`; no caller-supplied provider identity or tokens. |

Views never return OAuth tokens, flow verifiers, correlation values or client
secrets. API state/decision values remain stable protocol identifiers; displayed
labels are localized independently.

The server only contacts fixed `https://gitlab.com` OAuth/API endpoints, with
redirect following disabled. HTTPS, SSH and scp GitLab.com registered remotes supply
a validated project path, never a fetched URL. The first successful project identity
is pinned to the registered repository; a different project at the same path is
denied. Namespace/path migration and re-registration are separate administrative
work, not automatic identity replacement.

## Manager repository import

In Work → Integrations → GitLab, a company manager with a connected GitLab
identity can choose **Import from GitLab** to preview active GitLab group
repositories using the existing `read_api` authorization. The same page
contains the connection, permission refresh, and manual repository registry.
The preview groups the manager's GitLab project memberships by namespace; it
excludes personal and archived projects, omits groups without matching repositories,
and never fetches repository source.
The manager maps selected repositories to existing Sensei projects and confirms
the import. Nothing is imported merely by connecting an account.

GET and POST `/repository-import` accept the configured instance ID. The server
rechecks the selected provider project IDs and organization destinations when
importing, registers and links them in one transaction, and pins each to the
GitLab instance and numeric project ID. Repeating the same import reuses the
same registrations and links. Ambiguous or changed identities fail without
overwriting existing registrations. This does not import users, create
assignments, or change any GitLab permissions. Each developer must still
connect their own identity and pass the existing repository access check.

## Five-minute reuse and errors

Successful Allowed/Denied decisions expire five minutes after verification.
Cache identity includes company, owner connection/version, repository and OAuth
configuration version. Cache hits, transient failures and token refresh never
extend a grant's deadline. Unknown results have no usable lifetime.

| Event | Behavior |
| --- | --- |
| Cached Allowed younger than five minutes | May be reused, including during an outage. |
| Never verified, expired or changed connection/configuration | A successful fresh check is required. |
| Provider timeout, 429, transport error or malformed/partial response | Unknown; no expired access fallback. |
| Explicit no membership/code permission, 403 or 404 | Denied; replaces the older grant immediately when observed. |
| Inactive/mismatched current user, invalid/revoked token | Reconnect required; cached grants unusable. |
| Local disconnect, company configuration change or Work restriction | Stop local access immediately. |

A GitLab membership revocation can take up to five minutes to affect Sensei.
Synchronization can force a check before expiry. It checks only repositories linked to the employee’s eligible Sensei projects (provider-managed or explicitly assigned);
manager repository discovery and import are a separate operation. A known failure from a forced check does not preserve an
older grant. Decision, check/expiry timestamps, reason code and sync version are
stored without source content or provider response bodies.

Tokens and client secrets are protected using ASP.NET Data Protection with company,
owner and purpose isolation. Production must persist and protect the existing Data
Protection key ring across restarts/replicas. Losing it requires reconnecting.
Database advisory locks serialize refresh/configuration/connection changes across
processes. Both rotated tokens are saved atomically in a separate permission scope,
so a later failed project mutation cannot roll them back. There is no fallback to
another employee or company's credential. Disconnect clears local credentials even
when GitLab revocation cannot be confirmed; the UI reports that case and directs the
employee to GitLab's Authorized applications.

## Validation and live setup

Automated provider fixtures cover explicit OAuth without matching email, identity conflicts, legacy pending/rejected
mapping, direct/inherited membership, public access, expiry/outage boundaries,
revoked credentials, token rotation and company isolation. UI checks cover both
languages, narrow/desktop layouts, connection errors and manager review.

Live target: [gavriki/sensei-integration-demo](https://gitlab.com/gavriki/sensei-integration-demo).
During planning, authenticated Git read succeeded at HEAD
`7e116adf4667e6bdc8a5d2cd8fe996b39cd88341`; the available Git credential returned
`403 insufficient_scope` for the project API. This does not validate OAuth or ACL
synchronization. Live acceptance requires the configured OAuth application and
employee authorization; record those results separately from fixtures. Do not close
provider-dependent acceptance on fixture evidence alone.

## Local verification on 4 December 2026

- Host build and generated OpenAPI passed; EF reports no pending model changes.
  Locked solution restore passed. No new runtime package was introduced.
- Full PostgreSQL API suite: 161 passed. The final focused run after response-contract
  and disconnect-reporting changes: 15 passed (14 GitLab cases and the last-Admin invariant).
- Backend unit tests: 99 passed; architecture checks: 4 passed. The Organizations
  module now uses its host account-directory port instead of referencing Identity
  Domain directly. The last-Admin fixture uses an isolated database so other test
  companies' legitimate platform Admins cannot invalidate its premise.
- Organization/onboarding/migration regression checks: 13 passed, preserving
  existing Personal records during schema upgrades.
- Client build, lint and all 68 unit/copy tests passed. Vite retains its existing
  large-chunk warning.
- The generated mobile DTO subset was refreshed for the existing account-type and
  organization fields; its generator check and all 12 mobile core tests passed.
  Android CI setup explicitly requests `platform-tools`, avoiding the action's
  obsolete `tools` default. Mobile CI runs from its SDK-pinned directory with exact
  SDK selection, preventing the hosted runner's newer SDK/workload from changing
  the implicit ILLink dependency under locked restore. An Android APK was not built locally.
- Fourteen Work/GitLab browser scenarios passed at desktop and 320px widths, in
  English and Russian. The six GitLab scenarios passed again after the permission
  disclosure update; screenshots were inspected. These browser APIs were fixtures.

These checks do not establish real GitLab OAuth, custom-role or inherited-membership
behavior against the live demo. That acceptance remains pending app configuration
and employee authorization. Issues 56 and 57 must remain open until it is recorded.

## Live Burmalda configuration on 5 December 2026

The employee connected GitLab and completed the company identity review. The
existing Work session showed the approved connection to `@ksayronin`, with no
pending reviews. Through the Sensei UI, the company manager registered the three
`burmalda_dev` repositories (`burmalda-backend`, `burmalda-web`, `burmalda-infra`),
linked them to one Burmalda project, and assigned the employee as Developer.

The project page now exposes the existing repository grant endpoint and lists
repositories available to the current account. Each grant checks the recipient's
external permission before it succeeds. All three grants succeeded, and the
account's accessible repository list contained all three correct GitLab remotes.
The Settings permission refresh then returned **Repository access verified** for
each repository, with five-minute expiration timestamps. These were live GitLab
OAuth/API decisions, not provider fixtures. Repository source was not fetched,
and no GitLab repository or ACL was modified.

The added grant flow also passed four fixture browser cases (English/Russian,
desktop/320px): rejected unverified grants, excluded Observers, successive strong
version preconditions, and accessible repositories retained after reload. Client
build, lint and all 68 unit/copy tests passed.

Live follow-up confirmed inherited Owner membership: GitLab's backend repository
member page showed `@ksayronin` inherited from Burmalda_Dev, with zero direct
members, while Sensei's live permission refresh verified all three repositories.

The attempted live disconnect was rejected with the recent-authentication error
before changing the connection. The connection remained Connected, and the
unexecuted confirmation was cancelled. Completing disconnect/reconnect requires a
new Sensei sign-in. The available GitLab identity is the sole Burmalda group Owner;
membership removal requires a second account controlling a disposable test project
so the test cannot lock out group administration.

Four focused PostgreSQL integration cases passed again with the simulated GitLab
provider: five-minute expiry/public-read membership checks, refresh and revoked
credentials/local disconnect, immediate local role removal with committed token
rotation, and callback invalidation after disconnect. These do not establish live
membership-removal or disconnect/reconnect acceptance.

Live public-membership removal, five-minute revocation, custom-role membership and
disconnect/reconnect remain unverified. On 5 December the owner explicitly deferred
these checks to prioritize submission and defense of the whole coursework project.
They do not block that delivery path. Resume prerequisites and exact steps are in
the [coursework delivery checklist](../uni/coursework-delivery-checklist.md#deferred-gitlab-live-checks-return-here-after-the-coursework-path-is-stable).
Deferral does not establish a pass or complete the remaining acceptance scope;
PR review/merge remains a separate decision.

## Discovery in Work

Work lists assigned Sensei projects separately from additional projects visible through the signed-in employee's GitLab identity. Opening a GitLab-only project shows authorized GitLab repository links, not team members, review rules or reports. These links do not assign a Sensei role, grant repository access, or change which reports the agent can submit or read.

A manager can selectively import repositories, or explicitly map an entire GitLab group to a product in **Work → Integrations → GitLab**. Selective imports discover only already-linked repositories pinned to immutable GitLab project IDs. Whole-group mapping also covers future visible repositories in that exact namespace, pinned to the provider group ID, path and instance; it does not recursively opt in subgroups. Removing the group mapping does not remove individual repository links.

The discovery endpoint rechecks the employee's own connected identity, active effective membership (including inherited membership) and code-download permission. A pending identity, unpinned legacy remote, similarly named project, or GitHub mirror does not confer GitLab discovery. Discovery examines at most four connected instances and thirty repositories per request; provider deadlines and these bounds may produce an incomplete list; refreshed results replace stale ones. Discovery cannot approve identities or grant access.

## Official API references

- [Authorization code, PKCE, refresh rotation and revocation](https://docs.gitlab.com/api/oauth2/)
- [Read API and OAuth scopes](https://docs.gitlab.com/integration/oauth_provider/)
- [Effective project membership](https://docs.gitlab.com/api/project_members/)
- [GraphQL token scopes](https://docs.gitlab.com/api/graphql/)
- [Effective code-download capability](https://docs.gitlab.com/api/graphql/reference/objects/#projectpermissions)
