# Sensei++ coursework delivery checklist

Updated: 6 December 2026.

## Accepted agent delivery on 6 December

The owner selected a Windows-first React SPA served locally by the existing .NET
agent. The release supports Work (default) and Personal staged-code checks with a
side-by-side code/answer workspace, protected original source and saved-session
recovery. The native-shell comparison is superseded. See the [local client ADR
and verification](../47-local-agent-react-client.md).

The local-host slice and exact authorized corporate remote matching are delivered; full Work review-to-card remains later work. Work checks use the company model and pinned rules, with separate login/history and local feedback. The earlier #61 + #59 sequence
below is the Work dependency map, not a claim that the full #59 or #64–68 scope shipped with this
first UI release. The connected browser rehearsal uses real Git/HTTP/DPAPI with
controlled model/server transports; live provider and installed IDE launch still
need separate acceptance.


## Delivery decision

The immediate goal is submission and defense of the whole coursework project.
The product/B2B backlog is not the coursework acceptance checklist. The owner
explicitly deferred the remaining live GitLab checks on 5 December so they do not
block coursework delivery. They remain unverified, rather than being marked passed.
CI-failure investigation was separately excluded from the current task.
The owner clarified that the application comes first: after its code and features
are settled, adapt the reused report to that final implementation. Report writing
and diagrams are not the next implementation task.

The binding coursework baseline is [the assignment sheet](Лист_Задания_Кучерук.docx).
The owner clarified that defenses will most likely occur on 14–18 December;
21 December is the final date by which projects must already be submitted and
defended. Plan against the earliest likely defense, 14 December, rather than using
21 December as the development deadline. The standalone agent application is
required for the selected project delivery, despite being outside the assignment's
minimum web-app requirements. It cannot be silently deferred to meet the estimate.

## One-week planning constraint

The owner additionally emphasized that mock interviews need substantial
improvement. This is a core coursework requirement and a separate implementation
workstream, not a final cosmetic task. The previous date-by-date estimate omitted
this work and must not be treated as a credible commitment for the full scope.

Usage is a hard planning constraint: the owner is nearly out of the current week's
allowance and reports only about two resets remaining. Do not assume additional
capacity or promise reset availability. Avoid repeated broad audits, speculative
prototypes, unnecessary agent delegation and unrelated CI work. Use bounded tasks,
targeted verification, committed handoffs and explicit completion evidence so work
can resume without reconstructing the project.

Recommended delivery priority under this constraint:

1. Make one short pass over the existing interview flow, identify its largest
   functional/quality gaps, and define a bounded improvement slice. Reuse existing
   interview infrastructure. Do not silently choose its detailed behavior without
   checking the current implementation and the owner's accepted interview goals.
2. Deliver the required standalone app through the existing agent core and a
   working local repository connection. Keep its first UI focused on the selected
   demonstration flow.
3. Complete the agreed minimum Work demonstration that fits the remaining budget.
   The full #60–68 sequence below is a dependency map, not a promise to finish every
   feature within the week. Any reduced Work scope must be explicit, not a hidden
   substitution for the previously discussed product behavior.
4. Reserve a final work block for integration failures, polishing, packaging,
   report adaptation and rehearsal. Do not spend the entire remaining allowance
   implementing features and leave no capacity for delivery.

Plan the remaining usage in two broad implementation/finishing passes, with short
saved state between them; these are budgeting intentions, not assumptions about
provider reset dates. A substantially improved interview, a new standalone app,
the full new B2B workflow and a polished submission are not a reliable one-week
commitment under the stated allowance. Narrow optional breadth explicitly rather
than promising that all of it fits.

The earlier estimate of 60–90 focused hours excluding the standalone app does not
establish that the full product backlog fits into one week. The app adds substantial
work. Reserve roughly two days for whole-app fixes/polishing, report adaptation and
defense rehearsal; aim to freeze demonstrated features by 11–12 December.

The next immediate slice combines the shell/protocol decision and a small working
app prototype (#61) with repository matching (#59). Prove CLI/IDE launch, local
agent communication and one Burmalda repository before expanding the UI. Then
implement the smallest complete review-to-card path described below. Reuse the
existing .NET agent core and web components where appropriate. Do not invent a
framework choice or claim multiple operating systems have been verified.

Scope decisions must be explicit: preserve the required app and end-to-end demo;
propose postponing optional breadth such as additional OS packaging, advanced rule
sources, custom-role acceptance and later research features. A one-week target is
high risk until the app prototype and first real review run; reassess then. Report
writing follows feature completion and must be ready before the actual defense.

## Next work, in order

1. **Next implementation slice: app prototype (#61) and repository matching (#59).**
   Select the shell/local protocol through the bounded ADR and launch prototype,
   then grow that prototype into the required standalone app (#62). Connect the
   existing local agent to Kaban's permitted Burmalda repositories. Normalize
   HTTPS/SSH remotes, resolve the correct company/project/repository, and reject
   unknown or unauthorized repositories without changing Git settings. The three
   configured repositories provide the real demonstration target.
2. **Complete the shortest agreed Work flow.** Project rules/context policy (#60)
   and organization model access (#63) enable staged-code review (#64). Then connect
   finding resolution (#65), the single demo question (#66), editable summary and
   exact send preview (#67), and the final lead/observer card (#68). Reuse existing
   agent/core functionality and the required app. Do not silently select a new
   framework or rebuild all clients. This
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
