# Interface languages

All authored Russian and English interface text must follow the
[interface copy rules](ui/interface-copy.md). Root `AGENTS.md` makes this a required
step for future changes; the main client's `npm test` guards against known rejected
phrases. The guard does not replace checking meaning and behavior in context.

The web application supports **English** and **Русский**. Choose a language in the
page header; the control is also available before sign-in and on account/connection
pages. A first visit uses Russian when the browser's primary language is Russian,
otherwise English. An explicit choice takes precedence and is saved in this browser
under `sensei:locale:v1`. Other open tabs receive changes through the storage event.
If storage is unavailable, the choice remains effective for the current visit.

Switching language updates the existing React tree: route, form input, exercise
answers, draft saves and active dialogs are preserved. Language selection makes no
API mutation. It is a device preference, independent of the signed-in account.

## Translation boundary

- Auth, workspace navigation, dashboard, forms, learning controls, exercise format
  labels, known error messages, code-check controls, experience filters, connections,
  offline controls and the public development journal's controls are localized.
- Dates and code-check percentages follow the interface locale. Russian count labels
  use `Intl.PluralRules` where the phrase depends on the count.
- Lesson text, exercise prompts/answers, code, user-entered records, model feedback,
  project notes and source documents retain their original language. This feature
  does not translate or republish learning content. Session content selection remains
  independent of the interface language.
- Unknown server messages fall back to their original text. Protocol enum values,
  option values, API payloads, React keys and route/query identifiers retain their
  original values. English remains the fallback for missing translations.
- The current Sky / Sky Night appearance is preserved. Nunito is self-hosted for
  Latin and Cyrillic; no remotely loaded font is required.

## Code and verification

`client/src/i18n/index.ts` owns the locale store, translation/interpolation and
formatting helpers. `ru.json` maps stable source messages to Russian; `en.json`
provides revised English wording for existing keys. Unlisted English messages use
their source text. Keeping the source keys stable preserves existing save-state
identifiers and separates copy edits from protocol values. Components
subscribe with `useLocale()` and translate at render time, so language changes do not
restart loaders or remount task state. The existing learning UI catalog uses reactive
getters; save-state identifiers in `learning/messages.ts` remain stable source text.
`LanguagePicker.tsx` provides a labeled native select with native keyboard behavior.

Add new authored messages to the catalog. Revised English notices stored in state
are also resolved back to their source when switching language. Literal source keys
take precedence over matching displayed aliases.

Use concrete labels, consistent terminology and short instructions in both languages.
Remove slogans and redundant introductions. Preserve explanations about unsaved work,
external processing, assessment limitations and recovery. Exercise groups are not
individual exercise counts; self-review remains distinct from automatic grading.

Keep complete sentences together when
introducing new interpolated messages, and never use translated strings as protocol
identifiers. The unit suite checks literal translation keys and interpolation
placeholders. The browser suite verifies persistence, first-visit detection, cross-tab
updates, draft/form preservation, unchanged submitted values, and responsive routes at
1440, 768 and 320 pixels using intercepted API fixtures.

```powershell
cd client
npm run lint
npm run build
npm test
npx playwright test --config playwright.ui.config.ts language.spec.ts --workers=2
```

These are web-client checks. They do not establish native Android/VS Code extension
localization or a live backend acceptance run.

Verified locally on 26 November 2026: lint and production build passed; all 40 unit
tests passed. All 15 language scenarios and 21 appearance scenarios passed in Edge
at the three configured viewport sizes. The other 33 existing UI scenarios
(connections, journal search, public roadmap and text/URL safety) also passed.
Desktop and 320px Russian screenshots were inspected. The existing appearance
fixture now supplies the code-check overview response expected by the current UI.

## Copy revision — 2 December 2026

Revised English and Russian labels across home, learning, code checks, profile,
connections, offline controls and known error messages. Removed promotional
introductions from sign-in and home. Interview copy now uses "Written practice"
and explains support without treating unrequested help as a problem. This revision
changes interface text only; authored exercises, materials and assessment rules are
unchanged.

Examples: "Your learning path" becomes "Quick actions" / "Быстрый доступ";
"Objective attempts" becomes "Automatically checked answers" / "Ответы с
автоматической проверкой". Labels describe changes to estimates rather than claiming
that a person's knowledge itself changed. Permission and unsaved-data notices retain
their consequences and recovery actions.

Validation: production build and all 45 unit tests passed. ESLint reported no errors
and one existing Fast Refresh warning in `ReadingBrowser.tsx`. Six new browser cases
passed in Edge at 1440, 768 and 320 pixels, covering both languages, source-content
preservation, navigation and retained form input. Six existing registration and
saved-practice language-switch cases also passed, including unchanged answer values.
Desktop and phone screenshots of home, code checks, profile and sign-in were inspected.
The scoped Impeccable detector returned no findings. These browser runs use API
fixtures; they do not establish live backend, model or device acceptance.

Reproduce the browser checks from `client`:

```powershell
npx playwright test --config playwright.ui.config.ts copy.spec.ts --workers=1 --output test-results/copy-review
npx playwright test --config playwright.ui.config.ts language.spec.ts --grep "switches sign-in and registration|keeps a saved practice draft" --workers=1 --output test-results/copy-language
```
