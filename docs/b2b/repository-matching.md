# Local repository matching (#59)

The Work agent matches local Git fetch remotes to repositories returned by the
authenticated company's access API. A remote is a configuration declaration,
not proof that local content was fetched from that repository. Matching never
grants membership, a repository assignment, GitLab permission or a model key.

## Registration and selection

The role boundary accepted in #58 remains authoritative: a company manager
registers remote addresses; a project lead links registered repositories to a
product project and assigns its members. Several repositories can belong to one
product. A manager or lead has no implicit source access.

In the local client, select Work, sign in and preview staged code. The preview
shows local remote names and supported identities. The project/repository picker
lists only authorized matches, with the corresponding remote names. Selection
is always explicit, including a single match. The selected model, recipient and
rules revision appear before generation.

`origin` has no precedence over `upstream` or another name. A fork and its upstream
remain different namespaces; each can be chosen only if separately registered
and authorized. Multiple names for the same repository appear on one choice.
If a repository belongs to several authorized projects, each project is a
separate choice. Unknown or unsupported remotes receive no rules or model from
another repository. Raw unsupported URLs are never exposed by the diagnostics
because they can contain credentials.

## Identity and read boundaries

- Default-port HTTPS, SSH and `git@host:namespace/repository.git` addresses share
  an identity after host case normalization and removal of terminal `.git` and
  trailing slash. Namespace/path case is preserved. Hosts, namespaces and custom
  service ports remain distinct. Custom SSH and HTTPS ports are separate services.
- Local paths, remote helpers, other schemes, passwords, HTTPS user information,
  queries, fragments, percent-encoded paths and dot segments are unsupported.
  SSH users other than `git` are unsupported. SSH aliases are not expanded from
  SSH configuration, and provider redirects/renames are not guessed.
- Git configuration is read with NUL framing. Effective `url.*.insteadOf` uses
  Git's longest matching prefix, in configuration order for equal lengths.
  The agent neither invokes remote helpers nor contacts Git servers. Push URLs
  do not authorize a fetch repository; a push-only remote is unsupported.
- All configured fetch URLs are considered and identities are deduplicated.
  More than 128 remote names or the bounded Git output limit fails the operation;
  there is no partial/truncated successful result.
- Git configuration, working files and index are never changed by matching.
  There is no clone, fetch, push, automatic folder registration or task import.

## Workspace and source boundaries

Matching uses the Git root resolved for the selected workspace. A subdirectory
inside a monorepo shares that repository's identity; this does not authorize more
source. Existing explicit source selection, secret masking, file limits and
review-rule context restrictions still apply. The current staged-code check
previews the repository's staged snapshot, so invoking it from a subdirectory is
not a claim that only that subdirectory is included. Inspect the preview before
generation.

A nested independent repository or initialized submodule has its own Git root
and remotes and must be opened as a separate workspace. Matching does not recurse
into it or inherit the parent's company binding. Ordinary files already tracked
by a parent remain part of that parent's index even if a nested repository is
later initialized around them; this does not verify the nested repository.
Gitlinks, symlinks and unsupported/binary content retain the capture manifest's
unreviewed status; the code-understanding check refuses an incomplete staged
snapshot. Matching never marks such content reviewed or traverses a gitlink.

## Current authorization and failures

Each preview loads candidates from the server; generation and later model calls
check the current Work identity, project/repository, remote identity, current
authorization, recipient revision and access expiry. A failed preview clears the
previous picker. There is no offline successful-resolution fallback. Access
errors do not produce a successful check or dispatch source to a different model.
Saved local history remains separate from permission to start another operation.

The server continues #57/#58's bounded five-minute GitLab permission cache.
Unknown, denied, expired or disconnected permission closes access. A currently
valid cached permission does not imply a new live GitLab request on every
preview. Once a refresh fails it cannot fall back to an old Allowed result.

## Verification

The agent tests cover normalization, different hosts/namespaces, custom services,
fork/upstream and aliases, several repositories of one product, cross-company
candidate rejection, explicit selection, unavailable backend after success,
remote changes, unsafe addresses, Git URL rewrites, more than 20 remotes and the
128-remote failure boundary. A real temporary Git fixture compares working-file,
index and configuration bytes before/after matching. Browser fixtures exercise
explicit selection and remote diagnostics in RU/EN at 1440px and 320px.

`WorkModelAccessTests.Remote_candidates_require_current_company_membership_assignment_and_unexpired_permission`
checks the server/OAuth/database path with controlled provider permissions.
These fixtures do not prove live GitLab, provider/VPN, installed IDE or physical
device acceptance. Full Work review-to-card (#64–68) remains separate.

Local verification on 6 December 2026 passed 83 agent tests, five Work OAuth/API
integration tests against an isolated PostgreSQL container, 11 browser scenarios,
and all 68 main-client tests (including the copy guard). Agent-client lint/build,
the mechanical UI detector and backend test-project compilation passed. RU/EN
desktop/narrow screenshots were inspected. A separate self-contained Windows
build was published to `.local/agent-ui/issue59-win-x64`; its executable help
command also passed. Run it from the repository root with:

```powershell
.\.local\agent-ui\issue59-win-x64\sensei-agent.exe ui --repository PATH
```
