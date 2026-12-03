# Developer reference readings

## Backend expansion — 3 December 2026

The current catalogue is expanded to **447 concepts across 18 subjects**, with
**472 RU/EN material localizations**. The original 80 definitions remain unchanged.
See [the backend library](backend-library.md) for the implemented subject coverage,
source imports, explicit Russian source gaps, installation and verification.
The 40-concept release record below documents the preserved original catalogue.

## Product boundary

The catalogue supports developers revisiting concrete programming concepts and practising
areas where their existing task/question results indicate gaps. It is not a zero-to-first-project
course. This correction does not implement team features or change assessment or agent behavior.
Opening a reading is activity, not evidence of mastery.

## Authored structure

- 40 technical concepts, with 40 Russian and 40 English readings.
- 20 grouping sections plus the C# root (21 navigation containers), using existing containment links.
- Stable concept keys shared across languages; no duplicated RU/EN concept identities.
- Technical names replace learner milestones: Program entry point, Closures, Interlocked and
  atomic operations, EF Core change tracking, Database transactions and Unit testing.
- Concept prerequisites describe relevant mechanisms. Artificial course-order links such as
  program entry point → variables, loops → arrays, and EF Core → SQL constraints were removed.
- Parent groups and prerequisite links are navigation, not completion requirements. The reverse
  prerequisite list is labelled “Concepts that use this knowledge”, rather than “Next topics”.

Definitions: `backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading/`.
Authoring: `scripts/Build-ReadingLibrary.py` and `scripts/ReadingLibraryRussian.py`.
Generated bilingual concept names/descriptions: `client/src/learning/readingLabels.json`.
These are curriculum metadata, separate from RU/EN interface message dictionaries.
Unknown/user-authored concepts retain their original names.

## Languages and sources

Russian readings follow the Russian Metanit source terminology directly. They are concise,
independently worded adaptations with shared small examples, not a back-translation of the
English pack or copies of whole articles. Both languages retain specific source links.
Microsoft documentation supplements Metanit, including transaction and testing material.
Version-specific details target the project's .NET 10 runtime; newer Metanit index labels
do not silently upgrade the application target. Generalizations about stack allocation and
async always creating threads are deliberately not reproduced.

The topic reader defaults to the interface language, offers an explicit material-language
selector, and displays one selected language. An explicit selection is independent of later
interface-language changes for that open topic. If a requested language is unavailable,
the reader identifies its fallback. Only the displayed material records a view.

English v1 definitions are preserved as historical authoring evidence in `Content/Reading/history/`.
English v2 and Russian v1 have independent immutable publication series, reviewed with truthful
Codex attribution. No exercises, scenarios, answer keys or hints were added.

## Verification and release state

The main `sensei` database was replaced and the 80 exact language revisions were published
on 2 December 2026 under the owner's explicit reset and delegated Codex review. The live
database was rechecked on 3 December: all authored titles, locales, concept identities,
explanations, examples and source URLs match. There are 40 RU and 40 EN materials, all
Published, attached to 40 reading concepts and 21 navigation containers.

The reset removed the old materials, exercise families/versions, sessions and associated
evidence, including independent code-check evidence. It verified byte-for-byte preservation
of account/settings data across 31 protected tables and restored publication guards. A
validated local database backup was made before the reset. The 32 old concept identities
remain as inactive, generically named tombstones solely to reject/clean up stale offline
references; no old reading or exercise remains attached. New identifiers do not inherit
the old estimates. Default local-agent cleanup found zero matching sessions for the two
known local issuers and left agent settings unchanged.

## Topic understanding in the library — 3 December 2026

The structured topic browser and its search results display an understanding percentage
and a static meter for each topic. The current topic also displays its percentage in its
header. Leaf values use the existing profile API's per-topic estimate, including code-check
results, rather than the separate correctness statistic. The scoring/assessment policy and
persisted evidence are unchanged.

By the owner's explicit display decision, a topic with no results shows **0%**. A pure
navigation container shows the arithmetic mean of its immediate children's values,
recursively. Untouched children participate as zero; intermediate means are not rounded.
For example, children at 100%, 50% and 0% produce a 50% container. A container with two
subsections averages those two subsection values, rather than weighting them by the
number of descendant leaves. Search always uses the complete hierarchy for aggregation.

These calculated container values are not written back as independent assessments.
Loading or failed estimate requests display a dash, not a fabricated zero. A failed
estimate request leaves topic navigation and reading available and exposes a retry action.
The values reload on route changes, window focus and a visible-page refresh interval.

The profile retains account information, activity totals, recent changes and a link to
the topic library. Its duplicate flat topic list, below-75% recommendations and coaching
messages were removed. No per-topic advice was added to the library.

Verification for this frontend change: production build and lint passed; 55 client tests
passed, including eight aggregation cases (missing results, zero, recursive means,
precision, containment and malformed cycles). The browser inspection completed eight
1440/320px × RU/EN × Sky/Sky Night cases, including search-stable means, zero-score meters,
profile navigation and estimate error/retry behavior. Browser scores and account data
were explicit response fixtures using the authored catalogue; no synthetic assessments
or accounts were inserted into the database. Screenshots were captured; they were not
separately visually reviewed in this pass. Further checks were stopped at the owner's request.

[Browser evidence](../ui/topic-understanding-2026-12-03/inspection.json) ·
[Russian narrow screenshot](../ui/topic-understanding-2026-12-03/section-320-ru-coastal.png).

## Reading-library release verification before the understanding meters

The following results describe the earlier bilingual catalogue release, separately
from the 55-test frontend run recorded above:

- Release backend build: zero errors and warnings; client production build and lint passed.
- Client existing suite: 47 passed. Two targeted PostgreSQL integration tests passed:
  reading-only publication and current bilingual revision discovery, including hidden
  drafts and readable historical IDs. These are targeted checks, not a full suite rerun.
- All 80 API materials resolved in the isolated preview, with examples, source links and
  shared concept identities. Existing example code was preserved byte-for-byte between
  original English and new RU/EN versions; no new exercise content was generated.
- Eight browser cases passed: 1440/320px × RU/EN × Sky/Sky Night. They checked initial
  material language, explicit switching, one rendered language, no hidden-language view
  records, no page overflow and no browser errors. Two representative screenshots were
  visually inspected: narrow Russian/day and desktop English/night. This bilingual pass
  did not recheck tablet width or every material's visual appearance.

[Main-database verification](reading-library-release-2026-12-03.json) and
[bilingual browser results](../ui/reading-library-2026-12-02/bilingual/inspection.json).
Representative screenshots: [Russian narrow/day](../ui/reading-library-2026-12-02/bilingual/values-320-ru-coastal.png)
and [English desktop/night](../ui/reading-library-2026-12-02/bilingual/values-1440-en-coastal-night.png).
These reading screenshots come from the isolated preview; the main release was verified
by matching its persisted definitions, not by claiming a second authenticated visual pass.

Historical authoring/review documents and regression fixtures remain in the repository;
they are not current application content. The old curriculum CLI is disabled and startup
does not recreate those fixtures. Existing disconnected browser caches are cleaned on
their next authenticated synchronization using `learning/retired-concepts`; unrelated
downloads/settings are retained. Exported copies and inaccessible devices cannot be
erased by this local database operation.

The full shared appearance/language suite was interrupted earlier and is not reported as
passing. Existing exercise code remains, but the new live catalogue is reading-only, so
it intentionally exposes no empty practice sessions. New exercises remain outside this
delivery. Codex review is AI editorial review, not human approval or proof of mastery.
