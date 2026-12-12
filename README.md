# Sensei++

## New Windows workstation

Use PowerShell 7.1+, Docker with Compose, .NET SDK 10.0.401 (or a compatible patch), and Node 24.21.0 with npm 11. Run from the repository root. These are **local development** steps, not a public production deployment.

1. On a fresh clone only, copy `.env.example` to `.env`. Set a private `SENSEI_POSTGRES_PASSWORD` before creating the database. Keep external providers disabled until you have their credentials. For an existing installation, preserve the original configuration and make an [encrypted backup](docs/25-backup-and-recovery.md) before upgrading.
2. Prepare a **new empty database** and the active web client:

```powershell
./scripts/Start-Local.ps1 -Service Check
dotnet dev-certs https --trust
docker compose up -d --wait postgres
dotnet tool restore
dotnet restore backend/Sensei.sln --locked-mode
dotnet build backend/src/Sensei.Host -c Release --no-restore
./scripts/Start-Local.ps1 -Service Migrate
npm --prefix client ci
```

3. Start `./scripts/Start-Local.ps1 -Service Backend` and `./scripts/Start-Local.ps1 -Service Client` in separate PowerShell windows. Open https://localhost:5173. For the optional [landing site](public/README.md), run `npm --prefix public ci` then `./scripts/Start-Local.ps1 -Service Public`. To package the Windows review agent with its UI, run `./scripts/Build-AgentClient.ps1` on Windows x64.

Git carries source and dependency locks, **not** an existing organization, course database, local agent history, secrets, model weights or encryption keys. To move existing data, use the backup/restore guide instead of initializing an empty database. Plan a separate secure transfer of required key rings and provider settings or reconfigure integrations on the new host. Machine-bound credentials may require reauthorization. Never commit credentials or private keys.

**Local web clients:** Run `./scripts/Start-Local.ps1 -Service Client` for Client 2.0, or `./scripts/Start-Local.ps1 -Service ClientOld` for the original learning client. Both use the configured frontend origin (normally https://localhost:5173) so OAuth redirects keep working. Stop the active frontend before switching; the backend can stay running. On a fresh checkout, run `npm ci` in each client folder you intend to launch. The combined code-demo launcher also accepts `-Frontend ClientOld`.

The [separate administration app](admin-client/README.md) provides Editor content/topic management and Admin user access, bans, aggregate analytics, and audit history. Start it with `./scripts/Start-Local.ps1 -Service Admin`; see [the implementation guide](docs/37-admin-application.md).

The [offline PWA implementation](docs/26-offline-learning.md) adds downloaded practice, durable device saves, goals/roadmaps, profile priorities, review scheduling and owner-scoped synchronization. Launch the built client with `./scripts/Start-Local.ps1 -Service Client -Offline`, then enable it in **Learn → Offline library**.

Sensei++ provides technical materials, practical exercises, code-understanding checks, interviews and a knowledge profile.

The [native Android client](mobile/README.md) adds browser sign-in, topic reading, practice sessions, and account-scoped device recovery. Build/install with `./scripts/Build-Mobile.ps1`; use `./scripts/Start-MobileLocal.ps1` for the local emulator profile.

This workspace contains the architecture proposal, modular .NET backend, React web client, and a separate local agent for Windows and Linux x64.

Start with the [design package](docs/README.md). The supplied [product brief](docs/inputs/product-brief.md) and [architecture direction](docs/inputs/architecture-direction.md) are preserved unchanged.

The Phase 1 learning subsystem is specified in the [learning system design](docs/09-learning-system.md),
[learner experience](docs/10-learning-experience.md), and [delivery plan](docs/11-learning-delivery-plan.md).
The AI-independent local runtime is implemented; see the [implementation and verification record](docs/13-learning-implementation.md).
The workspace now uses [local email/password authentication](docs/16-local-authentication.md).
The [curated content workflow](docs/24-curated-learning-content.md) adds digest-bound review/publication and a first English background-worker pack, initially a draft awaiting human review.
The [C# foundations-to-distributed-systems curriculum](docs/30-csharp-engineering-curriculum.md) contains 23 English draft lessons, 138 format-adapted exercises, manual labs and a separate five-step beginner roadmap, with [source research and complete review copies](docs/content/csharp-engineering/README.md). See the [Wednesday demo rehearsal](docs/32-wednesday-demo.md) for verified behavior and remaining review work.
Optional [Google/GitHub sign-in and connected profiles](docs/22-external-authentication.md) share the same account and require provider configuration.
The [original learning specification](docs/inputs/learning-system-specification.md) is preserved unchanged.

The optional [free-only AI gateway](docs/17-free-only-ai-gateway.md) has offline adapters and pilot tooling. AI configuration and live provider review are deferred; core learning does not call it.
The [durable assessment pipeline](docs/19-durable-attempt-assessments.md) supports a separate optional request after saving an attempt, with PostgreSQL recovery and attributed exploratory feedback. The shipped route policy remains unavailable while provider activation is deferred.

The [local agent](agent-spp/README.md) (including the [Linux x64 test package](agent-spp/Linux.md)) and [Windows VS Code extension](extensions/vscode/README.md) provide staged-code understanding checks, protected local answers and explicit synchronization of completed results.

The [`backend`](backend/README.md) contains the modular-monolith host and domain-aware module CRUDs. The [`client`](client/README.md) is a responsive React + TypeScript workbench for learning, practice, interviews and concept knowledge.

The [`agent-spp`](agent-spp/README.md) contains the agent's own .NET solution, CLI, portable capture core, Windows storage adapter, synchronization adapter and tests. Open `agent-spp/AgentSpp.sln` to work on it independently. The dependency-free transport contracts shared by the agent and backend live in `shared/Sensei.Client.Contracts`.

Local infrastructure is defined in [`compose.yaml`](compose.yaml). See the
[`backend` setup guide](backend/README.md#postgresql-and-migrations) for PostgreSQL startup,
explicit EF Core migration, connection, and reset commands.

The [encrypted PostgreSQL backup and recovery guide](docs/25-backup-and-recovery.md) covers portable encrypted copies, daily Windows scheduling and isolated restore verification.

## Windows developer storage (optional)

Start from the checkout root in PowerShell. Set an absolute path to a private, writable folder on the drive you want to use. To persist it for **this checkout only**:

```powershell
New-Item .local -ItemType Directory -Force | Out-Null
Set-Content .local/developer-storage.txt -Value 'D:\dev-cache\sensei' -Encoding utf8
```

Replace that example with your path. A process-level `SENSEI_DEV_STORAGE` overrides the ignored file. Clear the file and unset that override to opt out. No Windows settings, certificates, credentials or installed SDK paths change. CI and non-Windows commands ignore this setting.

`Start-Local` (including code-demo and mobile launchers), the agent/mobile build scripts, connected-practice tests and the local .NET probes apply this automatically. For direct commands, use the same scoped wrapper; bare `npm` and `dotnet` commands continue to use your shell defaults:

```powershell
./scripts/Invoke-Dev.ps1 { dotnet restore backend/Sensei.sln --locked-mode }
./scripts/Invoke-Dev.ps1 { dotnet test backend/tests/Sensei.UnitTests --no-restore }
./scripts/Invoke-Dev.ps1 { npm --prefix client test }
./scripts/Invoke-Dev.ps1 { npm --prefix client run test:ui }
```

The wrapper sets temporary folders, the npm cache, NuGet global packages, HTTP cache, scratch and plugin cache for the command and its children, then restores the caller's environment. It leaves existing caches in place. After changing storage, run a normal restore through the wrapper for each solution before using `--no-restore`: the generated `project.assets.json` files contain absolute paths. For an offline switch, first **copy** the required complete package versions into `packages` under your new folder.

Playwright keeps using its existing installation unless you provision `ms-playwright` in the new folder. Copy the installed version directories there (not `.links`) or run Playwright's install command with `PLAYWRIGHT_BROWSERS_PATH` pointed there. An explicit browser override always wins. Browser profiles and temporary files use the new temp directory. This does not move Docker storage, the Windows pagefile or caches of other projects.
