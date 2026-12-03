# Sensei++

The [separate administration app](admin-client/README.md) provides Editor content/topic management and Admin user access, bans, aggregate analytics, and audit history. Start it with `./scripts/Start-Local.ps1 -Service Admin`; see [the implementation guide](docs/37-admin-application.md).

The [offline PWA implementation](docs/26-offline-learning.md) adds downloaded practice, durable device saves, goals/roadmaps, profile priorities, review scheduling and owner-scoped synchronization. Launch the built client with `./scripts/Start-Local.ps1 -Service Client -Offline`, then enable it in **Learn → Offline library**.

Sensei++ helps developers turn learning and engineering work into retained understanding, visible growth, and credible accounts of their experience.

The [native Android client](mobile/README.md) adds browser sign-in, topic reading, practice sessions, and account-scoped device recovery. Build/install with `./scripts/Build-Mobile.ps1`; use `./scripts/Start-MobileLocal.ps1` for the local emulator profile.

This workspace contains the architecture proposal, modular .NET backend, React web client, and a separate Windows local agent.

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

The [local evidence agent](docs/20-local-evidence-agent.md) provides an opt-in Windows CLI watcher, protected evidence inbox, contribution notes and reviewed sanitized draft export. Collection runs without the backend. [Authenticated import](docs/21-authenticated-evidence-import.md) adds browser consent, an encrypted submission queue and manual sync into an unassessed Experience draft. The [Windows VS Code extension](docs/28-vscode-work-capture.md) adds automatic selected work capture and in-editor review over that shared agent.

The [`backend`](backend/README.md) contains the modular-monolith host and domain-aware module CRUDs. The [`client`](client/README.md) is a responsive React + TypeScript workbench for learning, reflection, evidence, and revisioned experience.

The [`agent-spp`](agent-spp/README.md) contains the agent's own .NET solution, CLI, portable capture core, Windows storage adapter, synchronization adapter and tests. Open `agent-spp/AgentSpp.sln` to work on it independently. The dependency-free transport contracts shared by the agent and backend live in `shared/Sensei.Client.Contracts`.

Local infrastructure is defined in [`compose.yaml`](compose.yaml). See the
[`backend` setup guide](backend/README.md#postgresql-and-migrations) for PostgreSQL startup,
explicit EF Core migration, connection, and reset commands.

The [encrypted PostgreSQL backup and recovery guide](docs/25-backup-and-recovery.md) covers portable encrypted copies, daily Windows scheduling and isolated restore verification.
