# ADR 72: foreground observation of recognized AI apps and sites

**Date:** 8 December 2026. **Scope:** the bounded investigation in issue #72.
**Decision:** foreground recognition is feasible on the measured standard-user Windows
desktop, but a brief browser visit was missed during the investigation. Keep #73
product integration deferred until that reliability tradeoff is accepted or a stronger
browser event mechanism is measured. Signal and coverage must remain independent.
Product warnings, report contracts and lead-facing attributes are **not implemented**
by this spike.

## Accepted behavior

An AI site in the focused browser tab, or a recognized dedicated AI desktop app
becoming foreground, is a possible-help signal. It includes opening an earlier answer
without making a new request. Background parallel AI work alone is irrelevant.

Only explicitly recognized AI apps/sites qualify. Ordinary editors, terminals,
documentation and other sites remain unflagged. The user chose dedicated AI apps and
websites as the first scope; embedded IDE/terminal assistants are excluded. No network
observation, prompt/page-content reading, screenshots, key tracking, penalties,
assignment countdown or Git intervention is part of the mechanism.

## Mechanism and installation

The isolated [.NET tool](../../agent-spp/tools/Sensei.ForegroundSpike/README.md)
uses an out-of-context Windows foreground hook, an initial snapshot and executable/
product recognition. Windows documents
[foreground events](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwineventhook)
and [window-to-process identity](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowthreadprocessid).
The capture process refuses an administrator token. There is no injected DLL or
privileged service. Executable/product metadata is a heuristic, not tamper-resistant
proof of identity.

The [opt-in extension](../../extensions/foreground-spike/manifest.json) combines
[browser window focus](https://developer.chrome.com/docs/extensions/reference/api/windows)
with the [selected tab](https://developer.chrome.com/docs/extensions/reference/api/tabs).
It requests only native messaging and the declared AI site origins. It sends a bounded
site ID, never a URL, title or page body. A selected tab in an unfocused browser window
does not qualify. Stopped observation performs permission-readiness checks without
reading window or tab identities.

[Per-user native messaging](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging)
connects the extension to the visible observer over a current-user-only named pipe.
The setup script creates only this tool's HKCU host registration and refuses another
installation's registration. Browser policy may still prevent installation. The
browser native host can be launched indirectly through a Windows command process;
the bridge resolves a bounded browser ancestor rather than assuming its direct parent
is the browser. No ambient browser profile or existing extension is modified by the
measurement harness.

## Attempt boundaries, stale events and unavailable coverage

The prototype reference lifecycle is explicit begin → answering → submit/stop.
Follow-up answering creates another explicit segment within the same run. Earlier
signals and interruptions remain latched. A new full attempt has another run ID and
does not rewrite the old record. Reassessment of exposed saved answers is not a new
independent attempt. These reference cases use a harness; the existing product's
generation/grading/submission flow is not wired to the observer yet.

Each event carries launch/run/segment identities, a sequence, bounded event/tool/site
codes, host-relative timing and sensor/catalog versions. Browser snapshots use a fresh
epoch and nonce. The host checks the current foreground process/window and rejects
stale or ambiguous replies. The 750 ms reply deadline and 1500 ms heartbeat identify
coverage failures; they do not excuse brief AI visits or limit assignment duration.
Browser event clocks are not treated as having the host clock's origin.

**Signal and coverage are independent.** A recognized event remains present after a
disconnect. Extension loss, stale/ambiguous snapshots, unavailable native identity or
desktop, and host exit cannot become a clean result. An unfinished log after a crash
is treated as interrupted by `--summarize`; host restart creates a new launch, rather
than pretending to reconstruct observations from the stopped process.

## Device evidence

The [sanitized measurement report](foreground-observation-measurements.json) records
the final environment, per-case counts, timings and source hashes. Raw local event
logs and isolated browser profiles are kept outside source control under
`.local/foreground-spike`. Their identifiers and relative times are sufficient to
reproduce the aggregation; full URLs, executable paths, titles and page content are
absent from the sensor log.

The tested native target was the installed **Codex desktop package 26.1201.5006.0**,
whose foreground executable is `ChatGPT.exe`, product `Codex`, executable version
158.0.8127.108. This is distinct from the `codex.exe` CLI, which is not recognized.
The browser target was **ChatGPT's live landing page**, without login or prompt
submission, in one isolated Chrome for Testing 159.0.8154.6 profile. Windows reported
10.0.26300.0, one monitor and a non-elevated token.

The full measurement performed **76 checks**: 10 native positives, 10 native background
negatives, 10 browser positives, 10 ordinary-tab negatives, 10 unfocused-AI-tab
negatives, 8 rapid-switch cases, 3 initial browser snapshots, 9 follow-up/new-attempt
checks, and 6 disconnect/missing-browser checks. Recognition and required failure
handling are reported separately from rapid-switch misses and coverage gaps in the
JSON report; designated normal negative cases produced no false AI signals.

| Final normal cases | Recognition result | Runs with a coverage gap |
| --- | --- | --- |
| Dedicated AI app foreground | 10/10 detected | 1/10 |
| AI site in focused browser | 10/10 detected | 7/10 |
| Ordinary browser tab | 0/10 false AI signals | 3/10 |
| Background native app and unfocused AI tab | 0/20 false AI signals | 0/20 |

These gaps are a material reason to defer product integration. The 76-check harness
score measures expected recognition and explicit failure handling; it is not a
continuous-coverage accuracy score.

Verification runs also recorded brief native lookup/boundary or browser-snapshot
uncertainty before a successful recognition. These remain explicit coverage
interruptions. Detection success is not a claim of uninterrupted coverage. The tool
does not suppress gaps using a hidden grace period. Native events tied to the segment
start tick use a fresh current-window snapshot; an unmatched queued window cannot
flag a new attempt.

Rapid-switch tests requested 100/250/500/1000 ms holds for each channel. An earlier
full run [missed a browser visit](foreground-observation-rapid-limit.json) with a
112 ms confirmed-hold lower bound and a 307 ms total actuator span. A fresh host
snapshot can arrive after a short visit has ended. This remains an observed limit,
even when another repetition succeeds; it is not converted into a minimum-duration
exemption. The final report records the latest run separately.

The report contains measured confirmed-hold lower bounds and total actuator times.
The focus actuator itself has startup/confirmation overhead, so these results
**do not establish a 100 ms detection guarantee**. Begin-to-signal timing includes
actuation and transport and is not pure sensor latency.

Separate checks passed 14 synthetic C# state/protocol cases, repeated three times,
and 6 Node classification/snapshot cases. Those establish stale-event and permission
handling in fixtures, not additional real browsers or target apps. English/Russian
controls were rendered and inspected at 690 px and 520 px widths. Only the tool's own
controls were rendered; no user app content was captured for that check.

## Limits and the handoff to issue 73

Configured Claude desktop and Claude/Gemini/Copilot site rules are **untested rules**,
not supported targets inferred from the measured pair. Edge, multiple connected
profiles/browsers, incognito, another monitor, lock/secure/virtual desktops, unusual
process permissions and product questionnaire integration still need explicit
acceptance before a wider support claim. Unavailable cases must stay visible.

Reading AI content without giving it focus, copied answers in ordinary files,
embedded IDE/terminal assistants and other devices remain outside coverage. Visiting
a recognized app's settings or a portal's landing page can qualify without reading
an answer. An unknown app or renamed/modified executable may be missed. A user who
controls the same Windows account can stop or tamper with this prototype. No
tamper-proof, universal or authorship claim follows from these measurements.

For #73, propose a separate versioned observation attribute, independent of existing
self-reported assistance/exposure fields:

```json
{
  "schemaVersion": 1,
  "source": "foreground-observation",
  "signalObserved": true,
  "coverage": "Interrupted",
  "sensorVersion": "foreground-spike/0.1.0",
  "catalogVersion": "focus-spike-1"
}
```

Proposed coverage values are `CompleteWithinDeclaredScope`, `Interrupted` and
`Unavailable`. The final contract must declare its named support scope. A no-signal
result means no recognized foreground event was observed within that scope, not
proof of unassisted work. Preserve the attribute before report preview/digest freeze;
editable prose cannot erase it. A later fresh full pass creates a separate result.
No raw local timeline needs to be sent to a lead. Exact user-facing wording,
production start/follow-up/exit behavior, retention integration and report versioning
remain #73 work.

The next decision is whether an explicitly incomplete foreground signal is useful
enough for #73, or whether browser event capture needs another bounded experiment.
No dwell-time threshold or acceptable miss rate has been agreed. If the required
reliability cannot be met within these permissions, defer that mode rather than
imitate working detection.
