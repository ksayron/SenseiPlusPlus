# Mobile learning reading — 17 November 2026

The narrow layout previously expanded the entire workspace sidebar before every lesson. A second generic Learn heading then repeated the page introduction before the topic title. The reading change keeps the existing Coastal / Coastal Night identity, fonts, components and routes while bringing the current lesson into the first screen.

## Behavior

- At widths up to 850 px, the brand and a 44 px Menu button remain visible. Workspace navigation starts collapsed; Enter/Space opens it, Escape closes it and returns focus to the button. Selecting a workspace link closes the disclosure. Desktop navigation remains expanded.
- Topic and practice-session detail routes use their own single `h1`. The general Learn introduction remains on the home/catalog/setup routes. Duplicate topic titles inside authored materials are omitted; subsequent lesson headings use `h2`.
- The material tab prioritizes the lesson itself; the topic description remains available in Overview. The learning route links stay on a horizontally scrollable line on narrow screens. Code scrolls inside its block instead of widening the document.
- Route changes retain the existing heading focus behavior, with the main landmark as a fallback for detail routes.

This is an incremental reading refinement selected through Design Explorer and Impeccable/adapt. It introduces no new visual direction or interaction framework.

## Verification and evidence

The production build, ESLint and all 36 client unit tests passed. The final curriculum/authentication browser run passed **30/30** on desktop and Pixel 7 emulation. Desktop and narrow first-lesson screenshots were inspected after the change. The lesson title appears within the first screen; code remains readable with internal scrolling. Keyboard disclosure and both appearance checks passed across desktop, 768 px tablet and 320 px phone viewports.

Evidence is stored under `.tmp/demo-content-20261117/` and `client/test-results/mobile-reading-learning-final/`. These are local browser checks, not physical-phone or screen-reader acceptance. The mechanical design detector reported three existing accent-border warnings in unrelated error/blockquote/roadmap styles; those styles were retained.

The first UI run exposed test assumptions about hidden navigation and early account rendering. The tests now wait for authenticated UI, open the disclosure before inspecting active navigation, and use the full accessible link name. A later public-roadmap failure came from an unnecessary authenticated-heading expectation in a deliberately disconnected test; that expectation was removed. These failed attempts remain in the local logs.

The final UI batch passed 27 checks; the three public-roadmap cases then passed in a targeted confirmation after removing that test-only expectation. Across those runs all 30 checks passed. Logs are `mobile-ui-final.log` and `mobile-public-final.log`; this is not described as a single 30/30 run.

No automatic publication or review status changes are part of this interface change. See the [curriculum record](30-csharp-engineering-curriculum.md) for draft content and the [offline record](26-offline-learning.md) for separate PWA behavior and acceptance limits.
