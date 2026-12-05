# Company model connection

Issue [63](https://github.com/ksayron/SenseiPlusPlus/issues/63), slice 1: a company
manager configures one shared connection in **Work → Model connection**. All
company projects share the endpoint, model and key. Work-agent login, credential
issuance and direct model requests belong to the following slices and are not
implemented here. Saving settings does not contact the model or validate provider
access.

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
  must never select another company's or a Personal key in subsequent slices.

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

This slice makes no live model, corporate VPN, Work-agent issuance, local checkout
binding or full Work review claim. Issue 63 remains open until its later slices
and required provider/manual acceptance have been completed.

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
