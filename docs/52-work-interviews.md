# Work candidate interviews

Work accounts with an Observer or Lead project assignment, or Organization Manager access, can conduct video interviews with invited candidates. Developer-only Work accounts have no Interviews tab and cannot use the authenticated interview APIs. There is no new organization or project role.

## Conduct an interview

1. Open **Interviews** in the Work account and prepare an interview using the existing role/stack, topics, or vacancy setup. Work offers the video format only.
2. Create a candidate invitation. The candidate opens the **Join as candidate** link without registering. The existing single-use invitation lasts 15 minutes; joined access lasts up to two hours and ends with completion, cancellation, replacement, or revocation.
3. Connect both participants to the room and enable their devices. The Work interviewer initiates the call. The interviewer sees the question guide, criteria, explanations, private AI suggestions, and an observations field. The candidate can answer by text or microphone; interviewer speech is recorded separately and is not submitted as a candidate answer.
4. The interviewer pauses, resumes, ends, or completes the interview. Completion marks unanswered questions as skipped and uses the existing final assessment process. Saved transcripts, observations, and results are accessible only to the creating Work account.

AI assistance remains optional. A model failure does not remove saved answers; the existing retry controls remain available. Results are AI feedback on the answers and do not certify professional qualification or change knowledge estimates.

## Access and persistence

The server determines the owner role from the authenticated account and its current organization authority. A persisted `owner_is_interviewer` flag identifies Work sessions; clients cannot choose it in a create request. Existing sessions default to the Personal owner-as-candidate behavior. The migration is `WorkInterviewParticipants`.

Shared interview components map owner and guest capabilities to participant roles. The Work owner is the interviewer and its guest is the candidate; Personal retains owner-as-candidate and guest-as-interviewer. Guest candidate responses exclude private criteria, observations, and live feedback. Only candidate answers request assessment, including canonical audio uploads and idempotent audio replays.

Every owner request checks current authority. Guest access and room signaling also validate the creating account's current eligibility. Losing the eligible Work role or account access ends permission to use the interview; room authorization checks close invalid participant connections. Other observers, leads, managers, and linked Personal accounts do not inherit access to saved interviews.

Personal interview setup, video invitations, written and AI voice modes, saved history, and learning recommendations retain their existing behavior. Work does not import Personal activity or expose Personal learning recommendations. Models, question selection, inference adapters, speech processing, and the assessment processor remain unchanged.

## Connection scope

This is a functionality transfer. It preserves the existing WebRTC transport and local demonstration boundary described in [Local mock interviews](36-mock-interviews.md). Remote connectivity, NAT traversal, hosting, and relay infrastructure are separate work. Audio and video recordings are not persisted; saved artifacts are text and AI feedback.

## Verification

Targeted integration coverage uses a real PostgreSQL database with deterministic, explicitly labeled AI and speech fixtures. It checks Lead, Observer, Manager, developer and unassigned access; video-only creation; guest permissions; typed and transcribed candidate answers; interviewer speech; private guidance; same-company ownership isolation; role removal; final review and guest revocation. Existing Personal interview cases remain in the same suite.

Browser coverage uses API fixtures for Work and Personal flows in English and Russian on desktop, tablet, and phone. It checks setup, candidate invitations, private guidance, observations, typed candidate answers, results, guest expiry, and developer redirects. Existing generated-media WebRTC and AI-call cases remain separate from physical-device and real-model verification.

Verification on 2026-12-08 covered all 18 interview integration cases plus the real-cookie Work/Personal boundary case, 23 interview unit tests, four architecture checks, and 68 client unit tests including the copy guard. The browser suite passed 29 scenarios with four existing duplicate media cases skipped; the final Work/candidate reruns also passed. Client lint and production build passed, and EF reported no pending model changes after generating the migration. The visual reviewer returned **ship** for the inspected extension; see [visual verification](ui/interviews-design-verification.md).

The migration was tested on isolated PostgreSQL. The existing local database was left unchanged because it also has a pending migration from separate work in the checkout. Apply the pending migrations through the existing local update workflow when updating that application database.
