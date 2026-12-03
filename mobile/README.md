# Sensei++ for Android

A native .NET MAUI learning client. Browse topics, read materials, practice with the six existing exercise types, and resume saved sessions. The app uses the same account, content versions, operation receipts, and learning rules as the web application.

## Prerequisites

- .NET SDK **10.0.401** and `dotnet workload install maui-android --skip-manifest-update`.
- JDK **21**, Android SDK Platform **36**, Build Tools **36.0.0**, and platform tools. Set `JAVA_HOME`; the build script also accepts `-JavaSdk` and `-AndroidSdk`.
- An Android 7/API 24 or newer device/emulator. Use `android-x64` for an x86_64 emulator and `android-arm64` for a typical phone.
- The existing PostgreSQL/backend and React client prerequisites described in the root README. Migrations are additive; do not reset a working database.

The native solution is independent of `backend` and `agent-spp`. Open `Sensei.Mobile.sln`; the Core library and its tests run without Android workloads.

## Local development

From the repository root, use separate PowerShell 7 terminals:

```powershell
./scripts/Start-MobileLocal.ps1 -Service Migrate
./scripts/Start-MobileLocal.ps1 -Service Backend
./scripts/Start-MobileLocal.ps1 -Service Client
```

These commands use the existing `.env` database configuration and an explicit Development loopback profile: browser/issuer/API origin `http://localhost:5173/`, with Vite proxying to `http://localhost:5062`. The profile overrides HTTPS origin settings only within its process. It does not rewrite `.env` or alter the normal web launcher defaults. External provider callbacks require a provider registration compatible with the chosen origin; local password login is sufficient for the Android demo.

Build and install on a running emulator:

```powershell
./scripts/Build-Mobile.ps1 -Runtime android-x64 -Install -Device emulator-5554
```

On this workstation the script can also discover the task-local JDK under `.tmp/temurin21` and isolated API 36 SDK under `.tmp/mobile-android-sdk` when the corresponding defaults are unavailable; fresh clones should install the listed prerequisites or pass explicit paths.

The installer checks Android boot/package-service readiness and creates `adb reverse tcp:5173 tcp:5173`. Both the app and its browser can then use the same localhost issuer. Start the web client before signing in. Create a local account in the browser if needed, then select **Account → Sign in with Sensei++** and approve the Android connection. Browser cookies stay in the browser; the app receives scoped tokens.

For a USB phone, select its ADB serial and `android-arm64`. USB forwarding is a local development route, not WAN hosting. A deployed release needs an HTTPS origin reachable from the device:

```powershell
./scripts/Build-Mobile.ps1 -Configuration Release -Runtime android-arm64 -ServerOrigin https://your-sensei-host.example/
```

Release rejects HTTP at build and runtime. Debug permits cleartext only to localhost/127.0.0.1. Certificate validation is never disabled. APKs are copied into ignored `mobile/artifacts`; development signing is not store publication or a production signing policy.

## Structure and interfaces

- `src/Sensei.Mobile`: native XAML pages, Coastal resources, Android callbacks, protected credential storage, and MAUI lifecycle adapters.
- `src/Sensei.Mobile.Core`: generated DTOs, typed transport, MVVM state, refresh coordination, and a SQLite recovery journal. It references no backend assemblies.
- `tests/Sensei.Mobile.Tests`: restart, account-isolation, uncertain-response replay, refresh rotation, and conflict-retention checks.

Regenerate the consumed DTO subset after API changes:

```powershell
python mobile/tools/generate-contracts.py
python mobile/tools/generate-contracts.py --check
dotnet test mobile/tests/Sensei.Mobile.Tests
```

Runtime-specific `packages.android-*.lock.json` files keep phone/emulator restores separate from the platform-independent test lockfile.

The deterministic generator follows referenced OpenAPI schemas and fingerprints only the consumed subset. The API remains authoritative; the app does not recalculate evidence or learning scores.

## Sign-in and permissions

The public client is `sensei-mobile-android`, audience `sensei-mobile`, with callback `com.senseiplusplus.mobile:/oauth/callback`. OpenIddict enforces authorization code + S256 PKCE, registered redirects, state/nonce validation, five-minute access tokens and rotating refresh credentials. Android credentials use MAUI SecureStorage; Android backups are disabled. Closing the app during browser sign-in requires starting that sign-in again.

`account:read`, `learning:read`, and `learning:practice` apply only to explicitly opted-in operation names. Cookie requests retain antiforgery protection. The mobile connection cannot author content, use agent import permissions, administer accounts, invoke AI or access the PWA synchronization routes. Owner identity comes from the validated token; `X-Expected-Owner` is only an account precondition. The additive `MobileClientGrants` migration preserves existing accounts and CLI grants.

Revoke Android connections from the web **Connections** page or sign out in the app. If revocation cannot reach the server, the app offers local sign-out and explains that remote revocation remains pending.

## Recovery behavior

Drafts are saved to SQLite as they change. A mutation and its operation ID are journaled before network submission. A response lost after server commit can be retried with the exact original payload and `If-Match`; the server's existing operation receipt prevents duplicate attempts. Only a confirmed response marks the matching draft server-saved; a newer device edit is retained.

An uncertain request blocks further mutations for the same session until retried. Rejected/conflicting requests require **Reload server version and keep draft**, followed by review and an explicit new action. Reauthentication preserves the original owner's drafts. Signing out retains local work under its owner and clears private views; it never sends another owner's journal under a new login.

This is connected learning with local recovery. Downloaded libraries, airplane-mode practice, the offline sync engine, Windows/iOS builds, reflection/experience workflows, AI activation and store publication are outside this increment. The curated background-worker pack remains Draft.

See [the implementation and verification record](../docs/27-native-android-client.md) for measured results, screenshots and platform limits.

## Acceptance walkthrough

1. Install, sign in through the browser, decline/cancel once, then approve. Verify topic loading and refresh after token expiry.
2. Explore a topic and reading material, then start a 3/5/10-item session. Verify available-family shortages are shown.
3. Exercise flashcard reveal/self-review, prediction, multiple-choice, ordering, matching and bug spotting. Verify authored hints/references and objective feedback remain distinct.
4. Enter a note, force-stop/reopen, and resume the session. Verify device draft recovery, pause/resume and completion summary.
5. Disconnect while saving; reconnect and retry. Confirm exactly one server result. Change the session in the web app; verify the mobile conflict retains the local answer.
6. Sign out with unsent work, sign in as another account, and verify isolation. Revoke the Android connection in the web app; verify the app requires sign-in.
7. Inspect Coastal/Coastal Night, landscape, large system text, keyboard scrolling and Android Back navigation. Emulator checks and physical-device checks must be reported separately.

## Dependencies and attribution

MAUI 10.0.130 and OpenIddict 7.7.1 are pinned. Explicit AndroidX references align MAUI's older transitive KTX/lifecycle packages with OpenIddict's browser dependency; dependency warnings are not suppressed. Font files retain their SIL Open Font License notices. The host adapters follow the [OpenIddict MAUI engineering sample](https://github.com/openiddict/openiddict-core/tree/dev/sandbox/OpenIddict.Sandbox.Maui.Client) and [Android integration documentation](https://documentation.openiddict.com/integrations/operating-systems) (Apache-2.0). MAUI's lifecycle is independent of backend .NET support; plan an upgrade before MAUI 10 support ends in May 2027.
