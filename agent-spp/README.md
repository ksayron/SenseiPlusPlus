# Sensei++ local agent

[Repository matching (#59)](../docs/b2b/repository-matching.md) covers Work remote diagnostics, explicit project/repository selection and source/access boundaries.

For **Linux x64**, see the [interactive Linux package and storage guide](Linux.md). Build from the root with `bash scripts/Build-LinuxAgent.sh`.

The [local React client](../docs/47-local-agent-react-client.md) is the Windows browser UI over this same agent. Build it with `./scripts/Build-AgentClient.ps1`, then run `.local/agent-ui/win-x64/sensei-agent.exe ui --repository PATH`. The terminal hosts the app until Ctrl+C; saved quizzes use the existing DPAPI store.


Issue #63 adds a separate `work-auth` login and `work-model preview/run/status`
synthetic connectivity probe with repository-authorized, RAM-only company keys.
See [company model access](../docs/b2b/model-connection.md) for commands, destination
confirmation, recovery and the remaining provider/VPN acceptance. The React UI now defaults to Work and matches local remotes to authorized company repositories for code-understanding checks. Full findings and final Work cards remain separate.

Issue #60 also provides an explicit offline [project review-rules demo](../docs/b2b/review-rules.md):
`review-rules-demo --repository PATH --rules EXPORTED_JSON [--context RELATIVE_PATH]`
and `review-rules-demo-provide --pass ID --request ID --file UTF8_TEXT_FILE`.
It saves protected snapshots and context requests without calling a model or
sending code. Exported configuration is not authenticated Work authorization;
full Work review remains a separate integration.

Windows and Linux x64 CLI for staged-code understanding checks, protected local answers and manual result synchronization. This is a separate solution from the backend; collection works with the backend stopped.

Open `AgentSpp.sln` in your IDE. From the repository root:

```powershell
dotnet restore agent-spp/AgentSpp.sln --locked-mode
dotnet build agent-spp/AgentSpp.sln -c Release --no-restore
dotnet test agent-spp/AgentSpp.sln -c Release --no-build
dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -c Release --no-build -- help
```

| Project | Responsibility |
| --- | --- |
| `src/Sensei.LocalAgent.Cli` | Commands, inspection and explicit confirmation |
| `src/Sensei.LocalAgent.Core` | Portable Git collection, manifests, notes and local workflow |
| `src/Sensei.LocalAgent.Windows` | Windows DPAPI storage protection |
| `src/Sensei.LocalAgent.Sync` | OpenIddict browser login, protected queue and manual synchronization |
| `tests/Sensei.LocalAgent.Tests` | Capture, storage, CLI and queue verification |

The dependency-free transport contracts live in `../shared/Sensei.Client.Contracts` and are shared with the backend. The agent does not reference backend projects, database libraries or AI components. Backend synchronization and native end-to-end tests live in `../backend/tests/Sensei.Api.IntegrationTests`.

The pinned SDK is in `global.json`; package versions and build policy are owned by this solution. Git must be on PATH. Windows uses DPAPI; Linux testing requires explicit private storage initialization. No repositories are registered automatically, and watching never submits contributions.

See [the code-understanding demo](../docs/33-code-understanding-demo.md) for authentication, review and synchronization.

Issues #70/#71 add `work-knowledge connect`, `poll`, `assess`, `refresh` and `submit` for the same review agent's separate private knowledge output. The [account-linking and portable assessment ADR](../docs/b2b/personal-work-knowledge.md) documents browser consent, required graded evidence, protected local storage and exact Personal confirmation. This is a real assessment/transfer contract; the complete Work exercise and lead-report workflow remains a separate integration.

The [Windows VS Code adapter](../docs/28-vscode-work-capture.md) invokes the same core through `bridge`, a versioned local JSON-lines protocol. It provides in-editor code checks, protected answers and explicit result synchronization. See [`extensions/vscode`](../extensions/vscode/README.md) for VSIX build and installation.
