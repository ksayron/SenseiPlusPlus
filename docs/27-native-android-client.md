# Native Android client — implementation and verification

Verified locally on **11 November 2026**. Setup, architecture, permissions, recovery behavior, and runnable commands are in [the mobile guide](../mobile/README.md).

## Delivered

An independent .NET MAUI 10 / native XAML solution provides Learn, Practice and Account destinations, generated OpenAPI transport models, Coastal/Coastal Night, browser authorization-code sign-in with PKCE, Android-protected credentials, and SQLite recovery for drafts and unresolved requests. The client supports topic search, reading, 3/5/10-item session setup, all six existing exercise interactions, authored assistance, self-review, objective feedback, pause/resume and completion summaries.

The backend registers the separate `sensei-mobile-android` public client and mobile grants. `account:read`, `learning:read` and `learning:practice` apply to 24 named operations. Other routes retain their prior authentication boundaries. Cookie writes retain antiforgery validation; native writes preserve expected-owner and ETag/idempotency contracts. The migration only adds mobile grant storage.

Native transport and persistence use generated JSON metadata for trimmed builds. Reading activity has its own durable operation receipt; a failed activity save does not prevent reading already received material. Native editor notifications carrying an unchanged value do not mark a confirmed draft unsaved.

## Automated verification

| Check | Observed result |
| --- | --- |
| Backend solution regression | 182 passed, 5 backup tests skipped. This included the initial three mobile authentication tests. |
| Final native authentication suite | 4 passed, including the additional owner/version/replay test added after the full regression. |
| Mobile client core | 12 passed: persistent recovery, unchanged editor notifications, account isolation, uncertain response replay, material activity replay, coordinated refresh, and transport/result semantics. |
| Web client | Lint, 36 unit tests and production build passed. |
| Web authentication browser regression | 11/12 passed initially; the narrow cross-tab completion test timed out and passed on its focused rerun. |
| Contract generation | Mobile generated models match the current OpenAPI schema subset. |
| Dependency locks | Default mobile/test restores passed in locked mode. Phone and emulator builds use separate RID-specific lockfiles. |
| Persistence | No EF model changes remain after the additive migration. PostgreSQL validation used isolated native PostgreSQL databases, not Docker. |
| Packaging | Debug ARM64 and x64 APKs built with zero warnings/errors. Release HTTP origin validation rejected an HTTP origin as intended. |
| CI | Added mobile core and Android packaging jobs; remote GitHub Actions runs were not performed in this task. |

## Android emulator walkthrough

The verified device was an isolated **Android API 37 x86_64 emulator**, with the application targeting API 36. ADB reverse connected the app and Custom Tabs browser to the same local issuer. The original already-running emulator's UI automation was unresponsive, so it was not used as acceptance evidence.

Observed on the emulator:

- Browser sign-in, explicit Android consent, callback/token exchange, profile loading, topic browsing, and protected credential recovery after an APK update.
- Native three-item session creation, matching, ordering, multiple-choice, objective feedback, and a completed session summary.
- Flashcard authored hint/reveal/self-review; prediction selection/feedback; bug spotting including the no-issue control. Dedicated type-filtered sessions were created through the existing API for those targeted checks.
- Force-stop/relaunch retained the exact structured answer and note. Pause, resume and early end retained recorded work.
- Removing the ADB connection caused a failed save with a device-save label. Reconnecting/relaunching and explicitly retrying preserved the operation and cleared the pending request/draft counts. Lost-response deduplication is additionally covered by automated tests.
- Published fixture material rendered paragraphs, lists, code and reference controls. The deliberately missing illustration retained its text description.
- Coastal and Coastal Night, landscape library navigation, and 200% system text. Scrolling exposed the full topic action at the large text setting. The test emulator's font scale was restored afterward.
- Server-side connection revocation required reauthentication. Signing out with one unsent device draft displayed the retention notice and returned to the sign-in screen.

The walkthrough used synthetic accounts and existing test fixtures. It does not constitute human review or publication of the curated background-worker pack; that pack remains Draft.

## Screenshots

- [Coastal home](ui/mobile-screenshots/coastal-home.png)
- [Coastal reading](ui/mobile-screenshots/coastal-reading.png)
- [Coastal Night reading](ui/mobile-screenshots/coastal-night-reading.png)
- [Completed practice](ui/mobile-screenshots/session-complete.png)
- [Landscape library](ui/mobile-screenshots/coastal-landscape-library.png)
- [Large-text library](ui/mobile-screenshots/large-text-library.png)
- [Sign-out draft retention](ui/mobile-screenshots/signout-retained-draft.png)

## Delivery limits

The APKs are local development builds, not store releases. ARM64 was built but not tested on a physical phone. No physical input, full screen-reader audit, iOS/Windows packaging, WAN deployment, real Google/GitHub provider sign-in, full offline learning, AI activation or remote CI result is claimed. The core remains suitable for a later Windows client and a separate offline-learning increment.
