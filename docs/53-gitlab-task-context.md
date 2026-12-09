# GitLab task context and provider adapters

Issue #75 connects external task context to Work checks. GitLab.com and self-managed GitLab use the same selected-context flow. Jira, Slack, GitHub and other connectors are extension points; their production adapters are not included.

## Configure an instance

1. Apply `20261208154337_GitLabExternalContext` with the normal migration procedure before starting the updated backend. Stop older backend/cleanup processes first. The migration preserves GitLab.com connections and their existing credential protection, adds instance-scoped keys, and invalidates cached permission decisions. It adds protected context storage to retained Work reports. Do not reset or reseed the development database.
2. Set the backend's existing `GitLab:PublicOrigin` to its externally usable HTTPS origin. The backend needs a company-approved network route to each GitLab instance. Install the company CA on the backend host when applicable; certificate validation and redirect blocking remain enabled.
3. As a company manager, open **Settings → GitLab connection**. Keep the default GitLab.com entry or choose **Add GitLab server**. Enter the instance's HTTPS base URL, including its port and relative URL prefix when used.
4. Register a confidential OAuth application on that GitLab instance. Copy the callback URL displayed by Sensei; request `read_api`. Enter the application ID/secret and enable the instance. Each instance has separate employee connections. Its URL is immutable after creation, including while disabled; create another entry for a different server. Rotating its OAuth settings invalidates only that instance's authorizations.
5. Employees select the server and connect their own GitLab identity. PKCE, one-time state, confirmed corporate-email matching and manager review remain in use. A manager's identity approval does not grant repository or task permissions. OAuth returns to the selected instance in Settings.
6. Register the repository's canonical provider remote and assign project/repository access using the existing Work controls. Repository verification checks provider project identity and the advertised HTTPS/SSH clone aliases, including ports. It does not guess that different services on one host are the same repository. Where multiple installations make an SSH address ambiguous, register its canonical HTTPS remote.

The default instance has the stable empty GUID for compatibility. New instances use their own UUID. Numeric GitLab user/project IDs, flows, credentials, repository identities and cached permissions remain scoped to the instance. Configured private corporate endpoints are allowed; pasted source URLs cannot change the credential-bearing API destination.

## Use task context

1. In the Windows agent choose Work, sign in, preview the staged code and select the authorized project/repository.
2. In **Task context**, select a GitLab instance and load a source URL. Supported resources are issue titles/descriptions, merge-request titles/descriptions, selected issue/MR discussion notes, wiki pages and UTF-8 repository documents. Issue/MR loading discovers a bounded first page of discussions. Load additional supported source URLs explicitly; links inside imported text are not followed automatically.
3. Inspect each source's text, author when available, version and limitations. Repository documents also require the project’s **Allow repository context** policy; GitLab access does not bypass it. Select whole sources or highlight an excerpt and choose **Use highlighted excerpt**. Unselected material is excluded. Approval re-fetches the sources and rejects a changed preview. Recognized credentials must be excluded before model use.
4. Choose **Approve selected context**, then run the code review. The selected text is supporting data; it cannot override managed review rules, request tools or expand access. The review and its questionnaire use the same immutable context snapshot. The model call still originates on the employee device using the company model configuration; GitLab credentials remain on the backend.
5. For another staged pass, choose **Saved task snapshots** and explicitly reuse the relevant snapshot, or load and approve refreshed context. The last 20 matching snapshots are offered. They are scoped to the original server, Work account, repository and workspace; another account cannot reuse them. A task can therefore be referenced by several checks without introducing local task statuses.
6. Inspect the exact task snapshot in the final Work preview and confirm sending with that snapshot. If source content changed, the preview warns that sending uses the older approved text. It can still be sent explicitly. Updating the selected context starts a new review; earlier inputs and results are not rewritten.

External context is optional. A check without it records `external_requirements_not_provided`; it cannot claim to have assessed requirements it never received. Unchecked HOTFIX may also retain a selected snapshot, without invoking a model or creating review/questionnaire results. With no selected context, its existing access-only path remains available.

Selection limits are 20 sources, 24,000 displayed characters per source and 120,000 selected characters in total. Truncation and excerpt selection are recorded. Combined model input also has an encoded size bound; select fewer sources or shorter excerpts if it exceeds the request limit. Discussion discovery is bounded and is not a claim that every comment was imported. Binary documents, arbitrary attachments and general external websites are outside this adapter. Document URLs can use commit IDs, branches or tags, including slash-containing refs; resolution tries at most 12 ref/path splits. The common `ref_type=heads|tags` URL parameter is accepted. Source HTML/Markdown is treated as text, not executed.

## Contracts and ownership

| Boundary | Contract and owner |
| --- | --- |
| Provider adapter | `IExternalContextProvider`: list instances/capabilities, resolve a locator, read a resource under the employee identity. Provider authorization and transport remain inside the adapter. |
| Resource identity | `ExternalResourceRef`: provider, instance, opaque container ID, kind and resource ID. Conversations/documents do not have to implement task status, assignee or repository operations. |
| Source provenance | `ExternalContextSource`: canonical link, title, author or explicitly unavailable authorship, provider revision, fetched time, exact selected text, selection hash, full-content hash when available and limitations. |
| Approval | `ExternalContextSnapshot`: immutable ID, authenticated owner, organization/project/repository binding, approval time, sources and a backend-protected approval receipt. Editing text or moving a receipt to another owner/project/repository is rejected. |
| Review pass | `WorkQuizBinding.ExternalContext`: the exact approved snapshot used for this review and questionnaire. The fingerprint/HEAD/rules checks still apply independently. |
| Final report | Optional `WorkReportSubmission.ExternalContext` and `ContextWarningAccepted`. New null fields are omitted, preserving legacy report digests. The confirmation binds the historical snapshot, not a promise that GitLab will remain unchanged during queued delivery. |

The shared context service does not depend on a GitLab exception or identifier format. Adapter errors map to provider-neutral `Denied`, `ConnectionRequired` and `Unavailable` states. A test conversation adapter exercises the same capture/check flow with opaque thread identifiers; this is a test of the extension contract, not a shipped Slack connector.

The backend signs approved provider-fetched selections without retaining a server draft cache. Pending/ongoing snapshots and reviews use the agent's protected local documents. Source approval receipts are not GitLab access tokens and never go to the company model. Final reports validate the receipt, store the snapshot protected with the backend's data-protection keys and retain it for the technical report's lifetime, currently indefinite. Preserve those keys in the deployment's key/backup procedure. Questionnaire expiry removes questions/answers according to the existing policy and does not remove the retained source snapshot.

## Freshness, permissions and delivery

Freshness compares full source content where a provider supplies its content hash. A timestamp or commit change alone does not become a requirements-change claim when the source text is unchanged. The original version metadata stays pinned. An unavailable provider or denied source is not a successful freshness check and is distinct from a check with no task.

Before a new model invocation and the first server acceptance, verify current source access under the sending employee's connection. Report recipients require both the existing Sensei report permission and current access to every imported source. Repository access alone does not establish access to a confidential issue or discussion note.

Because titles, summaries, findings and answers may reveal source content, a context-bearing report is withheld as a whole when any required source access cannot be established. List/detail responses then expose only an opaque report ID and an access state; HOTFIX additionally retains its source-independent unchecked marker. Reconnecting or restoring access allows the historical snapshot to be read again. Observers still receive only the permitted title/summary, never the context, questionnaire or review detail.

The normal report digest, explicit confirmation, protected queue and exact-receipt replay remain in use. A lost response retries the original ID, payload and digest. Replaying an already accepted submission does not replace its snapshot or recreate expired answers. Imported source objects and approval receipts are excluded from Personal transfer; existing generic-description review and checks remain required for independently authorized Personal outputs.

## Interfaces and validation

The native API adds repository-scoped `/context/providers`, `/context/resolve/{provider}`, `/context/capture` and `/context/check` under the existing Work agent authorization. The local browser/stdio boundary exposes `work.context.providers/resolve/capture/saved/reuse/check`. Source operations retain local-host origin/session, account and workspace checks. Company configuration endpoints accept the selected `instance` UUID; the OAuth callback resolves it from its one-time flow rather than trusting a caller-selected origin.

Relevant checks:

```powershell
dotnet test backend/tests/Sensei.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~GitLabIntegrationTests|FullyQualifiedName~ExternalContextIntegrationTests|FullyQualifiedName~WorkReportIntegrationTests'
dotnet test agent-spp/tests/Sensei.LocalAgent.Tests -c Release
```

Use Testcontainers or a dedicated `SENSEI_TEST_POSTGRES` database. Migrate that disposable database before starting a test host when testing table-locking migrations; cleanup workers must not run against a database being migrated. Browser checks cover RU/EN desktop/narrow source selection, historical report context/access loss and self-managed instance configuration. A separate Windows package can be built with `scripts/Build-AgentClient.ps1 -SkipInstall -OutputDirectory .local/issue75/win-x64`.

Automated provider responses establish contracts and access/error behavior; they do not establish a live GitLab OAuth round trip, private company networking/CA setup, actual self-managed version compatibility or company-model output quality. Live acceptance requires an authorized GitLab.com project and a reachable, configured self-managed instance. No remote tracker status, comment, notification or source content is written by this integration.

### Local verification on 8 December 2026

- Agent Release suite: 120 passed, including immutable context across review/questionnaire/report delivery, changed-source warning, denied source access, optional HOTFIX context and 120,000 non-Latin selected characters through backend/model limits.
- PostgreSQL GitLab/context/report integration: 25 passed using a dedicated, pre-migrated disposable PostgreSQL 18 database. Coverage includes both instance origins, OAuth and colliding provider IDs, repository-document policy, all supported source kinds, receipt tampering, metadata-only changes, source changes/outage, recipient access, retention and exact replay. Backend unit suite: 100 passed; architecture suite: 4 passed.
- Main-client tests/copy guard: 68 passed. Settings/report browser checks: 42 passed across RU/EN desktop and phone, including snapshot display and access loss. The affected agent browser checks: 16 passed across RU/EN desktop and 320px. Final screenshots were inspected; the scoped UI detector reported no findings.
- Both clients passed lint and production builds; existing bundle-size advisories remain. Backend Release build, including regenerated OpenAPI, passed with zero warnings/errors. EF reported no pending model changes. Git whitespace validation passed.
- Separate self-contained Windows package: `.local/issue75/win-x64`. An isolated-state native-host smoke verified startup, one-time bootstrap, repository binding, scoped review/HOTFIX queries and the current UI assets; packaged HTML and sync DLL hashes matched build outputs. This smoke did not use a signed-in Work account or invoke GitLab/model providers.

The regular development database and existing installed agent were not changed. Changes remain local; no commit, push, deployment or remote issue update was performed.

Primary provider contracts: [OAuth and PKCE](https://docs.gitlab.com/api/oauth2/), [issues](https://docs.gitlab.com/api/issues/), [discussions](https://docs.gitlab.com/api/discussions/), [wiki pages](https://docs.gitlab.com/api/wikis/) and [repository files](https://docs.gitlab.com/api/repository_files/).
