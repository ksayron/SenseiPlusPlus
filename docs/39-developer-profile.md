# Profile and personal practice

Updated 3 December 2026. These surfaces extend the existing Sensei++ Sky visual system.

## Profile

`/profile` shows account identity, specialization, a detected technology stack with source-check links, activity counts and recent topic-estimate changes. A topic estimate describes the available results, not qualification or overall competence. The concept list opens `/profile/concepts/:id`, with the description, estimate and cards for associated materials. Navigation folders are excluded from the list. Reading indicators belong to materials in Learn; see [materials and concepts](40-materials-and-concepts.md).

**Edit profile** expands an inline form for the display name, robot/mentor avatar and searchable specialization catalog. Save is owner-bound, atomic and version-checked; failure retains the entered values. Successful save closes the form and refreshes the profile without a confirmation banner. Cancel discards the form. Custom image uploads and manual stack entry are unavailable.

`PUT /api/v1/profile` accepts `displayName`, `avatar` (`robot` or `mentor`), `specialization` (catalog ID or empty) and current account `version`. It increments the version while preserving email, locale, answer language and timezone. The old developer-focus write endpoint returns 410. Existing free-text specializations remain visible and require a catalog choice on the next edit. The additive `ProfileAvatar` migration defaults existing accounts to the robot.

## Technology provenance

The read-only stack uses code references in synced work checks, including checks with unscorable answers. Repeated assessments of a stage are grouped. Stages whose current evidence is entirely withdrawn, disputed or superseded are excluded. Each detected technology links to a source check, including records outside the latest 30 checks. Foreign-owner records are never returned.

Learning exercises, specialization, answers, feedback and legacy manual stack values do not supply technology-use evidence. A bounded signature catalog detects recognizable syntax and imports; it can miss technologies and is not a complete inventory or proficiency score. Recommendations and session selection use the derived stack rather than the old self-reported field.

## Practice

`/practice` is the personal section for practical sessions, code-understanding checks and their recorded effects on topic estimates. Its activity presets use existing supported formats: defect finding, execution prediction, ordering and matching. The mini-test requests three items with immediate feedback; actual availability is shown before starting. This is a guided exercise engine, not a code execution environment.

Session setup and saved sessions use `/practice/session-setup` and `/practice/sessions/:id`. Online creation and offline synchronization accept the same safe Practice and legacy Learn return contexts. Topic and roadmap return links retain their original context.

`/practice/code-checks` contains saved questions, answers, feedback and per-check topic-estimate changes. Legacy `/learn/code-checks?check=...` receipts redirect there, preserving compatibility with installed extensions. Legacy learning-session URLs also redirect with their query and fragment intact.

Work now lists company projects and final quiz report cards according to direct project roles. Personal Profile includes generic interview bullets beside experience-estimate changes from own-project checks and approved Work transfer. See [report cards](48-report-cards.md). Full review/findings remain separate; Reflect and Experience remain retired.

## Validation

Client build, lint and 55 client tests pass. Targeted checks include 20 API tests for learning/profile/code checks, four offline API tests, 14 domain tests and four mocked-browser flows across RU/EN, desktop/phone and light/night themes. Browser coverage includes save failure/retry, cancel, keyboard selection, reload persistence, navigation and legacy links. API tests use isolated PostgreSQL; local backend and client proxy health were checked after restart. The extension's legacy receipt path is preserved.
