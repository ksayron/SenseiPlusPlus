# Sensei++ coursework delivery checklist

Updated: 5 December 2026.

## Delivery decision

The immediate goal is submission and defense of the whole coursework project.
The product/B2B backlog is not the coursework acceptance checklist. The owner
explicitly deferred the remaining live GitLab checks on 5 December so they do not
block coursework delivery. They remain unverified, rather than being marked passed.
CI-failure investigation was separately excluded from the current task.
The owner clarified that the application comes first: after its code and features
are settled, adapt the reused report to that final implementation. Report writing
and diagrams are not the next implementation task.

The binding scope is [the assignment sheet](Лист_Задания_Кучерук.docx).
Its calendar lists report preparation on 15 December and submission/defense on
21 December 2026; confirm any revised deadline before assigning daily work.

## Next work, in order

1. **Next implementation slice: local repository matching (#59).** Connect the
   existing local agent to Kaban's permitted Burmalda repositories. Normalize
   HTTPS/SSH remotes, resolve the correct company/project/repository, and reject
   unknown or unauthorized repositories without changing Git settings. The three
   configured repositories provide the real demonstration target.
2. **Complete the shortest agreed Work flow.** Project rules/context policy (#60)
   and organization model access (#63) enable staged-code review (#64). Then connect
   finding resolution (#65), the single demo question (#66), editable summary and
   exact send preview (#67), and the final lead/observer card (#68). Reuse existing
   agent/core functionality. The shell/protocol decision (#61) precedes a standalone
   app (#62); do not silently select a new framework or rebuild all clients. This
   is the recommended sequence, not authorization to implement every issue at once.
3. **Run one whole-application acceptance rehearsal and fix actual gaps.** Use
   separate Personal learner, Admin and Work accounts. Verify the mandatory
   coursework paths below and the selected Work demonstration end to end. Existing
   code and historical test results are starting evidence, not a fresh claim that
   every flow works. Prioritize broken actions, missing demo content, lost saves,
   role violations and startup failures. Broader backlog items do not automatically
   become release requirements.
4. **Verify the deliverable startup.** Start the intended Docker/proxy arrangement
   from its documented instructions, apply migrations and verify frontend-to-API
   access and persistence after restart. Record the actual tested configuration.
5. **Freeze and package the working application.** Prepare a clean checkout/tag or archive,
   startup instructions, demo accounts without committed passwords, selected demo
   content, screenshots/test evidence and one short primary walkthrough. Rehearse
   after an app restart.
6. **After the application is settled, adapt the report and prepare the defense.**
   Rewrite the reused document around the final Sensei++ code and features while
   preserving its intended structure and issued formatting rules. Complete the
   required diagrams and source excerpts in the final documentation phase, subject
   to the owner's prior instruction that diagram creation is deferred. The reused
   template's original application text is expected and is not a Sensei++ defect.

## Required acceptance walkthrough

This is the next verification scope, not a list of functionality assumed missing.

| Assignment requirement | Evidence to capture |
| --- | --- |
| Registration and authentication | Register/sign in; reject invalid credentials; verify sign-out. |
| Personal profile editing | Save a changed field, reload and show the persisted value. |
| Topic/material browsing and search | Find a topic/material, open it and show an empty search result. |
| Exercises and feedback | Submit an answer and show the actual saved feedback. |
| Learning history and personal progress | Show the completed action in the same learner's history/progress after reload. |
| Mock technical interview | Complete the implemented interview path and show its saved result; record any required provider/model setup. |
| Admin user list and blocking | Block a disposable learner, verify access stops, then restore it. |
| Admin topic management | Create, edit and archive a disposable topic through the admin UI. |
| Admin material management | Create, edit and delete an eligible disposable draft; show the implemented publication/retention boundaries. |
| Admin analytics | Open the actual reports with meaningful demonstration data. |
| React/TypeScript, ASP.NET Core/C#, database, Docker and proxy | Point to the corresponding implementation and reproduce startup through the proxy. |
| Logically complete web application and commented listings | Rehearse the connected flow; choose understandable source excerpts for the appendices. |

Use reviewed demo content. Existing Draft learning packs stay Draft until their
normal human review/publication decision; preparing coursework does not publish them.

## Required report package

- Introduction; problem statement and analogs; design; implementation; testing;
  user guide; conclusion; sources; appendices.
- UML use-case diagram, logical database diagram and application structure diagram.
- Selected commented program listings in the appendices.
- MS Word document following the issued formatting rules/template.

Keep requirements/design wording consistent with the assignment. Implementation
and testing chapters must distinguish delivered behavior, observed results and
known limitations. Agent, GitLab/B2B, mobile and offline extensions are optional
bonuses unless the owner explicitly changes the submission scope.

## Deferred GitLab live checks: return here after the coursework path is stable

Already observed live: Kaban's approved GitLab connection; all three Burmalda
repositories registered/linked and explicitly granted; repository permissions
verified; inherited Owner access from Burmalda_Dev with zero direct project members.
Four focused PostgreSQL integration checks also passed with a simulated GitLab
provider. Fixture results do not replace the live checks below.

- [ ] **Disconnect/reconnect.** Obtain recent Sensei authentication through the
  supported sign-in/reauthentication flow. Warm an Allowed permission cache, then
  disconnect and immediately verify the accessible repository list is empty before
  its five-minute expiry. Reconnect the same GitLab identity, complete identity
  review if requested and verify all three repository grants become usable again.
  The earlier attempt was rejected with `Sign in again, then retry the GitLab action.`;
  it did not disconnect the account. Do not bypass recent-authentication checks.
- [ ] **Membership revocation and five-minute expiry, including a public repo.**
  Use a disposable public repository controlled by a second GitLab account. Add
  `@ksayronin` as an ordinary member, register/link/grant the test repository in
  Sensei and record an Allowed decision and its expiry. Remove that membership
  from the controlling account. Exercise ordinary repository reads before and
  after expiry; do not press the forced permission-refresh button during the
  cache-window measurement. By expiry, new Sensei repository operations must be
  denied even if anonymous GitLab code reads remain possible. Restore membership
  and verify recovery. Never remove or demote Burmalda's sole Owner for this test.
- [ ] **Custom-role behavior, if available on the test GitLab plan.** Record role
  capability and effective membership separately; verify that membership without
  code-download permission cannot grant Sensei repository access. If unavailable,
  record the limitation instead of claiming live coverage.

Record timestamps, decisions, restoration and provider errors when these checks
are resumed. See [the GitLab ADR and validation record](../b2b/gitlab-identity-and-access.md).
Do not mark the deferred checks passed or close their acceptance scope solely
because they are not coursework blockers.
