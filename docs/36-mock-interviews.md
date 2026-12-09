# Local mock interviews

Work accounts also offer the video interview with reversed participant roles: the signed-in observer, lead, or organization manager conducts the interview, and the invited guest is the candidate. Saved results belong only to the creating Work account. See [Work candidate interviews](52-work-interviews.md) for access, ownership, and verification. The Personal flows below remain available.

## Scope and architecture

The web client offers written exams, an AI voice interview, and a video interview with an invited person. Setup accepts a role/stack, selected topics, or a pasted vacancy, plus junior/middle/senior difficulty and English/Russian. The first reviewed question pack covers C#/.NET, async, collections, DI, SQL, HTTP and testing. Unsupported targets fail explicitly. This is a prepared plan with bounded AI clarification, rather than unrestricted question generation.

Interview business rules remain inside the modular monolith:

```mermaid
flowchart LR
  Browser[Candidate / guest browser] --> Host[Sensei.Host: Interviews API and SignalR]
  Host --> Application[Interviews application and domain]
  Application --> DB[(Existing PostgreSQL: interviews schema)]
  Application --> Adapters[Replaceable local inference adapters]
  Adapters --> LLM[llama.cpp: Qwen3]
  Adapters --> STT[whisper.cpp: multilingual Whisper]
  Adapters --> TTS[Persistent Piper voice worker]
  Browser <-->|WebRTC host candidates, one PC| Guest[Other isolated browser session]
```

The four Interviews projects follow Domain → Application → Infrastructure/API layering. Inference processes own no business data, accounts, interview state or database. `Sensei.Host` composes a read-only learning-resource adapter: completed practice can suggest available published topics without writing knowledge evidence. No additional application backend, message broker, video hosting, account service, paid API or public signaling service is required.

The HTTP model, transcription and speech ports are separate. Their default loopback addresses are `8091`, `8092`, `8093`. Configure `Interviews__LanguageModelUrl`, `Interviews__TranscriptionUrl`, `Interviews__SpeechUrl` to replace a runtime with a compatible local implementation. Public endpoints and HTTP redirects are rejected in this local-demo configuration.

## Prepare and launch

Prerequisites: the existing local app/PostgreSQL setup, .NET 10, project Node 24, Python with venv support, PowerShell 7.1+. The assets already prepared on this machine can be reused. Nothing downloads when starting an interview or running the measurement tool.

```powershell
# Only when assets are missing; resumable downloads with publisher size/hash checks.
./scripts/Prepare-InterviewRuntime.ps1 -Profile Cpu

# Keep inference stopped during large parallel builds/tests on a 16 GB laptop.
dotnet build backend/src/Sensei.Host -c Release
./scripts/Start-Local.ps1 -Service Migrate

# Starts hidden, loopback-only model processes and records only its own process IDs.
./scripts/Start-InterviewRuntime.ps1 -Profile Cpu

# Separate terminals, using the project's existing .env and authentication setup.
./scripts/Start-Local.ps1 -Service Backend
./scripts/Start-Local.ps1 -Service Client

# Stop only recorded inference processes (PID, executable and start time checked).
./scripts/Start-InterviewRuntime.ps1 -Stop
```

Open the normal web app and choose **Interviews**. Use localhost or the existing trusted local HTTPS configuration for microphone/camera access. The candidate signs in normally; no new demo account or password is embedded in the feature. Expand **Local interview services** to inspect readiness. Start the runtimes before submitting answers for AI assessment. Written drafts remain usable while models are offline.

The CPU profile uses Qwen3-4B Q4_K_M, multilingual Whisper base, and Piper lessac/ruslan medium voices. The prospective stronger-PC profile can be prepared separately:

```powershell
./scripts/Prepare-InterviewRuntime.ps1 -Profile Gpu -SpeechModel Small
./scripts/Start-InterviewRuntime.ps1 -Profile Gpu
```

The GPU profile selects a pinned Windows CUDA llama.cpp runtime and its matching CUDA runtime archive, with Qwen3-8B Q4_K_M. CPU/GPU llama binaries extract into separate directories. The initial CPU layout remains supported. Whisper and Piper still use CPU in this profile. Install a compatible NVIDIA driver on that PC; GPU speed, memory headroom and end-to-end latency must be measured there. Set `Interviews__Profile=Gpu` in the backend environment if you want the API health label to identify that profile.

For a higher-capacity speech recognizer without changing the CPU language model, run `./scripts/Prepare-InterviewRuntime.ps1 -Profile Cpu -SpeechModel Small -ModelsOnly`. This leaves the extra download to the operator and selects multilingual Whisper small in the next launch. It is an unmeasured alternative for the mixed Russian/English recognition errors observed with base, not a guarantee of the quality or latency target. Existing base assets remain intact.

Models and executables live under ignored `.local/interviews/`, alongside manifests, local process logs and optional probe reports. These multi-gigabyte assets are not repository files.

## Conduct an interview

**Written exam:** prepare a session, write answers, save drafts, and explicitly skip questions you cannot answer. Hints and pauses are available on request and appear in the review. Submit all answers for deferred feedback. The first round can add at most three clarification questions, one per original question; completing that follow-up round ends the exam. A failed model request preserves saved answers and exposes a retry action.

**AI voice:** choose **Start AI call**. The question is synthesized locally, then the microphone listens. A short pause sends a bounded speech segment for transcription and assessment. After assessment, the next prepared question or one clarification is spoken. Use stop/interrupt, pause, hint, skip, or typed answers as needed. The transcript shows what recognition produced; technical terms may be misrecognized, especially mixed Russian/English identifiers. Finish explicitly to save a final review. The microphone stops while an AI answer assessment is pending, on pause, on stop, or when leaving the call.

**Human video:** the candidate creates an invitation and opens it in an isolated/private browser session on the same PC. The friend selects **Join as interviewer**, without registering. Both participants connect to the room and enable their devices; the candidate initiates the call. Sound begins muted to prevent one-PC echo; enable it deliberately with headphones if needed. Hang up stops local tracks and signals the other participant. Reconnect/enable devices to start another call.

The friend sees the question plan, assessment criteria, plain-language explanations and private AI suggestions based on candidate answer text. They choose when to move between questions and which suggestions to use. They can record concrete observations for the final review. Candidate views hide these private assessment details until completion. For same-PC speech capture, use independent inputs or controlled turns: the candidate enables answer transcription; the friend enables interviewer transcription only when speaking. This release does not attempt speaker diarization of a shared microphone.

The candidate controls completion, cancellation and guest revocation. Video uses actual browser WebRTC with empty ICE server configuration, sufficient for the chosen one-PC demo. Cross-device networks, NAT traversal, public hosting, TURN and reconnect recovery across devices are outside this release's acceptance scope.

## Saved data and access

- Only the candidate can open saved interview history, transcript, technical feedback, requested-support review and human observations. Practice does not change knowledge scores.
- Live guests receive a single-use, 15-minute invitation exchanged for a separate two-hour session capability. Only hashes are persisted. The invitation is in the URL fragment and is removed after joining. The joined token is stored in that guest tab's session storage, never in a server-rendered URL or room query string.
- Completion, cancellation, deletion, replacement invitation and revocation invalidate guest access. Open guest hub connections are reauthorized and closed on expiry/revocation. A transient server outage is displayed separately from expired access.
- Browser microphone chunks are canonical mono 16 kHz/16-bit PCM WAV, at most 16 seconds / 512044 bytes. Speech processing uses memory buffers; audio/video recordings are not persisted. The final stored artifacts are text and feedback.
- Mutations use existing antiforgery protection and version preconditions. Audio has its own bounded transport outside the buffered JSON middleware, manual antiforgery validation, and operation receipts bound to audio digest, question and caller role. Replays do not retranscribe. Stale inference results cannot overwrite newer interview state.
- Delete removes the interview and its dependent questions, turns, feedback, receipts and guest grants. Existing backup/recovery model registration includes Interviews; owner deletion cascades to interview records.

Technical scores are AI suggestions tied to verbatim answer excerpts. The model selects an excerpt index; the server copies the corresponding original text. An invalid evidence selection causes an unassessed result rather than an invented quote or score. Follow-up answers are assessed against the clarification asked, using the original rubric as reference context. Feedback never claims to infer anxiety, emotion, personality or body language. Communication review uses explicit support requests and labeled human observations; it offers practice actions, without a psychological score.

## Validation and performance

Implementation checks on 2026-11-29: backend build passed without warnings; 89 unit tests, 4 architecture tests, 130 API integration cases passed. After subsequent interview-specific refinements, the 10 interview API cases passed again. Backup checks passed 12 cases with 6 environment-dependent cases skipped. Client lint/build and 42 unit tests passed; interview browser scenarios passed 14 cases with 4 intentionally skipped tablet/phone duplicates of the desktop media lifecycle scenarios. EF reported no pending model changes. The finish reviewer scored the Russian mobile action-wrapping correction resolved; see [Sky extension verification](ui/interviews-design-verification.md) for its exact scope.

The final installed-model smoke report (`.local/interviews/probe-final.json`, two synthetic samples) completed the entire component pipeline: English recognition 0.82s, useful assessment 10.38s, playable reply 10.55s; Russian recognition 0.97s, assessment 57.25s, playable reply 57.52s. These are two observations, not a reliable p95 or a human-speech quality qualification. English recognition changed “callers” to “colors”; mixed-language identifiers in Russian also require inspection. The model's judgment and suggested follow-up are fallible even when the evidence quotation is exact.

Automated tests are separate from real model evaluation. API tests use a clearly labeled deterministic assessment fixture and a PostgreSQL database; browser UI tests use labeled API fixtures. The WebRTC browser scenario exchanges real generated media tracks between isolated contexts over fixture signaling; hub authorization, revocation and native SignalR frames are tested separately against the actual backend. These checks do not certify physical microphone/camera quality.

```powershell
dotnet test backend/tests/Sensei.UnitTests
dotnet test backend/tests/Sensei.ArchitectureTests
dotnet test backend/tests/Sensei.Api.IntegrationTests --filter FullyQualifiedName~InterviewIntegrationTests
cd client
npm run lint
npm run build
npx vitest run src/interviews/audio.test.ts
npx playwright test --config playwright.ui.config.ts e2e-ui/interviews.spec.ts --workers 2
```

For actual local inference, stop build/browser test workloads and start the runtimes, then:

```powershell
./scripts/Measure-InterviewRuntime.ps1          # English and Russian smoke probe
./scripts/Measure-InterviewRuntime.ps1 -Full    # 20 samples per language
# Optional: replace synthetic speech with consented canonical PCM WAV inputs en-01.wav … ru-20.wav.
./scripts/Measure-InterviewRuntime.ps1 -Full -WavDirectory 'D:\InterviewPilotWavs'
```

The report `.local/interviews/probe.json` identifies synthetic/provided speech, recognized text, exact-evidence judgments and component latencies. It does not mark full acceptance complete. Synthetic speech and a successful HTTP response are insufficient evidence of speech recognition quality.

Before a final demonstration, use representative **human** English/Russian answers and manually check technical terms and assessment judgments. Measure from speech end through browser VAD, transcription, application persistence/polling and the first useful hint / first playable reply. The intended feasibility target is 95% within 8 seconds and at least 90% reviewed technical terms recognized correctly. The present laptop's initial CPU smoke probe completed both languages but exceeded the latency target; the stronger-PC target is not yet verified. Do not present that target as measured performance.

Rehearse: written exam and bounded followups; voice call, interruption and requested help; invited nontechnical friend with private guidance; pause/resume; unavailable model and retry; revoked/expired invitation; candidate-only final review; deletion; both languages. Confirm no recording files are produced and no knowledge scores change. On a constrained laptop, inference and eight parallel browser workers can exhaust memory; run checks with two workers and keep models stopped during builds.

## Runtime provenance and licenses

The preparation script pins llama.cpp `b12835`, whisper.cpp `b5907`, Qwen3 GGUFs and voice-worker dependencies; manifests capture resolved publisher hashes/sizes and source URLs. Consult [llama.cpp](https://github.com/ggml-org/llama.cpp), [whisper.cpp](https://github.com/ggml-org/whisper.cpp), [Qwen3-4B-GGUF](https://huggingface.co/Qwen/Qwen3-4B-GGUF), and [Piper](https://github.com/OHF-Voice/piper1-gpl) for their upstream terms.

Voice model cards are downloaded beside each voice. Ruslan identifies its dataset as [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/) and states that it was fine-tuned from lessac. Lessac points to its [dataset license](https://www.cstr.ed.ac.uk/projects/blizzard/2013/lessac_blizzard2013/license.html). These are local academic-demo assets, not a claim of unrestricted commercial redistribution. Recheck voice/model and runtime licenses before bundling or distributing binaries; replace the speech adapter/voice if the intended distribution requires different terms.
