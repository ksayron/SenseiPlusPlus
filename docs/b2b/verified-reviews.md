# Verified Work reviews

Implementation plan and pilot status, 18 December 2026. Applies only to the questionnaire following a Work code review. Existing standard reviews, Personal, HOTFIX and interviews keep their behavior. The pilot is off by default. Score deductions are disabled in both the agent and server.

**Agreed decisions.** Project leads and organization managers configure allowed tools. Developers see the list and consequences before starting. A flag reduces credit on the affected question once. A new question can restore part of the deduction. The developer chooses whether to send the flagged result or start over.

**Scoring after qualification.** Deduct 75% of earned credit once on a flagged question and restore up to 50 percentage points of its original credit. Reserve three of ten slots for adaptive questions. Start with one validated Windows and Chrome configuration. The percentages are fixed. Device coverage still requires qualification.

[Attempt lifecycle](#attempt-lifecycle) · [Event rules](#observation-and-exception-rules) · [Scoring](#scoring-and-retakes) · [Pre-start disclosure](#proposed-pre-start-disclosure) · [Delivery order](#engineering-work-in-delivery-order) · [Acceptance matrix](#acceptance-matrix)

## Running the pilot

1. Build the company client and backend and the current local agent with its React assets. The shared quiz UI is a local package. Refresh installed package copies in both clients when updating an older checkout. There is no database migration. Project rule revisions and expiring report details already store structured JSON.
2. On Windows, load [the unpacked extension](../../extensions/verified-review) in a separate Chrome profile. In the extensions manager enable developer mode, choose **Load unpacked**, select the folder and allow the listed sites. Keep the extension enabled for the local 127.0.0.1 agent. No native messaging registration is needed for this pilot.
3. As the project lead or organization manager, open **Settings**, select the project and open **Review settings**. Select **Verified reviews**, choose any desktop and web exceptions separately and save. New reviews pin that revision. A policy change before first start or retake requires a new review. Uncheck the option to disable the mode for new reviews.
4. Open a new Work review in that Chrome profile. Resolve findings, open the questionnaire and accept the observation notice. The pilot reports observations and may ask fresh questions. It displays unchanged technical credit. Each answer requires an explicit assistance declaration. **Save and stop monitoring** leaves the draft available and records an interruption. An approved messenger or meeting needs no stop action.
5. Submit the answers and start the follow-up round if offered. Inspect the per-question results. Use **Retake with new questions** or prepare the Work report, review its data and explicitly confirm sending. Unsent attempts remain local.

### Implementation limits and release gate

The sections below describe the target design. The current implementation uses [a shared scoring rule](../../shared/Sensei.Client.Contracts/Verification.cs) with a closed release gate. No preference or payload can enable deductions. The same contract recomputes totals on ingestion. Keep the gate closed until the supported build passes the device matrix, including real permission dialogs, multiple displays, approved call pop-outs, accessibility tools, browser throttling, clipboard round trips and rapid transitions. Version any future activated policy so that previously confirmed pilot reports still replay with their original totals.

The [native sampler](../../agent-spp/src/Sensei.LocalAgent.Cli/ForegroundMonitor.cs) polls the foreground window at 200 ms during an answering lease. It classifies executable and product metadata, not cryptographic identities. The [extension](../../extensions/verified-review/worker.js) classifies events in the active Chrome profile. Host permissions are limited to the catalog and loopback. The two sources are best-effort. They can miss short visits, focus on a different Chrome profile, or a same-tab navigation away from the bound document. A gap can also occur during a legitimate transition or a throttled call. A switch and an AI event can both be shown, but the scoring rule applies once per primary. A recent internal copy is matched transiently in page memory for two minutes, so older internal copies can be flagged. The clipboard is never polled.

The pilot persists question-level aggregate flags, interruptions, copy/paste counts and pasted character counts in protected Work state. The sent details include these counters, attempt number, follow-up types and credit, expiring with the questionnaire after one calendar month. No separate permanent integrity history, developer note field or raw timeline is added. Standard review history and the existing editable report summary remain available. The server verifies a reported policy revision and result consistency. A locally controlled client cannot attest absence of assistance. Do not describe this pilot as a proctored examination.

### Release decision on 18 December 2026

Keep the scoring gate off. The loaded extension passed the English and Russian isolated Chromium scenarios with ten approved Slack-tab returns per run and repeated inactive ChatGPT navigations. These controls produced no AI or unapproved-switch flags. Deliberate foreground AI and other-tab transitions produced the expected separate reasons. In-page test input distinguished a copied selection from an external insertion. Some transitions produced an interruption depending on browser timing. An interruption is evaluated separately from the presence of a flag.

The foreground unit cases use supplied identities. The real dispatcher test uses a controlled sampler and a fixture model. PostgreSQL tests check policy matching, immutable totals, replay, lead visibility, observer privacy and expiry. These checks cannot qualify the Windows desktop sampler, real Teams and Zoom calls, physical clipboard tools or a company model. Never infer a false-positive rate for those environments from the isolated tests.

### Reproducible checks

- Run \`node --test extensions/verified-review/classifier.test.mjs\` from the repository root.
- In \`agent-client\`, run \`npx playwright test verified.spec.ts\` with Playwright Chromium installed. This loads the actual extension in an isolated profile. HTTPS pages and local API responses are fixtures. The tests use synthetic clipboard input and never send a prompt to a provider.
- Run \`dotnet test agent-spp/tests/Sensei.LocalAgent.Tests --filter "FullyQualifiedName~Verified_review|FullyQualifiedName~Foreground_rules|FullyQualifiedName~Deduction_is|FullyQualifiedName~Project_exceptions"\`. The command dispatcher uses a deterministic foreground source. No user desktop is monitored in the test.
- Run \`dotnet test backend/tests/Sensei.Api.IntegrationTests --filter FullyQualifiedName~WorkReport\` with the repository PostgreSQL fixture. Both clients retain their normal build and test commands.

## Product boundary

The assessment concerns understanding of the selected changes. AI may have written those changes. An agent may keep running tests, researching or developing another feature throughout the questionnaire. Ignore process starts, background traffic, notifications that do not take focus, unfocused tabs, background browser updates and Sensei's own model calls. Only a confirmed foreground change during an answering period, a relevant action in the questionnaire or a developer declaration can affect the attempt.

This extends [the experiment in #72](foreground-observation-adr.md) and revises the warning-only proposal in [#73](https://github.com/ksayron/SenseiPlusPlus/issues/73) for this mode. Keep the warning-only scope of existing reviews separate. Use a standard Windows account and an opt-in browser extension. No administrator service, global keyboard or clipboard history, screenshots, audio, meeting inspection, network interception, Git restriction or countdown.

## What we can reuse

| Existing behavior | Change for verified attempts |
| --- | --- |
| [Work review](../../agent-spp/src/Sensei.LocalAgent.Sync/CodeReviewService.cs) can prepare a questionnaire before the developer opens it. One review points to one saved quiz. | Keep preparation outside monitoring. Return only readiness metadata until explicit start. Keep an attempt list and a separate current attempt pointer for retakes. |
| [Agent operations](../../agent-spp/src/Sensei.LocalAgent.Cli/AgentOperations.cs) expose questions through review, list, get and recovery paths. | Enforce the same gate on the host for every path, including restored drafts, command receipts, bridge calls and additional windows. A hidden React panel alone leaves prompts exposed. |
| [Quiz service](../../agent-spp/src/Sensei.LocalAgent.Sync/CodeQuizService.cs) freezes graded answers, can generate changed cases after declared help and exposes feedback as soon as each answer is graded. | Collect an explicit per-answer declaration in [the agent](../../agent-client/src/main.tsx). Distinguish no response, no help reported and help reported. Withhold all criteria, scores and feedback until verification ends. |
| [Voice interviews](../../backend/src/Modules/Interviews/Sensei.Modules.Interviews.Application/InterviewService.cs) can insert a child question immediately. Human interviewers receive suggestions. The final processor can append up to three when enabled, but normal completion calls `RequestReview(false)`. | Reuse the parent link, single round, version checks and protection against duplicate work. Do not depend on an interview session, model runtime or an assumed final round. |
| [Interview assessment](../../backend/src/Modules/Interviews/Sensei.Modules.Interviews.Infrastructure/LocalInterviewRuntime.cs) grounds scored answers in a supplied excerpt, permits one short non-leading clarification for scores 1 or 2 out of 3 and suppresses further children. | Keep clarification for partial understanding separate from independent verification. A perfect answer can still require a fresh case. Keep the quiz's existing 0–1 scale. |
| [Assessment evidence](../../shared/Sensei.Client.Contracts/WorkKnowledgeContract.cs) already restricts assisted and previously exposed answers. | Only a real changed case can set `FreshCase`. Replace checks that infer freshness solely from a parent ID in both quiz and [report generation](../../agent-spp/src/Sensei.LocalAgent.Sync/CodeReportService.cs). |

## Attempt lifecycle

1. **Prepare.** Resolve technical findings and pin the staged fingerprint, project policy revision, model binding and review revision. Check permission readiness without sampling the current app or tab. Preflight the supported browser/profile, exception permissions, native observer and host connection. No observation during setup.
2. **Disclose and start.** Show the rules, actual exceptions, exact scoring rule, collection scope, report recipients and retake option before revealing any prompt. Allow withdrawal. Record the accepted policy version. Bind one answering window, review, attempt and active question. Arm the observer and take an initial snapshot before revealing the prompt. Show a persistent recording-state indicator with a stop action.
3. **Answer.** Keep one active prompt. Acknowledge navigation in the host before showing the next one. Attach events to the prompt visible when they occurred. Preserve prior flags when navigating, editing or resuming. If two prompts cannot be distinguished, retain attempt-level uncertainty without deducting from both. Save answers and declarations with revision checks.
4. **Use an approved tool.** Save the draft, hide the prompt and suspend answer input while the approved app or tab is focused. Keep the narrow foreground classifier running so a jump from that app into a disallowed one is still visible. Allow calls of any length. On return, restore the same draft and cursor without a deduction, extra question or restart. A meeting can continue in the background.
5. **Submit answers.** Atomically lock the batch, close its observation segment and hide its prompts. Drain events tagged to that segment. Reject stale replies from earlier segments. Do not monitor grading, model retries, report editing or time between rounds. Keep answers locked and feedback hidden during model retries.
6. **Verify.** Offer an explicit start for the follow-up segment under the same policy. Recheck readiness before showing questions. Repeat the answer and submit steps once. A later segment cannot erase a prior event or interruption.
7. **Finish.** Stop all sensors before showing feedback. Preview the exact flags, coverage, scores and recipient. Send only after confirmation, or start a fresh attempt. Closing, cancelling or losing the session stops capture and invalidates its lease. Loss of heartbeat must stop collection even if the UI never delivers a close event.

## Observation and exception rules

| Event during answering | Classification and consequence |
| --- | --- |
| Questionnaire, embedded source viewer or internal navigation | Allowed. Distinguish the actual bound tab/window from a second tab in the same browser. |
| Approved corporate messenger, meeting window or exact web origin | Allowed. Cover separate call windows and tenant-specific origins explicitly. Do not exempt an entire browser or all links opened from a messenger. |
| Recognized AI desktop app or focused AI site | Flag possible external AI access, including viewing an already open answer. No need to observe a new request. A settings page can also trigger this signal. |
| Confirmed different foreground app or tab outside the approved set | Flag a switch. Do not label an unknown destination as AI. A background tab opening without focus is ignored. |
| Notification, transient system dialog, focus loss without a resolved destination, or permission prompt | No automatic deduction. Exclude known system UI. Mark unresolved observation as a coverage gap when relevant. |
| Recognized copy within the review and paste back into it | Allow. Correlate with a short-lived per-attempt in-memory token where supported. Never persist copied text or its fingerprint in telemetry. |
| Copy or cut from the questionnaire | Count locally as context. Copy alone cannot establish external use. |
| Paste into an answer without verified internal provenance | Flag an unverified paste under the disclosed rule. Count insertions and characters only. A messenger exemption permits replying there, not importing answers. Never infer an AI source from a paste. |
| Extension disconnect, unsupported profile, observer failure, lock, ambiguous event boundary | Show interrupted or unavailable coverage. Preserve earlier observations. Missing coverage alone never incurs a misconduct deduction or produces a verified result. |

The agent combines the native window identity, connected browser window and active-tab identity with questionnaire visibility and focus. Browser focus loss alone cannot identify a destination. The extension should bind the review tab via a launch handshake, handle tab activation, navigation and window focus events locally, and reconcile against native foreground snapshots. The current [worker](../../extensions/foreground-spike/worker.js) sends a change notification and waits for resampling, which missed a [brief visit](foreground-observation-rapid-limit.json) even without an interruption. Test event capture before allowing deductions. Deduplicate a focus loss, AI site recognition and return as one excursion. Give recognized AI precedence over a generic switch. Never invent a minimum visit duration.

Use tab IDs for switching and narrow host permissions for recognized AI and approved sites. Request only supported origins. When an exception cannot be recognized, explain the missing permission before starting. Do not silently classify a possibly approved destination as disallowed. Resolve desktop exceptions by stable package or verified publisher and executable identity where available. Never rely on window title alone. An embedded assistant inside an allowed app, a second device or content visible without focus may escape observation.

Implementation references include [Chrome tabs](https://developer.chrome.com/docs/extensions/reference/api/tabs), [optional host permissions](https://developer.chrome.com/docs/extensions/develop/concepts/declare-permissions), [page visibility](https://developer.mozilla.org/en-US/docs/Web/API/Page_Visibility_API) and [paste events](https://developer.mozilla.org/en-US/docs/Web/API/Element/paste_event).

## Project policy

The project lead or organization manager edits exceptions. Reuse the authorization, version checks and history pattern from [project review rules](review-rules.md). Keep enforcement in structured settings separate from the model's instructions. Every new revision records editor, time, supported app identities and HTTPS origins, browser requirements, catalog version and scoring version. Resolve labels from the approved entries. Reject wildcards, a whole browser, known AI targets, duplicate or ambiguous rules and changes by developers. An explicit conflict must block saving instead of producing an invisible exception.

Show the effective list to the developer before each start and from the active questionnaire. Distinguish a desktop entry from its web version. Preflight every configured exception. A policy edit applies to the next attempt. Preserve the prior revision for reports and offline delivery. Access revocation still applies immediately. If required coverage is unavailable, offer setup or retry. A project that permits an ordinary review may also offer that path explicitly, without a verified label.

## Adaptive questions

Generate 1–7 primary questions based on the size and substance of the change. Reserve up to three slots within the [existing ten-question limit](../../shared/Sensei.Client.Contracts/CodeQuizContract.cs). No filler questions. One follow-up round, one child per primary, no grandchildren. Give each child its own criterion, parent ID and kind.

| Kind | When | What it can establish |
| --- | --- | --- |
| Fresh case | A confirmed flag or declared answer help, even on a perfect answer. Combine overlapping reasons. | Apply the same concept to a changed condition, failure or code change. Only an independently answered fresh case can restore credit or supply fresh knowledge evidence. |
| Clarification | A specific omission in an otherwise partial answer, when capacity remains. | Ask one short, non-leading question about that omission. Grade just the missing point. Use for feedback only in v1. |

Prioritize flagged questions by recoverable points, then declared help, then clarifications. Break ties by original position. If more than three require verification, explain which questions remain unverified and keep the retake available. An unasked question is never scored as a wrong answer. If a model call fails, resume the same locked batch or mark verification incomplete. Do not create a new flag or consume another slot on retry.

Use the selected source lines, original question, saved answer and criterion as untrusted input. Ask the model to identify the specific claim it is probing, change one meaningful condition and produce a new answer criterion. Keep observation and penalty data out of the grading prompt. Validate the parent, concept, code anchor, new condition, non-duplication and answer excerpt against saved data. Reject leading questions, repeated tasks and invalid references. Reuse the same operation ID on retry, discard late output from an obsolete revision and never reveal a parent explanation before its child is locked.

Example based on a worker using a dependency injection scope per batch:

- **Primary** — Why does the worker create a scope for each batch?
- **Clarification** — Which object disposes the database context when the batch fails?
- **Fresh case** — Two batches now run concurrently using one shared scope. Which operation can fail, and what would you change?

## Scoring and retakes

The agreed scoring unit is the affected primary question. Preserve its original technical score. Allow partial recovery through a fresh follow-up. The following percentages apply only after detector qualification. They express assessment policy and have no statistical interpretation as a probability of cheating.

Let `B` be the raw technical score on a 0–1 scale. Let `F` be the score on an eligible fresh child on the same scale. Use zero **recovery** when there is no eligible child, independently of whether it was incorrect, unavailable or never asked. Show that reason in the preview.

| Case | Credit for the primary question |
| --- | --- |
| No confirmed flag | `B` |
| One or more confirmed flags | `B × (0.25 + 0.50 × F)` |
| Primary unassessed | Remains unassessed. Exclude it from both means and show the assessed count. |

For a technically perfect answer the adjusted credit is 25% without recovery, 50% with a half-correct eligible fresh case and 75% with a fully correct one. Repeated switches, copy/paste correlations or several detectors on the same question never stack. A flag on a child affects only its parent group and disqualifies that child from recovery. A child must be fresh, unassisted, unexposed, unflagged and covered throughout its own answering period to qualify. A gap in an earlier segment remains visible on the attempt.

Average the same assessed primary questions for both totals. No child adds another denominator entry. Round only for display. For four fully correct answers, one flag yields 81.25% overall, or 93.75% after a perfect eligible fresh case. Show both totals and a line-by-line explanation. When none can be assessed, show no numeric result. A coverage gap by itself leaves technical credit intact and prevents a complete-coverage claim. Missing or declared help affects independent evidence eligibility separately from a detected event. A declaration alone does not incur a monitoring deduction.

Never feed a deduction into a topic estimate as a technical error. Exclude affected, interrupted, previously exposed or assisted answers from independent knowledge evidence. Keep the flag, declaration, exposure and coverage as separate fields. An eligible fresh case may supply its own evidence. Ensure all knowledge paths, including linked history and same-snapshot aggregation, respect exclusions without sending the monitoring record to Personal.

**Send with flags** freezes the exact preview after confirmation. **Retake with new questions** is available on any flagged or interrupted result, including scores above the current 75% retry threshold. It starts a separate attempt on the same pinned code and comparable concepts and difficulty. Revalidate access, staged source and current policy, disclose the rules again and generate new scenarios without repeating exposed prompts or answers. If the staged source changed, start a new review. Do not reuse the existing same-question `Retake` or saved-answer `Reassess` as independent verification.

Preserve previous local results and any already queued or sent report. Starting a retake never sends the previous attempt. Freeze the new attempt under its own ID, with a retake indicator and ordinal visible before sending. Do not carry forward the old flags or transmit unsent answers or activity. Reopening the review must select the intended attempt, including after a restart. One active attempt per developer and review. Replay of the same start request returns that attempt.

## Proposed pre-start disclosure

Render the actual approved list and percentages from the pinned policy. Keep existing disclosures about model processing and the reviewed source. Show this before any question, including on a retake. Require explicit start and provide a way back to the review.

**English**

> While you answer, Sensei++ checks which app or browser tab is in focus and counts copy and paste actions in the questionnaire. Background work is allowed. You can switch to {approved tools} for messages or calls.
>
> Switching to another unapproved app or tab, including an AI assistant, or pasting text we cannot identify as copied within this review flags the current question as suspicious. You lose 75% of the points earned on that question once. A fresh follow-up can restore up to 50% of the original points.
>
> If you send the report, your project lead will see the flags, monitoring gaps and both scores. You can review the result or retake the questionnaire before sending.

**Русский**

> Пока вы отвечаете, Sensei++ определяет активное приложение или вкладку и считает операции копирования и вставки в опросе. Фоновые задачи можно не останавливать. Для переписки и звонков разрешены {список разрешённых приложений и сайтов}.
>
> Переход в другое приложение или вкладку вне списка, в том числе к ИИ-помощнику, будет отмечен как подозрительное действие. Такая же отметка появится, если при вставке не удастся подтвердить, что текст скопирован в этой проверке. За вопрос с отметкой вы потеряете 75% набранных за него баллов. Повторные действия по этому вопросу не увеличат вычет. Дополнительное задание позволит вернуть до 50% исходных баллов.
>
> Если вы отправите отчёт, руководитель проекта увидит отметки, перерывы в наблюдении и обе оценки. До отправки можно проверить результат или пройти опрос заново.

Use an explicit empty-list variant when no external tools are approved. On a confirmed event, show the reason and affected question immediately. Show a different status for an interruption. Never display an allegation of cheating. Avoid exposing the monitoring warning during an approved call or penalizing a switch caused by Sensei's own UI.

## Engineering work in delivery order

1. **Policy and deterministic rules.** Add versioned project settings, exception validation, role checks and history. Implement one pure scoring function in the shared contracts with fixed precision and test vectors. Cover version changes, repeated events, null grades, partial recovery, more than three flags and flags on children. Gate the mode by project. Existing clients and schemas remain readable, but cannot assert verified status.
2. **Measurement before penalties.** Extract a standard-user observer from the [Windows prototype](../../agent-spp/tools/Sensei.ForegroundSpike) and improve the [extension](../../extensions/foreground-spike). Build a replayable test harness for bound tab identification, native/browser correlation, approved app transitions and paste provenance. Run the matrix below without affecting scores. Only enable a rule for combinations of OS, browser and permissions validated in the pilot. Unsupported cases show missing coverage.
3. **Attempt coordination.** Add prepare, begin, question activation, submit segment, resume, stop and fresh-retake commands to the [agent host](../../agent-spp/src/Sensei.LocalAgent.Cli/LocalAgentWebHost.cs) and dispatcher. Store attempt ID, policy revision, segment ID, question ID, event sequence and monotonic timing locally. A single owner coordinates native/browser events independently of long model requests. Persist minimal aggregates with the answer revision. Handle duplicate commands and browser reconnects. A crashed or abandoned segment stays interrupted after restart. Preserve the original attempt on every recovery path.
4. **Agent experience.** Wire the [review panel](../../agent-client/src/CodeReviewPanel.tsx) and questionnaire to the preflight, bilingual notice, clear monitoring state, draft restoration, per-question declarations and immediate event explanation. Count committed paste insertions inside answer fields once. Ignore cancelled input, autofill on restoration, IME composition, ordinary typing and accessibility actions that produce no paste. Use no global clipboard reader. Keep the source viewer available inside the bound page. Verify English and Russian on desktop and narrow screens.
5. **Adaptive assessment.** Add `FollowupKind`, an explicit primary ID, reason and eligibility to the quiz model. Give verified sessions a two-step grading state so originals cannot be edited or revealed during verification. Reuse existing changed-case generation and enforce the new question budget in the service, including compact generation and retries. Use host-calculated totals for the result, preview and retake controls. Remove the local arithmetic mean over all questions for this mode only.
6. **Work reports.** Extend the [report contract](../../shared/Sensei.Client.Contracts/ReportCardContract.cs) with a version 3 reviewed payload. Update [server ingestion](../../backend/src/Sensei.Host/Reports/WorkReportEndpoints.cs), storage, owner preview, delivery queue and [lead reader](../../client/src/work/ReportReader.tsx). Preserve external context verification and version 1/2 compatibility. Recompute adjusted totals server-side from the pinned policy and supplied technical results. Reject invalid parent links, duplicate children, mismatched policy, contradictory coverage or edited totals. Freeze all attributes in the digest before confirmation. Retries resend the identical payload. Never silently downgrade verified attempts.
7. **Pilot and release.** Run existing agent, API, extension and both client test suites. Record real-device measurements by scenario, review false flags with the pilot group and calibrate the proposed deduction separately from detector accuracy. Require no deductions in the approved/background/control cases in the release matrix. Publish measured misses and coverage gaps for the supported configuration. Leave any unreliable category in observation-only mode with matching disclosure until retested. Roll back by disabling new verified starts while preserving old receipts and queued reports.

### Report and privacy boundary

The review owner and authorized lead see the same reason categories by question, declared help, coverage by segment, follow-up eligibility, raw and adjusted credit, policy revision, supported sensor scope and retake ordinal. Include a short optional developer explanation separately from immutable facts. The observer role keeps its current limited projection. Keep question-level integrity details under the [existing Work report detail retention](../48-report-cards.md), including expiry and purge tests. Store only minimal attempt-level status with the report header. Explicitly preview recipients and fields before sending.

Do not upload a raw activity timeline, app paths, browsing history, titles, clipboard contents, chat participants or meeting data. Keep event correlation in memory and erase it at segment completion. Persist only the protected summary necessary for recovery and preview. The answer itself still follows ordinary Work answer processing. Keep telemetry out of prompts, logs, editable summaries, Personal transfers and observer responses.

The host can report what its sensors observed. A person controlling the device may interrupt or tamper with that observation. Server recomputation verifies the scoring rule on the submitted facts. It cannot authenticate local attention or independently prove authorship. If the product later requires auditable attempt history across devices, add server-issued attempts with separate disclosure of what is registered before the developer chooses to send a report.

### Acceptance matrix

| Scenario | Required result |
| --- | --- |
| Background Codex job, streaming response in an unfocused tab, model call by Sensei, or a notification that never takes focus | No flag, deduction or new question. |
| Developer replies in approved Teams, joins a separate allowed meeting window, speaks for an hour and resumes | Same draft, no timer, no flag, no loss of credit. |
| Teams opens a link in a new inactive tab, then the user selects it | No flag until selection. Classify the selected destination independently. |
| Same browser switches from the questionnaire to an unapproved tab, focused ChatGPT tab or approved web messenger | Generic switch, possible AI or allowed respectively. Never treat the entire browser as approved. |
| AI app foregrounded and a pasted answer follows on return | Both reason categories on one question, one deduction, at most one fresh case. No prompt or clipboard content in telemetry. |
| Accepted internal copy, external paste, cancelled paste, translated input method, screen reader and permission pop-up | Only the actual unrecognized paste incurs a paste flag. Validate supported internal copy round trips before enabling the rule. |
| Fast switching, navigation across origins within one tab, second profile, incognito, multi-monitor, browser crash or extension revocation | Measure misses and false signals separately. No guessed destination. Never convert unsupported or interrupted observation into complete coverage. |
| Grade request times out, restarts or returns late after a retake | Original answers remain locked. No duplicate child, no early feedback and no cross-attempt event. |
| Seven primaries and four flagged answers | At most three children and ten questions in all. Show the unrecovered question and retake choice. |
| Perfect score with a flag, followed by a full retake and a temporary loss of Work access | Both send and retake available. Distinct attempt IDs, fresh prompts and no overwritten results. Only an explicitly confirmed report queues. |
| Direct get/list, second window, stale policy, replayed submission, observer read, Personal transfer and expired detail | No prompt before start, forged verified label, recalculated history, duplicate submission or unauthorized monitoring data. |
