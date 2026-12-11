# Sensei++ local agent SPA

Separate React entry point served by the .NET agent. See [architecture, startup and verification](../docs/47-local-agent-react-client.md).

```powershell
# From the repository root
./scripts/Build-AgentClient.ps1
./.local/agent-ui/win-x64/sensei-agent.exe ui --repository 'D:\your\repository'
```

For frontend development, run `npm ci --ignore-scripts`, `npm run build`, `npm run lint` and `npm test` in this directory. `npm run dev` is used by the intercepted-API browser suite; the runnable product is the built SPA served by the local agent. UI assets are copied into the agent output on build/publish.

`@sensei/quiz-ui` is installed from `../shared/quiz-ui`. Both clients use that source package. After changing it, reinstall the local package in each consuming client before checking the builds; release packaging runs `npm ci` to copy the current source.

## Local interface versions

Build the current interface with `npm run build` in `agent-client`. From the repository root, run `sensei-agent ui --assets ./agent-client/dist --repository <path>`. The normal CLI package still picks up `agent-client/dist` when it is built. To use the previous interface instead, pass `--assets ./agent-client-old/dist` to that same CLI. If the old build is missing, run `npm ci` and `npm run build` in `agent-client-old`. Both versions use the existing loopback host, authentication, local state, review engine and consent prompts. The stage navigation only moves keyboard focus: it does not run a review or submit anything.
