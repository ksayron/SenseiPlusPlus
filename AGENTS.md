# Project instructions

<!-- design-explorer:start -->
## Frontend design selection

For frontend design, redesign, or visual refinement, first read `C:/Users/user/.agents/skills/design-explorer/SKILL.md` before selecting a design implementation skill. Choose by task fit, not skill list order, popularity, or habit. For a substantial open visual direction, compare three distinct concepts and two small representative previews; for incremental changes, preserve the accepted product identity and skip speculative prototypes. Explicit user style and skill choices take precedence.

Use the Design Explorer installed-skill reference to locate the chosen specialists; read only relevant instructions. Do not combine every design skill by default. Use the separate authorized `C:/Users/user/.codex/design-history.jsonl` journal to avoid repeated outcomes across unrelated projects, and record implemented substantial design directions there. Keep that journal separate from Codex memories. If Design Explorer is unavailable, apply these principles directly and report the missing skill.
<!-- design-explorer:end -->

## Interface copy — required

Before adding or editing authored interface text, read [the copy rules](docs/ui/interface-copy.md). They apply to Russian and English UI in this repository, including future team and organization screens. Existing copy is not a style precedent when it conflicts with these rules.

- Every message must name a real object, action, state, consequence, or necessary next step. Remove text that adds none of these.
- Do not write slogans, motivational filler, metaphors about growth or journeys, vague promises, or praise for ordinary actions. A friendly visual identity does not require promotional text.
- Use concrete headings and action labels. Do not repeat the heading in an introduction. Do not invent helper text to fill a layout.
- Keep Russian and English equivalent in meaning and independently natural. Prefer pronoun-free Russian labels; otherwise use polite plural forms consistently. Do not mix «ты» and «вы» or use slang such as «собесы».
- Reuse the guide's terminology. Preserve the distinctions between reading, practice, automatic grading, self-review, AI feedback and topic estimates. Do not present an estimate as proof of knowledge, productivity or professional qualification.
- Shorten without removing data-loss warnings, local/server save distinctions, external-processing disclosures, permission scope, cancellation consequences or recovery steps. Never invent a cause, guarantee or capability.
- Do not add exam-like explanation requirements to interface instructions. If a question needs an answer, state its concrete scope and the required action.
- Apply these rules to authored UI only. Do not rewrite user content, code, source quotations, lesson/exercise content or model output as a side effect of a copy change.
- Localize displayed labels, never route/query identifiers, enum values, React keys or API payloads. Preserve source keys; revise existing displayed English in `client/src/i18n/en.json` and Russian in `ru.json`.
- Review the complete affected flow in both languages. For UI changes, inspect relevant narrow and desktop layouts. Run the relevant existing checks; the main client's `npm test` includes the known-phrase copy guard. Do not disable that guard or add an exception to accommodate new promotional copy.

The automated guard catches known regressions, not all ambiguous language. Completion still requires the semantic review in the guide. When a word is necessary technical terminology, explain its meaning or use a precise existing label instead of applying a blanket word ban.
