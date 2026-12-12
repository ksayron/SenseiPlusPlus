# Sensei++ local agent: Linux x64 test package

This is an interactive, **same-machine** agent, not a web service. Use a dedicated non-root desktop user and a trusted local filesystem. Use a different OS account for the backend when possible. The agent runs against a Git checkout on that machine, not a database or a remote GitLab URL.

## Requirements

- Linux x86-64 with glibc providing `statx` (kernel 4.11+, glibc 2.28+), Bash, Git, tar, and the .NET **ASP.NET Core Runtime 10** or SDK 10. Check `dotnet --list-runtimes`: both Microsoft.NETCore.App 10 and Microsoft.AspNetCore.App 10 must be present. The archive is framework-dependent. No Node.js, Windows runtime or GPU is needed to run it.
- A local graphical browser and `xdg-open` for interactive sign-in. Trust the backend/web app TLS certificate in the browser and OS; use the configured web issuer, not the agent's temporary URL. No public port, reverse proxy or remote browser is needed. A headless SSH session alone is not a full OAuth demo.
- To rebuild **from source** instead of using a release archive: from the repository root run `bash scripts/Build-LinuxAgent.sh` with the SDK specified in `agent-spp/global.json`, Node 24 and npm 11. Output: `.local/agent-ui/sensei-agent-linux-x64.tar.gz`. The CLI uses the existing portable NuGet locks; the Windows self-contained locks are unchanged.

## Test from the archive

Extract into an empty private folder. Replace the final path with the Git repository you want to inspect.

```bash
tar -xzf sensei-agent-linux-x64.tar.gz
cd linux-x64
bash test.sh "$PWD"                # optional; needs curl, uses a disposable home and Git repo
./sensei-agent linux-init          # once, never overwrites an existing key or history
./sensei-agent work-auth status
./sensei-agent ui --repository /absolute/path/to/repository --account Work --no-browser
```

Open the **complete one-time link** printed in your private terminal within two minutes, not just the base address. Don't share the fragment or terminal logs. Omit `--no-browser` to launch the system browser. Stop with Ctrl+C. The UI listens only on 127.0.0.1 and chooses its own port. To connect, use the browser UI or `./sensei-agent work-auth login --server https://localhost:5173/` if that is your actual local Sensei issuer. Personal sessions use `auth` and `--account Personal`. The backend and web client launch separately. The offline smoke does not log in, invoke a model or send reports.

## Local storage

Linux initialization creates a random 32-byte key at `~/.config/sensei-agent/storage.key` (0600) and private state in `~/.local/share/sensei-agent` (0700). Both leaf directories must be owned by the user with mode 0700; ancestors must be root- or user-owned, not writable by others, and not symlinks. Use normal home directories outside Git. Use the same absolute `--state-dir` for initialization and later launches if overriding the default. One initialized state directory per key. Don't put either path in a repository or a shared volume.

Records are authenticated with AES-256-GCM and fresh nonces. The key is a private OS-permission-protected file, **not** a hardware keystore: root, processes running as you, or anyone who copies both key and state can read the records. Use encrypted storage for disk-theft protection. Missing, mismatched or unsafe keys fail closed; don't generate a replacement for an existing history. Windows uses its existing DPAPI store. Moving keys, history and sessions between systems is not supported. Reconnect on the new host; don't copy another machine's account files.
