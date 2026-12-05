# Project review rules — issue #60

This delivery adds versioned project rules to the existing Work project page and
a local rules/context demonstration. Complete Work review integration remains in
#59, #63 and #64. Wiki article fetching is deferred.

## Management and versions

An active organization manager or directly assigned project Lead can save a new
revision. Developers and Observers can read current settings; history is
manager/Lead only. Cross-company requests reveal no rules. Saves require the
current project ETag and use the existing company lock shared with membership
changes. Each successful save appends a revision and advances the project version.
A stale save returns 412 and is never replayed automatically.

The editor retains the draft on conflict, exposes current rules for comparison,
and requires explicit discard before loading them. Failed reads clear displayed
rules. Lost management authority removes the draft and history. Drafts exist only
in page memory; leaving/reloading loses unsaved input.

Settings contain the base instruction (16,000 characters), additional guidelines
(32,000), optional root `CODESTYLE.md`, a repository-wide allow/deny switch for
additional reading, and up to 20 titled HTTPS wiki references without credentials.
Both source-file use and additional reading default to disabled. Each saved
revision retains author ID and creation time.

## Source order and snapshots

| Source | Treatment |
| --- | --- |
| Current access, exclusions and outbound controls | Host-enforced boundaries; authored text cannot replace them. |
| Web instruction and guidelines | Primary authored rules, priority 2. |
| Selected root `CODESTYLE.md` | Supplementary rules, priority 1, from HEAD captured at pass start. |
| Supporting code and developer text | Untrusted context, priority 0, never an access grant. |
| Wiki links | Reference metadata only; no fetching or traversal. |

`CODESTYLE.md` is the initial predefined filename. Further filenames are an
extension. Sensei's development `AGENTS.md` and copy guide remain separate. Reading
the selected style source is explicitly enabled separately from reading supporting
code. Working-tree or staged style edits do not change the current pass. A later
pass uses its current local HEAD; local commits can change rules without a separate
lead approval, as chosen in planning.

A local pass retains the web revision, HEAD, staged raw-diff fingerprint, applied
texts with SHA-256 hashes, source kind/path/revision/priority, context requests,
provided context and system limitations in protected storage. A fingerprint is
not proof that all files were reviewed. Missing/unsupported style sources and
unloaded wiki references are limitations, never silently applied rules.

Rule content stays fixed, while current access must remain valid for each new
operation. Revoked, expired or mismatched company/project access stops further
operations. Additional reading requires both the saved and current allowance;
a later permissive setting cannot widen an existing denied pass. The future
sending host must separately recheck current outbound restrictions before sending.
#60 itself performs no external send.

## Context requests

Denied or unavailable reading creates a visible request containing path, reason,
state and unavailable reason. States are `Pending`, `Read` and `Provided`. Manual
text for a pending request is labeled `DeveloperProvided`; it cannot modify rules,
authorization or limitation history.

`LimitedContext` is system-derived from limitations and pending requests, separate
from any future editable summary. Providing text changes request state but retains
the original restriction and `LimitedContext`. This records restricted provenance,
not proof that the supplied answer was insufficient. It is not a knowledge score.

The reader uses only fixed read-only Git operations, disabling external diff/text
conversion and filters. It reads regular UTF-8 blobs up to 64 KiB. It excludes
symlinks, submodules, ignored/credential paths, binary/unsupported content and
recognized credentials. Manual text obeys the same ignored/credential path,
encoding, credential and size checks. A pass allows 20 requests and 256 KiB of
supporting text. There are no model-specified commands, builds/tests or Git hooks.

## API and integration contract

Paths are beneath `/api/v1/organizations/{organization}/projects/{project}`:

- `GET /review-rules`: `{rules, versionToken}` with the project ETag. Before the
  first save, revision 0 contains empty, denied settings.
- `PUT /review-rules`: settings with strong `If-Match`; returns the new revision
  and project ETag. Missing precondition is 428; stale precondition is 412.
- `GET /review-rules/history?limit=...&cursor=...`: standard paginated revisions,
  ascending by revision; the cursor is bound to actor, company and project.

`ProjectReviewRules` schema 1 contains `organizationId`, `projectId`, `revision`,
`settings`, `createdBy`, `createdAt`. Settings contain `instruction`, `guidelines`,
`useCodeStyleFile`, `allowRepositoryContext`, `wikiLinks: [{title,url}]`. There is
no access token, provider endpoint, model credential or sender configuration.
Exported JSON is authored configuration, not proof of current server authority.

`ProjectReviewRulesService` takes a current-permission callback supplied by its
host. Production callers must obtain it through authenticated server access, never
model output, answers or exports. #59 supplies repository/project binding; #63
supplies inference access; #64 integrates these rules with real review, preview
and results. Prompt interpretation and review quality belong to #64. Existing
Personal code-understanding quizzes remain unchanged.

## Try this delivery

1. Apply the `ProjectReviewRules` EF migration through normal local setup. Use an
   existing Work manager/Lead provisioned through [company onboarding](company-onboarding.md).
2. Open **Work → project → Project review rules**. Save rules and inspect history.
   Use two sessions to verify that the second stale save retains its draft and
   cannot overwrite the first session's changes.
3. Enable `CODESTYLE.md`, keep additional reading denied, and choose **Download
   rules for local demo**. Handle the exported instruction file as company data.
4. In a repository with committed `CODESTYLE.md` and a supporting file, run on Windows:

   ```powershell
   dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -- review-rules-demo --repository C:\path\to\repo --rules C:\path\to\rules.json --context src/example.cs
   ```

   Output explicitly says `OfflineDemo`: no server access verified, no model called,
   no code sent. Inspect applied sources, saved pass ID, pending request ID and
   `LimitedContext`.
5. Save requested context as UTF-8 text, then use the returned IDs:

   ```powershell
   dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -- review-rules-demo-provide --pass PASS_GUID --request REQUEST_GUID --file C:\path\to\context.txt
   ```

   The request becomes `Provided`; the restriction stays visible. Default storage
   is Windows DPAPI protected. Custom `--state-dir` must be outside all Git
   repositories. Demo passes use a separate protected document; demo access cannot
   operate on future authenticated Work passes.

This slice does not claim end-to-end Work/model acceptance or live provider
validation. It exposes the local snapshot and context behavior for demonstration
while the linked integrations remain separate.

## Verification — 5 December 2026

- Backend build, 99 unit tests and four architecture tests passed. The generated
  OpenAPI contract includes all three rules endpoints.
- Eleven organization integration tests passed with real cookie sessions against
  a fresh isolated PostgreSQL 18.3 database. The new test covers defaults,
  manager/Lead writes, Developer/Observer denial, tenant isolation, missing/stale
  preconditions, competing saves, preserved history, pagination, demotion and URL
  validation. Migration application passed; EF reports no pending model changes.
  The normal application database was not migrated or reseeded.
- Eighteen distinct local agent tests passed across the full and focused runs,
  including six new rules/context cases. These cover HEAD pinning, priority,
  restricted/manual context, current revocation/expiry, path traversal, binary,
  size/ignore/symlink exclusions and isolation of offline demo storage.
- A real Windows CLI/DPAPI smoke test passed: a staged style edit did not replace
  HEAD rules, denied context produced a pending request, and manually provided
  instruction-like text could not change policy or remove system limitations.
- Client lint, production build and 68 unit/copy tests passed. The existing large
  JavaScript bundle warning remains.
- Eighteen browser cases passed across the new rules and existing project-access
  scenarios at desktop and 320px widths. The new eight cases cover RU/EN save,
  history, exported JSON, stale draft recovery, role revocation and failed reads.
  API/provider states in these browser tests are fixtures, not live GitLab/model
  acceptance. Desktop English and narrow Russian renders were visually inspected;
  no horizontal overflow was found. The mechanical design detector returned no
  findings. The existing Sky design and controls were retained.
