# ADR: Personal/Work linking and portable knowledge assessments

Status: accepted by the product owner on 5 December 2026; implemented locally for issues #70 and #71.

## Report-card integration — 7 December 2026

The current Work quiz now connects to scoped private assessment and report transfer. Both private reports and own-project imports may include an explicitly previewed, generic technical title/summary for copying into interview notes. This is the sole task-description exception below: employer/repository/internal names, corporate Q/A, raw code and URLs remain excluded. `AssistanceUsed` represents the current generic hints/AI checkbox without asserting a particular help source. See [the implemented flow, API, retention and validation boundaries](../48-report-cards.md).

## Decision and scope

Personal and Work remain separate identities, sessions and data owners. An optional link relates one Personal account to one active Work account in both directions. Changing employers means ending the previous link and proving control of the new Work account. Email matching never creates this link.

The existing code/understanding review agent produces two independent outputs at the end of a review:

1. A finalized Work report for the lead, containing the normal review outcome and change summary. The future observer projection remains limited to title and summary.
2. A private knowledge report containing all permitted final results for involved public concepts, including decreases, partial/incorrect answers and unassessed concepts, with brief general strengths/gaps.

There is no separate Personal agent. The review agent evaluates the effect of assessed answers, earlier Work attempts, assistance and limited task coverage on existing concept values. It proposes the next values; a task score does not directly replace overall concept understanding. Insufficient evidence preserves the previous value or unknown. The server validates and applies exact values without averaging, weighting, capping or running another assessor.

This delivery includes usable account/policy/consent/history UI, storage, API, migration and a local-agent assessment/transfer command path. That 5 December delivery did **not** implement the full Work review, exercise generation/grading or lead-card workflow. The 7 December integration above adds cards and scoped private transfer to the current quiz and uses the corporate model route; full review/exercise generation remain separate (#64/#66/#74). The command consumes real, already graded topic-tagged evidence supplied by that workflow; it does not substitute the small code quiz demo for it.

## Account lifecycle

Both accounts prove control using their own authenticated sessions and recent authentication. A ten-minute, single-use 256-bit challenge has three steps: initiate, propose the opposite account with the code, then return to the initiating account to inspect and confirm the pair. Security stamps are checked again at confirmation. A stolen code alone cannot finalize a link. Unique active-link database indexes and serialized mutations prevent concurrent pairs.

Either owner can unlink with that account's authentication. Personal unlink does not require Work access. Unlinking revokes delegated review access and stops future saves while retaining confirmed Personal records. A new employer requires a new explicit link; old reports do not move back to Work.

Temporary security restrictions retain the relationship but block review access and saves while restricted. Permanent offboarding is an explicit company-manager action, blocks Work access, ends the link and revokes grants. The company manager must transfer management before being offboarded. Deleting the Work identity also ends the link through a database trigger. Confirmed Personal history remains independent of the Work identity's lifetime.

## Company policy and owner consent

The company manager sets a standing company-wide transfer policy, disabled by default. Enabling it grants no Personal access and performs no transfer. Policy, active accounts, link and security stamps are checked again during private reads, submission and application.

For each review the owner may separately authorize the current **Work-derived** values and versions of a fixed set of at most 40 public concept IDs. The request names the model recipient, explicitly identified in the UI as agent-reported. The disclosure explains external processing and requires the owner to check the recipient against the app they started. The server cannot attest an arbitrary local client's claimed model identity.

The grant expires after 30 minutes and can be revoked from Personal settings. Linking alone grants no scope. It provides no Practice values, Personal history, interviews, answers, attempts or summaries. A dedicated bearer capability works only on review-scoped knowledge endpoints, including a receipt read for that authorized review and cannot authorize profile/history or general agent APIs. Normal account cookies and existing agent tokens cannot replace that capability. Browser mutations retain cookie authentication, CSRF, expected-owner checks and recent authentication.

The finalized lead projection is frozen before current Personal values enter the private assessment input. It is neither included in that model input nor serialized by the private-report upload. Private assessment failure leaves that finalized projection unchanged. Native state, capabilities and separate outputs use the existing Windows DPAPI-backed file store. The transfer path does not transmit the lead report.

## Portable report and application

The versioned shared contract is [WorkKnowledgeContract.cs](../../shared/Sensei.Client.Contracts/WorkKnowledgeContract.cs). Each report carries a report/review/snapshot/family ID, revision, optional replaced report ID, agent model and assessment-policy identifiers, assessment timestamp and the full involved concept list. Each concept carries its pinned previous value/version, proposed value, change state, brief feedback, assistance and answer-exposure flags. Values are finite fractions in `[0,1]`; unknown is `null`, never a fabricated zero or pass.

The payload has no corporate code, corporate task/question/answer, raw attempt history, employer/repository identity or URL fields. Optional `presentation` contains only the explicitly approved generic technical title and summary described above. Unknown JSON fields, common URLs, paths, code fences and recognizable credentials are rejected. These structural checks do not prove semantic redaction: generic feedback still requires the exact owner preview. Source evidence stays on the Work device. The optional excluded-name guard is available to the future integrated review pipeline.

Submission stages a pending report and changes no estimates. Personal displays every proposed value, including decreases, feedback and assistance. The owner confirms the entire permitted report or declines it; there is no favorable-result selector. The SHA-256 digest binds confirmation to the exact report. Repeated submission/application of the same identity and contents is idempotent; changed contents with the same ID conflict.

Application is atomic and checks every involved concept's previous value and version, even for unchanged/unassessed entries. Any stale concept rejects the whole save. The same agent must refresh current values, assess again and generate a new report for a new preview. It cannot ask the server to resolve the conflict mathematically. A family has at most one applied revision; replacement requires the current applied report ID, a higher revision and the same concept set. Logical families may span a renewed authorization.

Practice estimates keep their existing storage and calculation. Work-derived values have separate storage and are explicitly labeled in Profile. Retained results supply concept history, source-linked technology evidence from public catalog namespaces and practice suggestions. Practice remains an independent assessment source. These records survive unlinking, company policy changes and Work offboarding; company roles receive no private-report API.

## Deletion and recovery

Before deletion Personal previews the number and IDs of dependent reports. Confirmation binds that dependency set and its states to a separate digest; intervening changes require a fresh preview. The selected report text is erased and an idempotency tombstone remains. Applied descendants that depended on its concept values are invalidated. Invalidated records can also be individually deleted.

Affected Work values return to the exact last valid previously recorded agent value, or unknown. Their versions advance, preventing reuse of old snapshots. A prior family revision can become active again when its replacement is withdrawn. There is no server rescoring. Practice and the lead report remain untouched. Complete Personal-account erasure continues to use the product's broader account-retention design; this feature provides report withdrawal, not a new general account-erasure workflow.

## HTTP surface

Cookie routes require the authenticated owner; mutating sensitive routes require recent authentication. `versionToken` is used as a quoted strong `If-Match` for pair confirmation, unlinking and company policy changes. Missing/stale preconditions return 428/412. Private data responses are `no-store`.

| Routes | Purpose |
| --- | --- |
| `/api/v1/auth/account-link/` | Current pair |
| `.../requests`, `.../requests/{id}`, `.../claim`, `.../requests/{id}/confirm`, `.../{id}` | Start/read/propose/confirm/unlink |
| `/api/v1/organizations/{company}/knowledge-transfer-policy` | Manager reads/sets standing policy |
| `.../offboarded-employees`, `.../employees/{owner}/offboard` | Manager lists permanent offboarding or ends employment access |
| `/connect/work-knowledge/request`, `/connect/work-knowledge/poll` | Rate-limited native bootstrap; strong poll secret; no Personal data before consent |
| `/api/v1/work-knowledge/requests/{id}`, `/authorizations`, `/authorizations/{id}` | Personal inspects/decides/revokes review access |
| `/api/v1/agent/work-knowledge/snapshot`, `/snapshot/refresh`, `/reports` | Dedicated capability: scoped current values, refreshed snapshot, private report staging |
| `/api/v1/work-knowledge/values`, `/reports` | Personal current Work values and cursor-paged history |
| `.../reports/{id}/apply`, `/deletion`, `/withdraw` | Exact save, dependency preview, withdrawal |

Migration: `20261205110355_PersonalWorkKnowledge`, additive after the project review-rules migration. It creates separate link, authorization, policy, permanent offboarding, report and Work-value tables, constraints/indexes and the Work-deletion trigger. It preserves existing Practice tables and organization constraints. Apply through the existing deployment migration procedure; tests use isolated Docker PostgreSQL and do not migrate the regular development database.

## Usable review path

1. In Personal **Settings** or Work **Account settings**, start a link. In a separate browser session, authenticate the other account and propose the code. Return to the initiating account and confirm the displayed pair. Request IDs survive a same-tab reload/provider reauthentication without persisting the one-time code.
2. The company manager enables **Knowledge transfer policy** on the Work company page.
3. On the Work device, create a request file with the real review ID, public involved concept IDs and the configured recipient (`Codex CLI` for the current Codex route, `OpenRouter` for its current OpenRouter route):

   ```json
   {"reviewId":"REVIEW_GUID","conceptIds":["PUBLIC_CONCEPT_GUID"],"modelRecipient":"Codex CLI"}
   ```

4. Run `sensei-agent work-knowledge connect --server https://sensei.example --request request.json`. Open the returned URL in the linked Personal account, inspect the scope/recipient and authorize. Then run `sensei-agent work-knowledge poll --review REVIEW_GUID`.
5. Supply the finalized lead JSON separately from local evidence. Evidence entries are `{conceptId, conceptName, criterion, result, feedback, assistance, answerAware, attempt}`. `result` is `Correct`, `Partial`, `Incorrect`, `Unassessed` or `Observed`; `assistance` is `None`, `HintUsed`, `AnswerReviewed`, `ModelAssisted` or `Unspecified`. Include relevant previous attempts; neither code appearance nor an observed result alone permits a numeric change.
6. Run `sensei-agent work-knowledge assess --review REVIEW_GUID --family FAMILY_GUID --evidence evidence.json --lead-report lead.json`. This uses the existing configured review model route and creates protected separate outputs. Review the permitted private output locally. Model configuration/access is still required; no new credentials or separate Personal model are provisioned here.
7. Run `sensei-agent work-knowledge submit --review REVIEW_GUID`. Open the returned Personal Profile URL to preview and confirm the exact whole report. Until that confirmation, knowledge values stay unchanged. A stale save requires `work-knowledge refresh --review REVIEW_GUID`, another assessment and another preview. A correction to an applied family also supplies `--revision 2 --replaces REPORT_GUID` with its latest version/ID.

Only development loopback may use `--allow-insecure-loopback`. Tokens are not printed or placed in URLs. Native HTTP redirects are disabled. Resuming a review cannot silently change its server, concept list or recipient.

## Verification and boundaries

Verified locally on 5 December 2026: 87 selected backend regression tests passed on isolated Docker PostgreSQL, followed by all 13 final account-link/knowledge integration tests after the lifecycle and deletion fixes. All 26 local-agent tests, 68 client unit/copy tests and 34 selected EN/RU desktop/phone browser scenarios passed. Client lint/build and the EF pending-model-change check passed; the design detector reported no findings. The client build retains the existing large-chunk warning.

- Docker PostgreSQL API integration checks cover two-account proof and races, owner isolation, capability scope, exact/idempotent application, stale values, decreases, policy/security-stamp revalidation, Personal unlink during Work restriction, permanent offboarding, Work identity deletion, replacement rollback, dependent deletion and Practice isolation.
- Local-agent tests cover private assessment behavior, insufficient evidence, separate lead output, portable schema restrictions and transport that sends only the private report and verifies its receipt.
- Playwright fixtures cover EN/RU at desktop and 320px phone widths: recent authentication, linking/unlinking, authorization/revocation, private decrease preview/save/delete, separate Practice values, standing policy and permanent offboarding. Existing profile and Work-account scenarios also pass. Light and night screenshots were inspected; these browser tests use controlled API fixtures, while real cookie/CSRF/database behavior is exercised by API integration tests.
- Client unit tests/copy guard, lint and build pass. No live external model, corporate VPN/provider, OAuth-provider round trip, production deployment or complete exercise-to-lead workflow was exercised for this delivery. Those remain explicit integration acceptance work.
