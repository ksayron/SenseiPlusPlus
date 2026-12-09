# Separate administration application

The current [account and organization implementation](b2b/organizations-and-accounts.md) separates Personal and Work accounts and uses direct project memberships without teams. Company management is separate from platform Editor/Admin authority; the linked record defines the delivered scope and supersedes historical organization-role proposals below.

The staff application lives in `admin-client`, with its own build and URL. The learner application contains no topic creation/editing/archive controls, content authoring, user administration, aggregate analytics, or staff links, including when an Admin signs in. Personal goals, reflection, evidence, profile preferences, and experience approval remain learner functions.

## Access

| Role | Content and topics | Users and aggregate analytics | Action history |
| --- | --- | --- | --- |
| Learner | Read published learning content | No | No |
| Editor | Create, edit, validate, publish, withdraw; archive/restore topics and manage relations | No | Content actions |
| Admin | All Editor permissions | Search accounts, change roles/access, timed or indefinite bans, revoke sessions; platform/topic reports | All staff actions |

The backend resolves roles from `administration.account_access` on each request. Public registration always produces a Learner. The legacy topic write endpoints also require staff permission and record an audit entry. Browser cookies, CSRF checks, expected-owner headers, and version tokens apply to the separate app. Test role headers work only through the explicitly enabled test-assembly authentication handler in the Testing environment.

The local initial Admin was created as a separate account. Its generated credentials are in `.local/admin-credentials.txt`, ignored by Git and restricted to the current Windows user and SYSTEM. The password is not recorded in documentation or source code. Trusted host commands support deliberate creation and promotion; see [setup](../admin-client/README.md).

## Content workflow

Create or select a topic, then create a material draft. A material combines structured lesson blocks, exercises, hints, reference answers, explanations, rubrics, and versioned source references. Forms support Flashcard, Prediction, MultipleChoice, Ordering, Matching, and BugSpotting, including ordering and matching answer definitions. Source-key and choice-ID edits propagate to their existing references. Switching formats preserves authored choice text and resets accepted answers for review.

Save freely while authoring; incomplete text is allowed in a draft. Preview uses the learner renderer and evaluator. Publication requires server validation of the exact saved digest and explicit review notes from the authenticated Editor or Admin. Content keys are stable; the server assigns revision numbers. Published revisions are immutable: edit by creating a revision. Only unused authoring drafts can be permanently deleted. Topic metadata is managed explicitly rather than overwritten when a material is published.

Validation rejects unsupported formats, invalid answer mappings, unsafe content URLs, missing feedback, blank blocks/choices, invalid source dates, and rubrics without sources in the same revision. Images must already exist in the host's configured offline assets so publishing cannot break the shared downloadable library. An asset-upload/library workflow remains a useful future addition; arbitrary server-side image fetching is not implemented.

Topic/archive and content/withdraw actions first show usage totals and explain retention. Catalogue writes, session starts, and download issuance serialize through the same PostgreSQL catalogue lock. ETags reject stale updates; the draft editor retains unsaved changes and offers an explicit reload after a conflict. A database trigger preserves original reviews and installed content while allowing the one-way published-to-withdrawn availability transition.

## Withdrawal and retained downloads

Withdrawn material and archived topics disappear from new online selections and newly issued downloads. Existing sessions continue against their pinned versions. Earlier owner-specific downloads remain usable, including new offline sessions created later from those downloads. Synchronization checks the exact historical grant, its topic relations and roadmap stages, and normal ownership boundaries; it does not trust client timestamps to establish entitlement.

The learner's offline library retains older snapshots and offers a preferred saved download selector. Session selection uses one exact granted snapshot, preventing a session assembled from unrelated downloads. A live catalogue tombstone does not revoke an earlier download. Restoring a topic does not republish its withdrawn material revisions.

## Accounts and reporting

Permanent company offboarding is distinct from reversible platform suspension/ban. It requires current company management and prior transfer of management when applicable; it ends Work sign-in, rotates security stamps, revokes native grants/OAuth authorizations, and ends the Personal link and delegated review capabilities atomically. Repeating it is safe. Confirmed Personal history and Personal credentials survive. Work report author snapshots, attributes and submitted remaining findings remain available indefinitely to authorized leads, while final questionnaire content expires after one calendar month. Company management alone gives no report-detail permission. See [report retention and restoration](48-report-cards.md#contracts-and-storage).

Accounts are preserved rather than deleted. Suspension and bans are independent: timed bans expire at their server UTC expiry, while suspension continues until cleared. Role/access changes and explicit session revocation rotate the identity security stamp, requiring reauthentication on browser, mobile, and local-agent connections. Expiry or unbanning does not revive old sessions. The last active Admin cannot demote, suspend, or ban themselves until another active Admin exists. Access changes and reason changes are audited.

Reports show platform account totals and date/topic-filtered learning totals, session activity, popular topics/materials, catalogue counts, and learning outcomes. Checked objective answers, assisted attempts, answer-aware retries, and flashcard self-review remain separate. Reports contain aggregates, never learner answers or per-person performance reports. Dates are UTC and learning events use server receipt time; offline activity appears when synchronized. Session completion timestamps are recorded prospectively. Historical completed sessions without a reliable timestamp are disclosed and excluded from dated completion counts.

## Implementation and verification

The migration `20261129103105_AdministrativeWorkspace` adds staff access, mutable authoring drafts, audit records, withdrawal timestamps, grant issuance timestamps, and prospective session completion timestamps. It is additive and does not remove existing learning or identity records. API routes are under `/api/v1/admin`; generated OpenAPI includes them.

The application preserves the accepted Sky identity, light/night appearances, EN/RU interface selection, responsive navigation, scrollable tables, keyboard focus, recoverable errors, and unsaved draft navigation protection. Page bundles load separately. No deployment or production account change is implied by the local implementation.

Verification includes PostgreSQL API tests for role boundaries and spoof resistance, all six exercise formats, optimistic concurrency, immutable publication, withdrawal/archive retention, old-grant replay, timed bans, session revocation, last-Admin protection, audit visibility, and aggregate report separation. Browser tests cover role-filtered routes, publication prerequisites, withdrawal confirmation, versioned timed bans, and desktop/tablet/mobile layouts in light, night, and Russian variants. Live local acceptance verifies the generated Admin login, all staff read endpoints, and absence of admin controls in the learner UI.

Useful later additions are managed asset uploads, password-reset/account-invitation workflows, draft comparison and rollback by creating a revision, and exportable aggregate reports. They are outside this version.
