# Interviews: Sky extension verification

Verified on 2026-11-29 as the ordinary-extension documentation step in Impeccable's finishing workflow. This records the implemented feature against the incumbent system; it does not introduce a new visual direction or replace a design review.

## Authority and scope

[DESIGN.md](../../DESIGN.md), [.impeccable/design.json](../../.impeccable/design.json), and [PRODUCT.md](../../PRODUCT.md) remain the system and product authorities. The feature extends the accepted Sky identity: white canvas, sky-blue primary actions with dark labels, Nunito for Latin/Cyrillic, outlined surfaces, shared tactile controls, and the existing robot. No comps, prototypes, generated artwork, new mascot, or new global tokens were needed.

The feature is written exams, AI voice practice, and a video room with an invited anonymous interviewer. English/Russian interface choices and interview language are independent. Private interviewer guidance and candidate-only saved review are functional boundaries, while practice feedback remains separate from knowledge scores. See [the feature guide](../36-mock-interviews.md) for architecture, access rules, runtime preparation, and acceptance limits.

## Evidence compared

- `client/src/interviews/InterviewsPage.tsx` and `interviews.css` for the implemented surface, content hierarchy, translated controls, setup, guest guidance, review, transcript, and responsive rules.
- `client/src/components/ui/button.tsx`, `client/src/theme/sky.css`, and `client/src/theme/palettes.ts` for the actual shared controls, typography, shell, palette, and interaction states.
- The root design frontmatter and sidecar's component snippets, shadows, motion, and breakpoints.
- All ten supplied final captures in `client/test-results/interviews/`: desktop/tablet/phone variants of `setup`, `review`, and `guest-ru`, plus `desktop-video-connected.png`. Each was opened. Test configuration defines desktop as 1440px, tablet as 768px, and phone as 320px; screenshots are full-page, with animations disabled.
- The existing detector output at `.tmp/interview-design-findings.json`, containing `[]`. No second detector was run for documentation.

The setup captures use English interface copy with a Russian interview selected. The guest captures use Russian interface copy with an English interview/question pack, demonstrating that content language is not silently changed by the interface selector. The connected-video capture explicitly shows virtual demo camera media, rather than physical-camera evidence. Dark idle video rectangles in guest captures are the expected disconnected state.

## Comparison with the incumbent system

| Area | Implemented evidence | Extension constraint |
| --- | --- | --- |
| Color | Controls use theme `--primary`, `--primary-foreground`, border, background, and muted roles. Existing Sky maps to `#1cb0f6` and `#07364d`. | Keep primary labels dark and success semantic. The media placeholder's `#12202a` is local video chrome, not a new brand color. |
| Typography | Interviews inherits the shared Nunito stack; headings use bold existing hierarchy. Both scripts appear in the final captures. | Preserve existing type assets and fallbacks; do not introduce a new interview font. |
| Controls | Feature imports the shared `Button`. Sky supplies 14px corners, 4px primary raised edges, 2px secondary edges, and the short pressed translation. | Keep shared hover, press, disabled, and focus states. Interview action overrides only allow labels to wrap and shrink within available width. |
| Forms and surfaces | Two-pixel form borders, 12px fields, 16px setup frame, quiet separators, text feedback and bounded quotations. | These are local surface variants. White field fills differ from the canonical pale shared-field fill; the setup frame uses the existing card radius rather than the 20px panel radius. Do not rewrite global field/panel tokens around these choices. |
| Layout | 960px candidate workspace and 1000px guest shell; three setup columns and two media columns become one at 700px. | The 700px feature breakpoint complements, rather than changes, the shell's 1100/850/650px breakpoints. Preserve the existing mobile menu and shell. |
| Small screens | Phone setup/review remain in one reading column; Russian guest actions wrap onto multiple lines within the 320px frame. | Preserve `min-width: 0`, bounded button widths, wrapping labels, and vertical growth. Long translations must remain readable. |
| Truth and ownership | Review copy distinguishes practice from knowledge scores, marks requested help, labels AI assessment and human observations, and avoids emotion/personality scoring. | Do not turn status badges into competence claims or private live guidance into public results. UI evidence alone does not establish authorization correctness. |
| Imagery and motion | Existing shell robot remains; interview body uses text and actual media elements, with no new artwork or decorative motion. | Preserve shared reduced-motion behavior. Generated test media is acceptance evidence only, never shipped illustration. |

## Existing observations and limits

The 768px candidate captures show narrow wrapping in the shared breadcrumb area. The owning breadcrumb rules are in the incumbent `styles.css` and `theme/sky.css`; this check did not repair or redesign shared navigation. This observation is outside the scored mobile action correction and must not be represented as resolved by that verdict. Legacy `coastal`/`coastal-night` registry identifiers still display Sky/Sky Night and are already documented in the owning stylesheet as preference compatibility; they are not a new identity choice.

No other pre-existing drift requiring a system-document refresh was identified within the inspected material. This was not an audit of every app surface or every theme. Feature-local geometry and field variants above are recorded explicitly rather than silently promoted into the system.

The finishing handoff reports a reviewer **ship** disposition for the listed mobile Russian action overflow correction: resolved, with no visible regression in its comparison evidence. That is a verdict on the scored correction, not a fresh whole-product approval. The handoff also reports 14 passing browser scenarios and four intentional duplicate skips for desktop-only one-PC media scenarios. This documentation pass did not rerun tests, launch a browser, or test physical microphones/cameras, real model performance, cross-device video, or authorization behavior.

## Preservation

`DESIGN.md` and `.impeccable/design.json` were preserved byte-for-byte. No product source or assets were changed by this documentation pass. No design-system refresh, global repair, or additional visual direction was authorized or required. If interview markup/styles change after these captures, compare the affected surface again before reusing this evidence.

## Work interviewer transfer — 2026-12-08

The Work extension retains the incumbent Sky system and the existing Personal flows. Source comparison covered `client/src/interviews/InterviewsPage.tsx`, `interviews.css`, `client/src/App.tsx`, the shared `Button`, and `theme/sky.css` against `DESIGN.md`, the sidecar's component/shadow/motion/breakpoint records, and `PRODUCT.md`. Work setup selects the human format; the creator invites a candidate, conducts the shared video room with private question guidance and observations, and opens the saved review. The candidate view omits interviewer guidance and saved review. Shell access uses the current Work interview permission. These are observed interface boundaries, not independent proof of server authorization.

This pass opened `desktop-work-setup-en.png`, `phone-work-room-ru.png`, `desktop-candidate-en.png`, and `phone-work-review-ru.png` in `client/test-results/interviews/`. They show the existing white canvas, Nunito hierarchy, dark labels on sky-blue tactile actions, outlined fields, and stacked phone media/actions. The finishing handoff reports a fresh **ship** review with no material fixes across desktop/phone EN/RU interviewer, candidate, and result captures. The implementation detector returned `[]` for the changed interview screen, its stylesheet, and the app shell. No additional detector, browser run, or tests were performed by this documentation pass. Captures use browser fixtures, including fixture AI feedback and idle video; they do not establish physical-device, cross-device call, or real-model acceptance.

No new system token, asset, or visual world was introduced. `DESIGN.md`, `.impeccable/design.json`, and `PRODUCT.md` were not edited by this documentation pass. The previously recorded white field fill, feature-local geometry, video placeholder color, and breadcrumb observation remain local exceptions or existing observations; none was repaired or promoted into system authority by this transfer.
