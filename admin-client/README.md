# Sensei++ administration

Company request review, company/initial-manager creation and Admin domain verification are available under **Companies** for platform Admins. See [company onboarding and the real local click-through](../docs/b2b/company-onboarding.md). Organization managers use the main application's Work interface and do not receive platform staff authority.

Separate React/TypeScript application for Editors and Admins. It shares the existing backend, account cookies, CSRF transport, and Sky interface primitives with the learner app. It has its own entry point, routes, development server, and production bundle; it does not register the learner service worker.

Use the repository's Node 24 / npm 11.19 versions. Install both applications because the admin build imports shared interface primitives from `client/src`:

```powershell
npm --prefix client ci
npm --prefix admin-client ci
dotnet build backend/Sensei.sln --configuration Release
./scripts/Start-Local.ps1 -Service Migrate
./scripts/Start-Local.ps1 -Service Backend
# In another terminal:
./scripts/Start-Local.ps1 -Service Admin
```

With the default local HTTPS configuration, open **https://localhost:5175**. The launcher uses the same local development certificate and backend as the learner application. `npm run dev` without the launcher uses HTTP port 5175 and proxies to `http://localhost:5062`; set `SENSEI_API_PROXY_TARGET` for a different backend.

Provision a dedicated administrator through the trusted backend command (after migration):

```powershell
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @(
  '--admin-create=admin@sensei.local',
  "--admin-credentials=$PWD/.local/admin-credentials.txt"
)
```

The command refuses existing accounts or credential files, generates a random password, and saves it only to the explicit file. The repository ignores `.local/admin-credentials.txt`. For an existing account, use `--admin-bootstrap=existing@example.com`; neither command is an HTTP endpoint. The initial local account for this implementation has already been provisioned; use the saved file instead of rerunning creation.

Validation:

```powershell
npm --prefix admin-client run lint
npm --prefix admin-client test
npm --prefix admin-client run build
npm --prefix admin-client run test:e2e
```

Browser fixtures exercise real UI interactions with synthetic API responses on desktop, tablet, and mobile. PostgreSQL integration tests cover the real authorization and transactional behavior. See [the administration guide](../docs/37-admin-application.md).

For deployment, serve `admin-client/dist` at a separate web application URL with SPA history fallback. Proxy `/api` and `/health` to the shared backend over HTTPS. Keep authentication on a compatible same-site origin, or configure a common backend origin with explicit credentialed CORS; a separate frontend URL does not grant access by itself. Never expose provisioning commands or the credentials file through the web server. `SENSEI_ADMIN_BASE_PATH` sets a build-time subpath; `VITE_LEARNER_URL` sets the learner-app link.
