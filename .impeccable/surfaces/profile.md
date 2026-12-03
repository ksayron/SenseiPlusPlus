# Developer profile

Route: `/profile`. Mode: Operate. Extends the established Sensei++ Sky workspace. User request: show a person's knowledge of different topics as percentages and populate the demo account's empty Reflect and Experience sections.

## Direction contract

THESIS: Make each topic estimate inspectable and actionable. No overall competence score; unknown topics remain unassessed.

OWN-WORLD: Inherit Sky's Nunito typography, white/ink surfaces, cyan accents, two-pixel outlines, tactile controls and night palette. Reuse the existing shell and navigation.

STORY: Recognize the signed-in developer, scan supported strengths and gaps, inspect source counts, then review a topic or open the check that changed it. Journals remain distinct from assessment evidence.

FIRST VIEWPORT: Compact identity and editable learning-focus link, two activity totals for assessed topics and code checks, then a dominant topic bar list beside next-practice suggestions. Recent changes follow in the supporting column. On narrow screens the content stacks and filters expand to full width.

FORM: Code-led extension of the fixed product identity; readable ranked bars, searchable assessed/practice/all views, no new visual-world selection or speculative comps. The user explicitly requested topic percentages.

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance

## Validation

Current client scope: Reflect and Experience are removed, including their counters and calls to the retired APIs. Old URLs redirect to `/profile`. Prepared history omits editorial demo labels in titles and feedback while preserving source payloads and scores. Home now connects learning, code checks and the knowledge profile.

2 December 2026: backend integration 2/2; browser UI 4/4 covering topic filters, refreshed estimates, unassessed topics, recovery, English/Russian and mobile navigation. Desktop 1440px and phone 390px light/night renders inspected in `.impeccable/review/profile/`. Detector returned no findings on the new UI files. Live local verification confirmed 6 assessed topics out of 32, 8 checks, 4 reflections, 4 experience drafts, correct page rendering and persistence after reload, with no JavaScript errors. The existing home “View profile” action was corrected to open `/profile` following the fresh review.
