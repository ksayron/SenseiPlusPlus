# Backend reference library

Expanded on 3 December 2026: **447 technical concepts, 72 navigation containers,
18 top-level subjects and 472 language localizations**. The original 40 concepts
and all 80 material definitions retain their keys, revisions and exact contents.
General HTTP, database and testing topics now belong to their own subjects.

## Content and boundaries

The new inventory adds 407 concepts covering .NET runtime/application libraries,
ASP.NET Core, SQL, PostgreSQL, SQL Server, SQLite, MongoDB, EF Core, ADO.NET,
Dapper, networking, HTTP/REST, SignalR/gRPC, security, messaging, RabbitMQ, Kafka,
distributed application patterns, caching/Redis, Docker, Kubernetes, observability,
testing, Git and CI/CD. The English and Russian concept names share one identity.

Oracle, Raft/KRaft internals, frontend and mobile curricula are excluded. There
are no new exercises, scoring rules or agent changes. Existing checks can select
new active concepts; this does not guarantee exhaustive assessment of a diff.
Opening, reading or bookmarking material still creates no knowledge contribution.

The [complete source register](backend-source-register.md) and its
[machine-readable counterpart](backend-source-register.json) list every added
concept, its subject, audited project context or common-addition designation,
native source URLs, source-check dates, reuse conditions and availability.
Project context includes supporting foundations; it is not a claim that every
named library appears in each referenced project file. Dapper, gRPC, Redis, Kafka,
SQL Server and MongoDB additions are explicitly distinguished from project usage.

## Native sources and gaps

The 209 added source articles supply 392 localizations: **345 imported source
excerpts and 47 external reference entries**. Together with the original 80,
there are 249 common materials, 249 EN localizations and 223 RU localizations.
An article can serve multiple concepts through the existing `MaterialConcept`
association; its text and translation pair are not duplicated for each concept.

Both source languages were fetched and checked independently. Source paragraphs,
lists and examples keep their wording. Formatting is converted to existing reader
blocks, images are omitted, excerpts end at block boundaries, and attribution,
licence and full-article links remain in the reader. Source examples are reference
examples, not a claim that every fragment was compiled against this application's
.NET 10 target. Runtime/dependency targets were not upgraded.

Metanit is the preferred Russian reference where it covers the subject. Its
Russian indexes were checked with the web reader because direct Python TLS
requests timed out; this separate verification is recorded in `web-checks.json`.
Microsoft and Kubernetes passages use their documented reuse licences. Other
sources are explicitly presented as external readings,
with a link instead of a fabricated article. No full Metanit articles were copied.
The distributed [source notices](../../client/public/backend-source-notices.txt)
include Microsoft's separate MIT notice for documentation code examples and
the CC BY 4.0 documentation licences; the notice is also shipped as a public app asset.

There are **53 explicit concept/language gaps**, all Russian, corresponding to
26 source localizations. These include product-specific Dapper, FluentValidation,
Hangfire, MediatR, Jenkins, RabbitMQ and Redis details; advanced Kafka delivery;
one distributed-locking reference; and 14 unavailable Kubernetes Russian pages.
The register differentiates a missing counterpart, an HTTP failure and a valid
external reference whose body is not imported. These are bounded search/request
results, not claims that no Russian explanation exists anywhere. Missing languages
are never generated or silently relabelled; a valid English entry remains English.

## Authoring and installation

```powershell
# Deterministic offline generation, source/identity checks and drift detection.
python scripts/Build-ReadingLibrary.py
python scripts/Check-BackendLibrary.py
python scripts/Build-ReadingLibrary.py --check

# Explicit network refresh only; authoring dependencies are separate from runtime.
python -m pip install -r scripts/reading-requirements.txt
python scripts/Fetch-BackendLibrary.py --refresh
```

The inventory lives in `scripts/BackendLibraryCatalog.py`; source locations and
licences in `scripts/BackendLibrarySources.py`; checked source snapshots in
`scripts/content/backend-library/`. Ordinary builds neither contact sources nor
translate text. The fixed 80-definition integrity baseline must not be regenerated
to accommodate an unintended original-content change. A changed source article
receives a new language-specific revision on refresh; transient failures preserve
the last checked article and record the failure. Review the resulting definition
and digest before publication.

The existing `--reading-library=validate|install|publish` maintainer commands are
retained. Installation adds concepts, material associations and containment edges
without deleting unrelated associations or user state. Validation requires each
concept/language to have an actual associated material or an explicit source gap.
Navigation containers carry no source gaps or reading packs. No schema migration,
database reset, retirement operation or new public API is required.

The expanded catalogue exposed a search performance defect: the old filter
rescanned complete branches for every material card. The existing hierarchy now
indexes descendant material IDs once, and search unions those sets once per
render. Shared associations, version-only links and branch isolation are retained;
there is no visual redesign or agent change.

Publication records the actual reviewer and review notes for exact digests. The
local source-import review is attributed to Codex AI, not a human reviewer or an
independent execution of all imported examples. See the
[local release verification](backend-library-release-2026-12-03.json).

## Verification

- Offline generation and integrity checks cover all concepts, graph links,
  source-preserved excerpts, HTTPS references, language gaps, shared associations
  and all 80 original definitions.
- Release solution build succeeds with no warnings or errors. Separate artifact
  output avoids overwriting DLLs held by the running local application.
- 17 targeted catalogue/publication/reading API tests pass in a newly created,
  isolated PostgreSQL database. They cover additive/repeated installation,
  unchanged IDs/text/reading state/estimates, staff-added associations, shared
  source discovery and the existing publication boundary.
- All 99 backend unit tests, four architecture tests and 68 client tests pass;
  client build and lint pass. The client build reports a chunk
  size advisory; it is not a failed build.
- The architecture checks were rerun from their normal output directory after
  their existing source-root lookup rejected the separate artifact location.
- Eight browser cases use the actual generated catalogue and source excerpts,
  with explicit account/API fixtures: EN/RU × desktop/320px × day/night. They
  cover all 18 roots, source articles, external references with missing Russian
  counterparts, pagination, branch-limited search, reload context, legacy topic
  containment and overflow.
  Representative Russian phone/library and English desktop/night article images
  were inspected. This is not a claim of visual inspection of every article.
- The final combined browser run passes **20/20**: the eight catalogue cases and
  12 existing material-reading flows across desktop and phone, including read
  marks, bookmarks, account switching, hierarchy and filters.
- Main-database verification compares persisted material definitions and owner
  state. The saved browser session returned HTTP 401; no new authenticated visual
  pass against the main database is claimed.

Task-local logs, screenshots and the validated pre-install database backup are
under `.tmp/backend-library/` and `client/test-results/backend-library/`; they are
not committed user data. Remote CI and live model/agent checks were not run.
