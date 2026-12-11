# Sensei++ local agent SPA

Separate React entry point served by the .NET agent. See [architecture, startup and verification](../docs/47-local-agent-react-client.md).

```powershell
# From the repository root
./scripts/Build-AgentClient.ps1
./.local/agent-ui/win-x64/sensei-agent.exe ui --repository 'D:\your\repository'
```

For frontend development, run `npm ci --ignore-scripts`, `npm run build`, `npm run lint` and `npm test` in this directory. `npm run dev` is used by the intercepted-API browser suite; the runnable product is the built SPA served by the local agent. UI assets are copied into the agent output on build/publish.

`@sensei/quiz-ui` is installed from `../shared/quiz-ui`. Both clients use that source package. After changing it, reinstall the local package in each consuming client before checking the builds; release packaging runs `npm ci` to copy the current source.
