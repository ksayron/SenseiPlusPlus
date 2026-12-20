# Sensei++ architecture and implementation design

[Academic demo walkthrough](54-academic-demo.md) covers the current web app, local agent and Admin editor.

[Local repository matching](b2b/repository-matching.md) documents #59's explicit Work repository selection, remote normalization, workspace boundaries and access checks.

The [Windows local React agent client](47-local-agent-react-client.md) records the accepted #61/#62 architecture, startup, shared Practice UI, protected source snapshots and verification boundaries.

Current scope: [PRODUCT.md](../PRODUCT.md). Reflect and Experience have been removed, including their backend storage. The numbered design records and original inputs preserve earlier requirements; they are not a list of active features.

The [account and organization model](b2b/organizations-and-accounts.md) records Personal/Work separation, direct project roles, repository access constraints and the implementation boundaries for #54/#36.

The [separate administration application](37-admin-application.md) covers Editor/Admin access, authored content revisions, withdrawal and download retention, user restrictions, aggregate analytics, setup, and verification.

The [demo developer profile](38-demo-developer-profile.md) prepares an isolated local account with three months of synthetic code-check history and explains how a new VS Code quiz changes its server-side knowledge estimates.

The [developer profile implementation](39-developer-profile.md) covers `/profile`, topic estimates and source counts, owner-scoped snapshots, journal totals, refresh behavior, and verification boundaries.

**Initial research: 17 September 2026. Learning decisions updated: 24 September 2026. Status: implemented foundations plus planned learning and expansion work.**

Build an individual-first responsive web application around a C#/.NET modular monolith and PostgreSQL. **Core learning is AI-independent. The application and database run locally with no mandatory service spending before hosting.** An optional configurable AI layer may later use approved free external routes; no provider is required to run the first learning milestone. Learning, reflection and approved experience contribute different kinds of evidence to one personal profile. Neither a model verdict nor session completion constitutes acknowledgement or achievement approval.

Preserve **user input, deterministic results, self-review, optional model assessment, and explicit approval as separate records**. Phase 1 displays inspectable evidence and uses only a basic internal estimate. Phase 2 adds per-concept/dimension estimates; no universal technology mastery percentage is planned.

## Start with the current learning system

Phase 1 is specified in [system architecture](09-learning-system.md), [learner experience](10-learning-experience.md), and [delivery/verification](11-learning-delivery-plan.md). These documents govern learning scope where older proposals differ. The [implementation record](13-learning-implementation.md) documents the delivered local runtime and its verification; earlier pending statements in the design documents describe their original baseline.

The current repository has a modular backend, PostgreSQL persistence, concept/evidence/work/experience lifecycles, a responsive React workbench, six exercise formats, durable learning sessions, goals, shared roadmaps and qualified evidence projections. Existing HTTP resources use ETags, `versionToken`, `If-Match`, cursor envelopes and Problem Details; older numeric-version transport descriptions have been superseded.

## Read the package

The [C# foundations-to-distributed-systems curriculum](30-csharp-engineering-curriculum.md) contains 23 English lessons, 138 exercises, a five-step beginner demo roadmap and a [complete content/review index](content/csharp-engineering/README.md). The [26 November release record](content/csharp-engineering/publication-2026-11-26.md) records the owner's delegated AI review and local publication of the current revisions.

The [code-understanding demo](33-code-understanding-demo.md) covers installed VS Code → staged feature → OpenRouter quiz → combined knowledge → recommended practice, including the live rehearsal results and current limits.

The [issue-to-PR demonstration script](34-issue-to-understanding-demo.md) follows the Cinema backend task from a GitHub issue through agent implementation, personal understanding checks, corrections and a reviewed PR handoff. Hobo Adventure is the separate personal rehearsal project.

The [mobile reading refinement](31-mobile-learning-reading.md) records the compact navigation and focused lesson/session headings used for the demo.

The [Wednesday demo rehearsal](32-wednesday-demo.md) gives the current local checks, an eight-minute demonstration sequence and the remaining acceptance work.

The [offline PWA implementation and verification record](26-offline-learning.md) documents downloaded learning, local persistence, review/profile additions and synchronization delivered on 10 November 2026. Earlier Phase 1 exclusions describe the original baseline; physical-phone offline acceptance is still open.

For local encrypted copies and tested recovery, see [PostgreSQL backup and recovery](25-backup-and-recovery.md).

| Document | Decisions and deliverables |
| --- | --- |
| [Architecture and alternatives](01-architecture.md) | Components, module boundaries, stack versions, persistence, events, deployment, licensing |
| [Domain and lifecycles](02-domain-and-lifecycles.md) | Entities, evidence, provenance, approval invariants, context fingerprints, durable jobs |
| [AI and learning](03-ai-and-learning.md) | Curated content, assessment pipeline, providers, correction, scheduling and evaluation |
| [User flows and integrations](04-flows-and-integrations.md) | Complete learning/work/presentation paths, client/server contracts, planned local tooling |
| [Security and privacy](05-security-and-privacy.md) | Trust boundaries, external disclosures, isolation, retention, deletion, export, organizations |
| [Costs and operations](06-costs-and-operations.md) | Verified price inputs, calculated scenarios, cost sensitivity, backup/recovery and monitoring |
| [Roadmap and open decisions](07-roadmap.md) | Dependency-based milestones, completion criteria, spikes, scope cuts and requirement mapping |
| [Offline clients and expansion](08-offline-clients-and-expansion.md) | Required disconnected learning, native client options, synchronization, CLI/enterprise expansion and backend evolution |
| [Learning system](09-learning-system.md) | Agreed phases, technology-independent model, module ownership, evidence/cooldown policy, transaction and API contracts |
| [Learning experience](10-learning-experience.md) | Topic workspace, all six exercise interactions, fixed-count sessions, feedback, roadmap navigation and recovery |
| [Learning delivery plan](11-learning-delivery-plan.md) | Ordered implementation increments, fixture requirements, acceptance matrices and verification evidence |
| [Learning implementation record](13-learning-implementation.md) | Delivered Phase 1 behavior, setup, verification and remaining boundaries |
| [Toolchain upgrade](15-toolchain-upgrade.md) | .NET 10 / Node 24 pins, compatibility work, branch protection and current validation |
| [Local authentication](16-local-authentication.md) | Local registration/sign-in, cookie and antiforgery contract, owner isolation and existing-profile recovery |
| [Free-only AI gateway](17-free-only-ai-gateway.md) | Provider-neutral adapters, fail-closed guards, offline pilot tooling and deferred live configuration/review |
| [Durable optional assessment](19-durable-attempt-assessments.md) | Separate assessment of saved attempts, leased PostgreSQL jobs, fenced recovery, exploratory revisions and deferred provider activation |
| [Local evidence agent](20-local-evidence-agent.md) | Opt-in Windows Git watcher, protected local inbox, source retention and reviewed sanitized draft export |
| [Authenticated evidence import](21-authenticated-evidence-import.md) | Browser PKCE consent, scoped CLI credentials, encrypted manual delivery and immutable import receipts |
| [VS Code work capture](28-vscode-work-capture.md) | Opt-in selected Git capture, protected notes, sanitized review and historical work capture in Windows VS Code; superseded by the extension README |
| [Google/GitHub sign-in](22-external-authentication.md) | Optional provider authentication, explicit linking, connected profiles, HTTPS setup and passwordless confirmation |
| [UI design documentation](ui/README.md) | Selected Coastal/cobalt SPA guidelines, visual identity, component handoff, and working demo reference |
| [Original learning specification](inputs/learning-system-specification.md) | Unchanged user-supplied input; the discussion refinements are recorded in the learning system decision table |

## Scope and assumptions

The [curated content and first-pack workflow](24-curated-learning-content.md) records issue #8's versioned references/rubrics, draft/review/publication gate and the complete human review artifact.

The initial proposal was written for an empty directory on 17 September. Source now exists; use the current code and the learning baseline inventory rather than treating that historical observation as current. The original [product brief](inputs/product-brief.md), [architecture direction](inputs/architecture-direction.md), and new learning input remain preserved sources. The core direction remains one backend/database, optional organizations, shared evidence, and future tools that can keep proprietary source away from the backend.

| Working assumption | Consequence | When to revisit |
| --- | --- | --- |
| Confirmed: creator reports proficiency from about a year on a large ASP.NET Core microservices/RabbitMQ/PostgreSQL project | Use professional module boundaries, transactions, observability and reliable messaging where justified; do not restrict the architecture on assumed lack of experience | Revisit topology when independent deployment/consumer requirements emerge |
| Confirmed: local deployment and no paid dependency | Core learning needs no model; optional later inference has strict free-only routing and server-side secrets | Hosting and any paid inference are separate future decisions |
| Initially use synthetic/public examples | No employer integration or private repository access assumed | Before real work material is accepted |
| Confirmed: web first; useful offline learning and native/tooling expansion remain planned | Phase 1 pins content/fact identities; working offline packs/storage/sync arrive in Phase 4; Android then Windows remain later platform priorities | Native feasibility and later milestone details |
| Confirmed: experienced developers and subject-independent engine | Topic workspace and 3/5/10-item practice; C# fundamentals are test data only | Production content supply is a separate concern |
| Confirmed: English prototype, Russian and possibly other languages later | Externalize UI messages now; version content translations and evaluate new answer languages later | Before enabling each additional language |
| Low/moderate traffic means 10/100 monthly active users for budgeting | Small hosted deployment; these are scenarios, not forecasts | After measuring a real vertical slice |
| Confirmed: a few months to first minimal version, then additional months of development | Two delivery windows: protected complete core and planned expansion; pull expansion forward if demonstrated throughput permits | Exact dates, weekly availability, rubric and future hosting budget/region remain open |

For the first learning milestone, the critical checks are exercise interaction, durable submissions, trustworthy evidence, retries and owner isolation. Provider quality/privacy/quota is a later optional-AI spike and cannot block deterministic learning. No GPU or local inference is required. Test fixtures must never be represented as live assessments of real answers.

## Learning phases and broader product boundary

Learning phases are: **1 foundation; 2 adaptation; 3 intensive/exam; 4 offline; 5 integrations; 6 optional AI**. Phase 1 includes a topic workspace, six exercise types, immediate feedback, goals, mixed/scoped practice, evidence summaries and one test roadmap. Scheduled review, decay and dimensions wait for Phase 2. Deferred exam feedback waits for Phase 3.

The current product includes learning, practice, code-understanding checks, interviews and a knowledge profile. Reflect and Experience are retired; historical plans below do not authorize or describe active journal workflows. Privacy/recovery and future organization work remain separate scopes. Their historical milestones are in [the broader roadmap](07-roadmap.md). They are not additional prerequisites for the first learning release. Automatic publication and compulsory comprehension gates remain outside the approved behavior.

The immediate learning loop is **topic → optional material → fixed-count session → saved answer → deterministic feedback or labeled self-review → evidence/history → shared roadmap coverage**. Later schedules, integrations and clients reuse those facts. Content sourcing and production authoring are separate work; the runtime consumes versioned declarative content.

## Evidence and limits

Links next to factual claims point to official technical/provider documentation or primary research. Prices and version support were retrieved on the research date; they can change. Numeric workloads, token envelopes, operational targets and scheduling intervals are design estimates, not measured results. No model evaluation, dependency installation, model download, paid call, integration installation or deployment was performed during this phase. Proposed spikes explicitly identify what still needs verification. The user's follow-up budget and language instructions override provisional assumptions in the original brief.

The native Android client setup, permissions, recovery model, and demonstration path are documented in [mobile/README.md](../mobile/README.md).

See [native Android implementation and verification](27-native-android-client.md) for acceptance evidence.

The web interface supports selectable English and Russian; see
[interface languages](35-interface-languages.md) for behavior, translation boundaries and checks.

Mock interviews: [local setup, architecture, privacy and validation](36-mock-interviews.md).

- [Материалы и знания по концептам](40-materials-and-concepts.md) — отдельные состояния чтения, страницы концептов, миграция и проверка.
