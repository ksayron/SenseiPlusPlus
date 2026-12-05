# Project repository access — issue #58

This completes the organization interface over the company onboarding and GitLab foundations. Company managers register repository names and remotes. Project leads choose registered company repositories and link or unlink them within their projects. Registration and linking configure metadata; source access still requires a direct assignment and valid GitLab permission.

The existing model has direct project memberships with Lead, Developer and Observer roles. There is no team entity or inherited team access. Multiple leads, different roles across projects, explicit departure and manager recovery after the last lead leaves remain supported.

## Project view

Managers and leads select a linked repository and see its project members, Sensei assignments, GitLab verification source, check time, expiry and effective access. They can grant an eligible member's assignment or remove an existing assignment. Developers and observers cannot retrieve the roster or selector through direct API calls. Observers cannot receive repository assignments.

Denied, unknown or expired GitLab verification prevents effective access while retaining the Sensei assignment. A later valid check can make that assignment effective again. Explicit removal deletes it. Observer downgrade, project-member removal and repository unlinking also remove dependent assignments. Unlinking requires confirmation explaining that consequence.

Roster reads inspect stored verification without contacting GitLab or refreshing another employee's tokens. Existing grant and employee synchronization operations perform provider checks. Inspection validates current Work access, connection state, configuration/connection versions and expiry. A stored `Allowed` value alone cannot establish access after disconnect or configuration changes.

The existing five-minute reuse policy is unchanged: an external revocation can take up to five minutes to affect Sensei unless an explicit check observes it sooner. Unknown/expired verification never extends an old grant. See [the GitLab contract](gitlab-identity-and-access.md).

## API and client behavior

| Operation | Response and boundary |
| --- | --- |
| `GET /api/v1/organizations/{company}/projects/{project}/repository-options` | Paginated registered company repository IDs/names for the manager or lead of this project. No remotes or credentials. |
| `GET /api/v1/organizations/{company}/projects/{project}/repositories/{repository}/access` | Paginated member ID/name/role, active state, assignment, safe provider decision/reason/timestamps and effective access. Manager/lead only; repository must be linked to this project. `Cache-Control: no-store`. |

The parent route identifies the project/repository; its cursor is bound to actor, company, project and repository. The roster includes no member emails, provider usernames, tokens or provider response bodies. Company registry editing stays manager-only. Existing project ETags, transaction locks and grant/revoke/link operations remain authoritative. Management authority is rechecked before returning a roster.

Accessible-repository lists add `permissionExpiresAt`. The page revalidates on focus/visibility return, verification expiry and a bounded interval while visible. Controls are disabled during validation; failed reads discard privileged data. Unchanged form drafts survive revalidation. Lost authority removes management controls on the next validated response; the server checks every request independently.

Version conflicts refresh state and require another deliberate write after reviewing current data. Uncertain mutation results are never silently replayed. The interface preserves Sky controls and both localizations; narrow screens use labeled vertical rows.

## Verification and limits

- Client: 68 unit tests including translation/copy guards, lint and production build passed. The existing large-bundle warning remains.
- Browser: 15 new cases cover desktop, tablet and 320px layouts, RU/EN linking/removal/unlinking, keyboard focus, expiry, role revocation, failed reads, preserved form input and no write replay. Existing Work-account browser coverage also passed (12 cases). Provider states are controlled fixtures.
- Backend: 25 organization/GitLab integration cases passed across the main run and focused retries, using real PostgreSQL and cookie sessions. New coverage checks selector/roster authorization, tenant/project isolation, assignment retention/removal and stale cached `Allowed` after disconnect/configuration changes. Provider responses are fixtures. The existing lock-wait test now clears the transaction statistics snapshot before polling; timestamp assertions respect PostgreSQL microsecond precision.
- Real local UI acceptance used a separate `sensei_58_app` database and UI-created accounts. Creation, activation/sign-in, manager registration, lead linking/unlinking, role changes, two leads, last-lead recovery, denied developer/observer calls and company isolation passed. With GitLab unconfigured, grants stayed denied and the roster showed that state. No successful provider permission was fabricated.
- Desktop and 320px RU/EN layouts were inspected with no horizontal overflow. The mechanical design detector returned no findings.

Logs, screenshots and private acceptance credentials remain in ignored `.local/issue58-*` files. Test and UI acceptance databases are separate from normal application data; existing data was not reset or reseeded. External GitLab acceptance retains the separately recorded #56/#57 boundary. This delivery adds no claim of live provider validation.

#59 local remote matching, review cards, productivity dashboards, rankings, notifications and task tracking remain outside this change.
