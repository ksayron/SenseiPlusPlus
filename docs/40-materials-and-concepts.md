# Material reading and concept knowledge

Implemented 3 December 2026 within the existing Sensei++ Sky interface.

## Separate states

`MaterialReading` belongs to an account and one language localization. It stores the last actual opening, an explicit read mark, a bookmark, a content-block position and a concurrency counter. Opening an article never marks it read. None of these fields creates a knowledge contribution or changes a concept estimate.

Concept knowledge remains based on practice results and code-understanding checks, preserving their distinct source counts. Unknown estimates remain unknown. Navigation-only containers do not become zero-valued knowledge records.

The content model has two tables: `learning.materials` identifies an article using a stable ID and key; `learning.material_localizations` contains its language, content blocks and availability. `MaterialConcept` links concepts to the common material, so both translations have the same associations. A concept can have several distinct materials, including several in the same language. The old primary `MaterialLocalization.ConceptId` remains compatible with imported training packs.

Text corrections update `blocks_json` in the same localization row. There is no article revision table. Existing exercise/pack/rubric publication history remains separate; historical pack references and localization IDs are retained. For compatibility with those existing pack references the `(material_id, locale)` index is not unique. Ordinary text updates do not create another row. Legacy API fields named `materialVersionId` still refer to the localization ID; the new `materialId` identifies the common article.

## Routes and interface

- `/learn`: a compact library entry and actual unfinished/recent material cards. Goals, the repeated subject catalogue and the activity log are removed from this overview. Bookmark flags do not participate in continuation selection.
- `/learn/bookmarks`: a separate Bookmarks/Закладки tab containing bookmarked articles, grouped by their common material ID. Bookmarking alone never puts an article in Continue reading.
- `/learn/materials`: hierarchical browsing starts with programming languages/technologies, then topics and subtopics, then article cards. `?topic=:id` identifies a section and supports reloads, browser history and direct links. Existing `PartOf` curriculum links supply containment; concept knowledge does not affect navigation. Search covers the selected branch (the entire library at the root), with content-language and reading-state filters. Cards display material state rather than concept percentages.
- `/learn/materials/:id`: the article, explicit read/bookmark controls, saved-place continuation and links to its concepts. Position writes are debounced and flushed on route exit, page hiding and visibility changes. Successful actions update the controls without confirmation messages; failures retain an error and retry action. The idle online synchronization banner is hidden; pending, offline and conflict states remain visible.
- `/profile`: concept estimates, source counts, search and assessed/all filters. The existing account editor and derived stack remain available.
- `/profile/concepts/:id`: a short concept description, the evidence-based estimate and cards for available associated materials. Concepts without articles still have a page. Practice can return to the concept page.
- Legacy `/learn/topics` links redirect to the material library; `/learn/topics/:id` links redirect to the corresponding library section while preserving query parameters. Concept pages remain at `/profile/concepts/:id`. Existing material and practice API contracts remain available.

Library and reader breadcrumbs follow the curriculum hierarchy. Article links preserve the selected section and filters; returning from a reader or reloading a deep link retains that context. Folder cards show a count of unique articles in their branch, grouping translations by common material ID. Empty branches are omitted for the current filters. Standalone materials without curriculum associations remain accessible at the library root. Bookmarks and Continue reading retain their separate article selections.

The reader serializes writes and checks its captured account before queued requests and conflict recovery. A stale state version is refreshed before applying the same single-field intention. Reading state is never transferred to a newly selected account.

## API and publication boundaries

Authenticated reading endpoints:

- `GET /api/v1/learning/reading-materials/?conceptId=...`
- `GET /api/v1/learning/reading-materials/:id`
- `PUT /api/v1/learning/reading-materials/:id/state`, with `action` (`read`, `bookmark` or `position`), current `version` and the corresponding `value` or `blockIndex`.

Link authoring uses `PUT /api/v1/learning/reading-materials/:id/concepts` with `conceptIds`. It requires the existing content-staff policy and audit filter; ordinary learners cannot change the associations. The primary association is preserved.

Text editing uses `PUT /api/v1/learning/reading-materials/:id/content` with `blocks` and the same staff authorization. It updates the selected localization in place, retaining article/localization IDs, read marks and bookmarks. Positions beyond the shortened text are clamped to its last block with a new concurrency counter. Exercise, rubric and reference immutability guards remain active.

Discovery shows available materials from current published, nonwithdrawn pack revisions. Drafts cannot be opened or marked. Withdrawn content requires an existing owner-bound pinned attempt or downloaded-pack grant; an old URL alone does not grant access. Published historical material versions retain their original IDs and reading state.

The additive `SeparateMaterialReading` migration creates the association and reading-state tables, preserves primary associations and backfills actual historical `MaterialViewed` events as openings. It does not infer read marks, bookmarks or knowledge. On the local database, eight view events produced five owner/material reading records; all read marks remained false and the knowledge-state count stayed unchanged.

`MaterialLocalizations` renames the existing content table in place, adds common parents, and merges concept associations across explicitly registered translations. It preserves localized text, IDs, exercise references and reading state. Known translation keys are used for the initial backfill; future imports can explicitly supply `materialKey`, and arbitrary articles are never merged just because they share a title or concept.

Applied locally on 3 December 2026: 80 localized rows became 40 common materials with 40 EN and 40 RU localizations. The aggregate ID/text checksum and the five existing reading-record checksums matched before and after migration. The 80 per-localization primary associations became 40 common associations. Backend and client-proxy health are healthy; EF reports no pending model changes.

## Offline boundary

Existing entitled downloaded articles remain readable through the new catalogue and reader. Device cards explicitly say they are downloaded content; absence of server reading metadata is not presented as a known unread state. Opens retain the existing device operation/synchronization path. New read marks, bookmarks and saved-position controls require a connection; the reader states this and disables them for device-only content. Practice/offline synchronization remains separate from reading completion.

## Verification

Targeted API tests cover account isolation, persisted reading state, idempotent openings, stale versions, invalid positions, multiple materials per concept, shared materials, staff authorization, draft/withdrawn visibility and unchanged concept estimates after reading. Existing learning, code-check and offline integration scenarios were also run.

The two-table/bookmarks update passed 17 isolated PostgreSQL reading/publication/offline tests and 16 learning/profile/code-check regression tests. Client build, type checking, lint and 63 unit tests passed. Eight material-reading browser scenarios passed across desktop/phone and EN/RU, including bookmark addition/removal independent of continuation, plus four existing profile/practice scenarios. Visual review accepted the incremental Sky changes; the changed UI source detector returned no findings.

The subsequent hierarchy restoration passed client build, type checking, lint, 67 unit tests and 12 material-reading browser scenarios across desktop/320px phone and EN/RU. Four hierarchy flows were repeated after compacting filter spacing. Checks include keyboard navigation, language/topic/subtopic traversal, article and breadcrumb return, reloads with filters, branch-limited localized search, empty branches and invalid section links. Root, article-list and reader screenshots were inspected. The local database retains 60 `PartOf` edges, including the 16 immediate C# sections; no backend or schema change was needed for restoration.

RU/EN browser flows with API fixtures cover desktop and phone, light/night themes, save failure/retry, reload persistence, quick-exit position saving, empty concepts, concept/material navigation, profile filters and account switching during a queued save. Downloaded-reading conversion has focused unit coverage. Local migration, backend health and client proxy health were checked separately.


## Translation cards

Reading cards expose the database `materialId`; `translationGroup` remains a compatible alias. The current authored reading catalogue defines the initial translation pairs. Titles and shared concepts alone are not used to infer equivalence. Unregistered or additional articles retain separate identities, including multiple articles on one concept.

The learning overview groups before applying its card limits and excludes the same group from subsequent history cards. Continue selects an actually started translation, preferring the interface language when that translation has reading history. Group recency uses the newest visit across translations, while the chosen localization keeps its own read mark and block position. No progress is copied between languages. The all-languages library and bookmarks also show one card per group; explicit library language filters remain available.

Fresh offline downloads include the same optional identity metadata. Retained packages preserve any recorded identities; old packages without it keep separate IDs instead of guessing equivalence. Grouping, locale selection, independent article identity and saved-position preservation have targeted unit and desktop/phone browser checks.
