# Foreground observation spike — issue 72

This isolated Windows tool evaluates **recognized AI apps/sites becoming foreground**.
It does not detect requests, reading, answer authorship or cheating. It does not connect
to the Sensei API or modify product reports. Issue 73 remains a separate decision.

The accepted scope is [recorded in the ADR](../../../docs/b2b/foreground-observation-adr.md).
Use a standard Windows account in the current interactive desktop. The capture process
refuses an elevated token. The .NET 10 Windows desktop runtime/SDK is required.

## Build and start

From the repository root, in PowerShell 7:

```powershell
./scripts/Prepare-ForegroundSpike.ps1 -Action Register -Browser Chrome
& ./agent-spp/tools/Sensei.ForegroundSpike/bin/Release/net10.0-windows/Sensei.ForegroundSpike.exe
```

For Edge, register with `-Browser Edge`. Registration writes **only** the named
`com.sensei.foreground_spike` native-messaging host under HKCU. An existing registration
owned by another installation is refused. It neither enables browser developer mode nor
changes browser policies. No service, driver, firewall, proxy or system certificate is installed.

Load `.local/foreground-spike/extension` as an unpacked extension in the selected
browser/profile. Its stable ID is `idfjiabcflihcbmdeaieannhhinhfopj`.
Click the extension action to reconnect if the observer was started after the browser.
Only the four declared AI origins and native messaging are permitted; there is no broad
`tabs`, content-script, screenshot or request-interception permission.

The visible experiment window has equivalent English/Russian controls (`--ru`):

1. Start a **new attempt** to create a separate run.
2. **Start observation** for an answering segment. Check that a browser is connected.
3. **Submit and stop** ends the segment. Starting again retains that attempt's earlier signal
   and coverage interruption, as a follow-up segment.
4. **Finish attempt** seals the run. A later new attempt does not edit the earlier log.

Observation is stopped initially. Closing the window stops the hooks and records an
interruption if a segment was still active. The extension badge says `ON` only while the
native observer requests active samples. A missing extension is a coverage gap, not a
clean result. An old signal is never removed by a later disconnect.

## Recognition and provenance

`catalog.json` contains explicit HTTPS host/path rules and native executable/product
rules. Version metadata is a heuristic, not a tamper-resistant identity. The initial
native rules include `ChatGPT.exe` with product `ChatGPT` or `Codex`, and `claude.exe`
with product `Claude`. CLI `codex.exe`, VS Code, terminal hosts and generic window
titles are not recognized. Rules being present does not mean those apps were tested.

The extension classifies permitted URLs **in memory** and sends a bounded site ID.
The host requests fresh nonce/epoch-bound snapshots, checks the actual foreground PID
and window, and rejects an out-of-date response or a reply older than 750 ms. The
750 ms transport deadline and 1500 ms heartbeat are coverage safeguards, not assignment
timers or minimum time spent on an AI app. There is no dwell-time exemption.

The native sensor uses out-of-context WinEvent hooks and an initial snapshot. Native
event times are checked against segment start. A timestamp tie uses a fresh
current-window snapshot, never an unmatched queued window. A mismatch is marked uncertain.
Browser clocks are not equated with
Windows clocks. Events carry launch/run/segment identities and a host sequence.

Local `events.jsonl` stores only these identities, a bounded event/tool/site code,
host-relative time and sensor/catalog versions. It omits executable paths, URLs, titles,
prompts, responses and page content. The default output is a new directory under
`%LOCALAPPDATA%/SenseiForegroundSpike`; `--output PATH` chooses a new isolated output
directory. An existing `events.jsonl` is never overwritten. No log is uploaded.

## Verify

```powershell
dotnet build agent-spp/tools/Sensei.ForegroundSpike/Sensei.ForegroundSpike.csproj -c Release
dotnet ./agent-spp/tools/Sensei.ForegroundSpike/bin/Release/net10.0-windows/Sensei.ForegroundSpike.dll --self-test
node --test extensions/foreground-spike/classifier.test.mjs
```

The 14 C# cases are **synthetic state/protocol fixtures**, including cross-run and
cross-segment stale messages, focus races, delayed replies, permission loss and signal
retention. The 6 Node cases verify URL boundaries, browser snapshot semantics and no
window/tab identity reads while stopped.

For real interactive measurements, first prepare/register the Chrome host and install
the existing agent-client Playwright dependencies and its Chromium runtime. Choose a
running dedicated AI desktop app by PID, without generating a new answer. Stop manual
input during this bounded run; the actuator changes foreground focus.

```powershell
node agent-client/node_modules/playwright/cli.js install chromium
node scripts/Verify-ForegroundSpike.cjs --native-pid=PID
```

`--smoke` runs one cycle per basic case. The full run uses 10 cycles per normal
positive/negative case plus rapid-switch, initial-snapshot and lifecycle/interruption cases. It opens a
visible observer and ordinary-window fixture, uses a fresh isolated Chromium profile,
and visits the ChatGPT landing page without signing in or sending a prompt. It closes
only the processes/profile it created. It restores the selected AI app's focus afterward.
The ordinary native window is a **controlled fixture**, not evidence of testing every
real editor/terminal. Product questionnaire integration and synthetic stale-message
tests are explicitly separate from real OS/browser results.

The harness reports detection and coverage separately. A check can detect the expected
AI app while recording a real coverage interruption; `passed` must not be interpreted
as continuous monitoring. The final run's counts and limitation are in the ADR.

Create a sanitized aggregate from a local measurement directory:

```powershell
node scripts/Report-ForegroundSpike.cjs MEASUREMENT_DIRECTORY OUTPUT_JSON
dotnet ./agent-spp/tools/Sensei.ForegroundSpike/bin/Release/net10.0-windows/Sensei.ForegroundSpike.dll --summarize PATH_TO_EVENTS_JSONL
```

The reducer treats a run without a finish record as interrupted. Report generation
checks the event field allowlist and bounded tool IDs before writing aggregate counts
and source hashes. It does not export the raw run IDs, event timeline or local paths.

`--test-control` exposes a same-user named-pipe control channel **only for this harness**;
it is off in normal interactive runs. Neither this prototype nor that pipe protects
against deliberate tampering by the same Windows user. The foreground actuator sends
a synthetic Alt press to request focus; it does not record keys. Failed focus actions
are failed/unusable measurements, not successful detections.

## Remove

Stop the observer, remove the unpacked extension from each test profile, then run:

```powershell
./scripts/Prepare-ForegroundSpike.ps1 -Action Unregister -Browser Chrome
# Use -Browser Edge too if it was registered separately.
```

The command removes only this installation's exact HKCU registration. Delete the
explicit experiment output directory and its isolated browser profile when its local
measurement log is no longer needed. Deletion does not touch production agent state.
