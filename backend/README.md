# Sensei++ backend

This is the first backend scaffold for the modular monolith described in `../docs`.
There are no client projects in this folder.

## Shape

`Sensei.Host` is the single deployable composition root. Each business module has four projects:

- `Domain` contains entities, value rules, and lifecycle transitions.
- `Application` contains use cases, transport-neutral contracts, and repository ports.
- `Infrastructure` supplies EF Core repositories and module-owned PostgreSQL mappings.
- `Api` owns the module's `/api/v1` HTTP endpoints.

The dependency direction is:

```text
Host -> Api -> Application -> Domain
  |                  ^
  +-> Infrastructure+
```

The initial modules are:

- Identity and privacy (`UserAccount`)
- Learning and content (`Concept`)
- Evidence and profile (`EvidenceObservation`)

## PostgreSQL and migrations

Copy `.env.example` to an ignored `.env` only when you need to override the safe local
defaults, then start PostgreSQL 18:

```powershell
docker compose up -d
docker compose ps
```

Restore the repository-pinned EF tool and apply migrations explicitly. The host never applies
migrations automatically, so production startup cannot silently alter a database:

```powershell
dotnet tool restore
$env:ConnectionStrings__Sensei = 'Host=localhost;Port=5432;Database=sensei;Username=sensei;Password=sensei_local_dev'
dotnet tool run dotnet-ef database update --project backend/src/Sensei.Host --startup-project backend/src/Sensei.Host
```

Useful local database commands:

```powershell
docker compose exec postgres psql -U sensei -d sensei
docker compose logs -f postgres
docker compose down
docker compose down -v # destructive: removes the local database volume
```

PostgreSQL uses one database with module schemas: `identity`, `learning`,
`evidence`, and `interviews`. In Development only, the host creates the
configured default owner if it is missing. Other environments receive no demo data.

## Build and run

The backend and its tests target .NET 10. `global.json` pins SDK 10.0.401
(with patch roll-forward); CI reads the same file. Central package management pins
ASP.NET Core and EF Core 10.0.12 with the Npgsql EF provider 10.0.3.
The repository tool manifest pins `dotnet-ef` 10.0.12.

```powershell
dotnet restore backend/Sensei.sln --locked-mode -m:1
dotnet build backend/Sensei.sln --no-restore -m:1
dotnet run --project backend/src/Sensei.Host
```

The single-node restore/build switch works around a parallel MSBuild issue observed with the
installed SDK on this machine; it does not change the application architecture.

The API exposes `/health` plus these initial CRUD roots:

- `/api/v1/identity/users`
- `/api/v1/learning/concepts`
- `/api/v1/evidence/observations`

Module endpoints require a signed-in account using the HttpOnly `sensei.session` cookie.
Ownership comes from the authenticated principal; `X-Owner-Id` cannot select an account.
Fetch `/api/v1/auth/csrf` and send its token as `X-CSRF-Token` on every API mutation.
Local registration, sign-in, and existing-profile recovery are documented in
[local authentication](../docs/16-local-authentication.md). Apply the additive
`LocalAuthentication` migration before running this version; existing data is preserved.
Optional Google/GitHub sign-in additionally requires the `ExternalSignInProfiles` migration and
[provider configuration](../docs/22-external-authentication.md). Providers default to disabled;
their tokens are transient and connected GitHub metadata does not establish work evidence.

For local OAuth development, edit the ignored root `.env` using `.env.example` as a template
and run `pwsh -File scripts/Start-Local.ps1 -Service Backend` from the repository root.
The launcher loads the root file, selects Development and derives the PostgreSQL connection
from `SENSEI_POSTGRES_*` unless an explicit `ConnectionStrings__Sensei` is set.
Direct `dotnet run` does not read `.env`.

Updates require a strong `If-Match` header using the resource's ETag. Resources also expose
an opaque `versionToken`. Missing preconditions return `428`, malformed tokens `400`, and
stale versions `412 Precondition Failed`; `409` remains for domain/resource conflicts.
Lists use `{ items, nextCursor }`, and errors use Problem Details with `code` and `traceId`.
Numeric `expectedVersion` values remain internal application/domain details, not request-body fields.
Delete operations
preserve the documented lifecycles: concepts are deactivated, learning records are
archived, and evidence observations are withdrawn.

`/health` includes PostgreSQL readiness. The root endpoint reports `postgresql` as the active
persistence provider.

The planned learning expansion is documented in [the learning system contract](../docs/09-learning-system.md).
Sessions, exercises and scored knowledge projections described there are not implemented by that documentation change.

## Profile reads and measurements

`GET /api/v1/profile` returns the full profile by default. The web client requests
`?view=header` for the account alone and `?view=dashboard` for the account, assessed
topic count, code check count and recent activity. All three reads use the same
authenticated owner and return `Cache-Control: no-store`.

`PracticeEvidenceTimeline` adds an index on `learning.practice_evidence (owner_id, received_at, id)`.
Rolling it back removes only that index.

Run the opt-in profile benchmark from the repository root against a fresh disposable
PostgreSQL database. The fixture inserts one account, 500 concepts and 2,000 runs
with evidence. Leave `SENSEI_TEST_POSTGRES` unset to use Testcontainers, or point it
at an empty test database. Reusing the database changes the number of visible topics.

```powershell
$env:SENSEI_MEASURE_PROFILE = '1'
try {
    dotnet test backend/tests/Sensei.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~Measure_profile_reads' --logger 'console;verbosity=detailed'
} finally {
    Remove-Item Env:SENSEI_MEASURE_PROFILE
}
```

Compare the median of runs 1–5 for each view. Run 0 includes warm-up. The test
uses an in-process HTTP client. Allocations cover the test process, including
background activity, and response sizes are uncompressed bytes.

## Retired journals

Apply `RetireWorkJournals` to remove the obsolete journal tables and records. This deletion cannot be rolled back; older migrations remain unchanged so existing installations can upgrade. Learning, code checks, concept knowledge, identity and interviews are preserved. Retired API routes are not registered.
