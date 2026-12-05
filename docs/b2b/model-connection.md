# Company model connection

Issue [63](https://github.com/ksayron/SenseiPlusPlus/issues/63): a company manager
configures one shared connection in **Work → Model connection**. All company
projects share the endpoint, model and key. A separate Work login authorizes the
Windows agent to obtain that key for an accessible repository before each direct
model request. Saving settings does not contact the model or validate provider access.

## Manager configuration

`GET` and `PUT /api/v1/organizations/{company}/model-connection` are cookie-only
Work operations. The current company manager alone can read or change these
management settings. Platform administrator status and project roles do not grant
this capability. Cross-company access returns 404; nonmanagers receive 403.
Authorization is rechecked after acquiring the existing company transaction lock.

Both operations return `Cache-Control: no-store`, an ETag and a `versionToken`.
PUT requires CSRF, a recent sign-in, the expected owner and a single strong
`If-Match`. An absent configuration has virtual version 1; the first save creates
version 2. Concurrent or stale saves cannot replace a newer configuration.

The request contains `endpoint`, `model`, `enabled` and optional `apiKey`. A null
key preserves the current encrypted key. Responses contain only endpoint/model,
enabled state, key presence/readability, recipient/credential revisions and version.
There is no key-readback operation. The form clears the submitted key on both
success and failure and stores no key in React state, browser persistence or URLs.

- The endpoint must be an absolute HTTPS request URL without embedded credentials,
  query or fragment. A private corporate host is allowed. Configuration does not
  resolve or probe it from the backend.
- The model ID is at most 160 characters, without control characters. The API key
  is at most 4096 printable ASCII characters without spaces or controls.
- Endpoint/model changes increment `recipientRevision`; key replacement increments
  `credentialRevision`. Every successful save advances the strong version.
- Enabling requires a decryptable stored key. A broken key can be replaced or the
  connection disabled without decrypting it. Missing/disabled/unreadable settings
  never select another company's or a Personal key.

The company manager replaces/revokes the key at the provider and updates Sensei.
Changing or disabling the Sensei record does not revoke previously issued copies
or cancel provider requests already sent. Audit events contain IDs, enabled state
and revision numbers, not the endpoint, model key or request payload.

## Dedicated protection and deployment

Model keys use a separate ASP.NET Data Protection provider with application name
`Sensei.CompanyModelCredentials.v1`, a separate key-ring directory and company/purpose
isolation. Existing host `IDataProtectionProvider` consumers (GitLab, onboarding
and account linking) retain their provider and keys. Do not replace or relocate
the existing shared ring to configure this feature.

Production and non-Windows development require these operator settings:

```text
ModelCredentials__KeyRingPath=<absolute persistent directory outside the database>
ModelCredentials__CertificatePath=<absolute path to a PFX with its private key>
ModelCredentials__CertificatePassword=<from the host secret configuration>
```

Missing required protection configuration fails host startup. Limit directory,
certificate and backup access to the server identity. Keep the PFX/private material
outside source control and ordinary database backups. No operator key or real
provider key is included in this repository.

Windows Development defaults to the current user's
`%LOCALAPPDATA%/Sensei++/ModelCredentialKeys`, encrypted with Windows DPAPI.
An explicit directory can be used for isolated development acceptance. Testing
and OpenAPI document generation use an isolated ephemeral provider, which is
not a production durability claim.

For certificate renewal, retain old private certificates while their protected
ring keys are required. The current certificate protects newly created ring keys;
old certificates can be supplied for decryption:

```text
ModelCredentials__DecryptionCertificates__0__Path=<old certificate PFX>
ModelCredentials__DecryptionCertificates__0__Password=<host secret>
```

Recovery requires the encrypted database rows, dedicated protected key ring,
stable application name and all certificates needed to decrypt that ring. Restore
them in an isolated environment and verify key readability before enabling access.
A database backup alone is insufficient. DPAPI development rings require the
original Windows identity/machine; they are not portable certificate backups.

## Validation and remaining acceptance

`ModelConnectionIntegrationTests` cover current-manager/company and Personal/Work
isolation, CSRF/preconditions, unsafe URL/key validation, concurrent writes,
revision behavior, corrupted-key recovery and secret-free responses/audits.
`ModelCredentialProtectionTests` cover required production configuration,
company isolation, encrypted ring files, restart, ring backup and certificate
renewal. The shared host provider registration remains unchanged.

`client/e2e-ui/model-connection.spec.ts` covers RU/EN manager forms, key clearing,
rotation, stale/load failures and absent nonmanager controls at desktop, tablet
and phone sizes. These browser APIs are fixtures. Real backend/browser acceptance
and test outcomes are recorded separately in the delivery notes.

The independently usable native path is a fixed synthetic connectivity probe.
It accepts explicit project/repository IDs and never reads a checkout or source.
Automatic remote mapping (#59), the desktop shell (#62) and the full Work review
engine (#64) remain separate. Provider/VPN acceptance below is still required.

## Work authorization and direct native probe

The native client requests `openid profile offline_access work:model:invoke` through
the existing public client with PKCE S256, state/nonce and a localhost callback.
Work scopes cannot be combined with Personal scopes. Work consent at
`/agent/work/authorize` identifies the current account and explains direct processing,
RAM-only keys, Personal/management boundaries and shared-key revocation limits.
The server checks the persisted account type during consent and token exchange;
each bearer request validates the current grant, stamp, expiry and blocked state.

The native Work connection uses `work-connection.protected` and its own lock.
Personal login, code-check settings and the generic bridge retain their original
connection. Work logout clears only Work tokens locally before attempting remote
revocation; an offline remote-revocation failure is reported by the existing auth
command. Use **Settings → Work agent connections** in the browser to revoke
outstanding grants, with the existing recent account-confirmation flow.

```powershell
# Build once, then use the Windows CLI executable or dotnet run:
dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -c Release --no-build -- work-auth login --server https://sensei.example/
dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -c Release --no-build -- work-auth status
dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -c Release --no-build -- work-model preview --project PROJECT_GUID --repository REPOSITORY_GUID
# Read the saved pass ID, exact HTTPS endpoint, model and recipientRevision.
dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -c Release --no-build -- work-model run --pass PASS_GUID --confirm-recipient REVISION
dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -c Release --no-build -- work-model status --pass PASS_GUID
dotnet run --project agent-spp/src/Sensei.LocalAgent.Cli -c Release --no-build -- work-auth logout
```

Project/repository IDs come from the authorized Work project and repository API
responses. This probe provides no automatic local remote resolution. It uses the
same state-directory option as other CLI commands; no key is accepted in arguments,
environment variables, local model settings or bridge messages. There is no
`work-model` bridge method or VS Code command in this issue.

Preview reads key-free metadata from
`GET /api/v1/agent/work/organizations/{company}/projects/{project}/repositories/{repository}/model-connection`.
Each run issues a new
`POST .../model-credential` with `expectedRecipientRevision` and a fresh `requestId`.
The request contains no source or prompt. Issuance requires an active Work account
in the company, current project membership other than Observer, a project/repository
link, the employee's repository assignment and verified external read permission.
Manager/lead status alone does not bypass these checks. Local restrictions are
checked every time; the existing GitLab permission service may reuse a verified
decision until its original expiry, at most five minutes. Its expiry is not extended
by credential issuance. Provider unavailability after that cache expires fails closed.

The credential response is `no-store` and contains the exact bound IDs, endpoint,
model, recipient/credential revisions, key and a 30-second `dispatchBefore`.
This is a local dispatch deadline, not an expiring provider key. The agent verifies
all bindings and the original Work login, sends once, and releases the credential
reference. Issuance is limited to 60 requests per minute per authenticated employee.
Audit records contain IDs/revisions and a correlation ID, never the key or model body.

The device sends HTTPS directly to the configured endpoint, using Bearer auth and
nonstreaming text Chat Completions JSON (`model`, `messages`, `stream: false`,
`max_tokens: 256`). The probe sends only fixed synthetic text and expects
`SENSEI_WORK_MODEL_OK`; it does not claim compatibility with every API or model.
There are no redirects, fallback providers, automatic HTTP retries, tool calls or
streaming. The request is capped at 64 KiB and response at 256 KiB. Access requests
have a 30-second total deadline; model requests have a 120-second total deadline,
including response reading. TLS certificate validation remains enabled.

## Pause, retry and rotation

Protected pass state contains IDs, issuer/owner/company, endpoint/model and recipient
revision, status, safe error code, request correlation ID and optional retry time.
It contains neither provider keys nor raw model output. Status/resume require the
original Work account. Only one model execution can run per local state directory;
concurrent attempts fail without another dispatch.

- A key-only replacement takes effect at the next issuance without confirmation.
- Endpoint/model changes reject stale issuance before returning a key. Run
  `work-model preview --pass PASS_GUID`, inspect the new destination, then confirm
  its new revision with `run`. Neither side silently follows the new destination.
- Disabled configuration, unavailable key, revoked grant, assignment removal,
  blocked/offboarded account or denied GitLab access prevent new model calls.
- Provider 401/403 requires manager key recovery; 402 reports unavailable quota;
  429 preserves a bounded Retry-After delay, even across restart and preview.
  Provider error bodies are not displayed or persisted. No failure selects a
  Personal or older key.
- Timeout, transport failure or cancellation after dispatch leaves `OutcomeUnknown`.
  A process crash leaves `Running`, which is treated the same on resume. Preview
  cannot erase this state. An explicit `run ... --retry-unknown` acknowledges that
  the earlier request may already have been processed or billed. No automatic replay
  occurs. A completed pass is idempotent and does not dispatch again.
- Work logout/account changes cancel an active local request and prevent further
  calls. Cancellation cannot guarantee that the provider stopped processing it.
  A copied shared key remains valid until the company rotates/revokes it at the provider.
- Invalid/truncated, oversized or key-echoing output is rejected before persistence;
  the pass remains resumable with a safe error code. The key is a managed string
  held only in process memory; this is not a guarantee of physical memory zeroization.

## Provider and corporate VPN acceptance

Use a provider-approved, preferably free test model and a dedicated test company/key.
The host does not need provider reachability. From the intended Windows device:

1. Configure the exact compatible HTTPS endpoint/model and enable the connection.
   Assign the Work employee to a project/repository and verify GitLab read access.
2. Connect the corporate VPN if required; log in with `work-auth` and preview the
   authorized IDs. Verify the displayed destination before running the synthetic probe.
3. Confirm a successful direct device request in provider/network diagnostics without
   recording Authorization headers. Check that the Sensei host made no inference request.
4. Interrupt VPN/network connectivity during a request. Verify an uncertain pass,
   no automatic replay, preserved state and an explicit retry after reconnection.
5. Replace only the provider key and test a new pass; then change endpoint/model
   and verify stale confirmation stops before dispatch. Disable access and verify
   no new call. Revoke/rotate the test key at the provider afterwards.
6. Verify provider auth/quota/rate errors and local logout/restart recovery. Inspect
   local artifacts and logs without copying real credentials into reports.

These live checks are pending. Local fixture/loopback results do not establish
corporate DNS, VPN routing, provider availability, spending limits or live revocation.

### Slice 1 verification — 5 December 2026

- 48 PostgreSQL API integration tests passed: model settings/protection, organization
  permissions, GitLab access, onboarding and account linking. This includes the six
  new model-setting/protection tests.
- Four architecture tests and 68 client unit/copy-policy tests passed. Client lint,
  production build and host/OpenAPI generation passed. The existing client bundle
  size warning remains.
- 24 targeted Playwright tests passed with one worker across desktop, tablet and
  320 px phone projects, including RU/EN model settings and Work account regressions.
  An earlier high-concurrency run suffered runner/dev-server failures; the serial
  run completed all selected tests. These browser API responses are fixtures.
- Separate real local acceptance used the isolated `sensei_issue63_acceptance`
  database, a host-provisioned test Admin and the supported company/manager
  invitation activation path. The manager saved, replaced and disabled the
  connection through the real Work UI. EN/RU screenshots at 1440 and 320 px were
  inspected; no overflow or browser errors occurred, and the submitted key was not
  restored to the form or returned by the settings API.
- After restarting the isolated Development host, the saved key remained readable
  through its dedicated DPAPI-protected ring and the disabled state was preserved.
  Production-style certificate protection/renewal and ring restoration were
  exercised separately by the protection tests.

Acceptance credentials, synthetic keys, logs, screenshots and test databases are
local evidence, not source artifacts. They are stored under ignored `.local/issue63`;
the normal application database was not migrated, reseeded or reset. No live model
request, provider quota spending or corporate VPN verification was performed.

### Completed implementation verification — 6 December 2026

- 100 combined PostgreSQL API tests passed: company model settings/protection,
  Work issuance, Personal and mobile authentication, existing agent import,
  security, GitLab permissions, organization access, onboarding and account linking.
- The Windows native socket journey used real discovery, PKCE authorization,
  localhost callback, token refresh and revocation against a disposable Kestrel
  host and PostgreSQL. It used explicit Development loopback HTTP and a scripted
  browser callback; production TLS and the user's default browser were not tested.
  This test is skipped on non-Windows and selected by the Windows CI journey filter.
- All 39 Release native tests passed, including 13 new model tests for key rotation,
  current authorization, destination confirmation, expired/mismatched credentials,
  invalid/oversized/truncated/key-echoing output, provider errors, Retry-After,
  concurrency, restart, account changes and logout cancellation. Provider responses
  in these tests use an injected HTTP handler, not a live provider.
- 68 client unit/copy-policy tests, four architecture tests, client lint/build and
  host/OpenAPI generation passed. The existing client bundle-size warning remains.
  EF reported no pending model changes after the committed migration.
- 54 targeted Playwright cases passed across desktop, tablet and 320 px phone:
  manager settings, existing Personal consent/revocation, RU/EN Work consent,
  wrong-account/expired requests, Work settings/revocation with recent confirmation,
  account switching and local Personal-data preservation. Consent and Work settings
  were visually inspected in RU/EN at narrow and desktop sizes. Browser API responses
  here are fixtures; the separate real manager UI/restart acceptance above still applies.

The runbook and implementation are ready for review. The issue remains open and
the PR remains draft while live provider, rotation/revocation and corporate VPN
acceptance are pending. No production/provider key or local acceptance artifact
is included in the commits.
