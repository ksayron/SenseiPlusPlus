# Experience journal search

Implemented locally on 15 November 2026 as the journal-search portion of [issue #24](https://github.com/ksayron/SenseiPlusPlus/issues/24).

## Using the journal

Open **Experience**, enter a phrase in **Search journal**, and press Enter or **Search**. Expand **Filter by status, concept or date** to combine approval status, concept, work setting, creation dates and archive inclusion. **Load more** retains the applied filters. **Clear filters** returns to the ordinary journal, including linked imported entries.

Only the latest revision participates in matching. Search covers its title, context, personal role, actions, alternatives, outcome, uncertainty and assistance. It is a case-insensitive literal substring search: `%`, `_` and backslashes are ordinary characters. An earlier approved revision does not make a newer draft appear approved or match text removed from that draft.

Creation dates are inclusive UTC calendar dates, independent of revision dates. The concept selector fetches subsequent catalog pages, including inactive concepts useful for finding older records. Failed catalog loading is visible and retryable.

Search and pagination failures retain the form values and offer retry. A newer request cancels an older request; late responses cannot replace the current results. The journal retains the existing Coastal/Coastal Night controls, cards and imported-source inspection. Advanced filters use a native disclosure and collapse into one column on narrow screens.

## API

`GET /api/v1/experience/entries/` retains its authenticated owner, response envelope, ETags on individual resources, and existing `includeArchived`, `limit` and `cursor` options. New optional query parameters:

| Parameter | Meaning |
| --- | --- |
| `q` | Trimmed literal search, at most 200 UTF-16 characters |
| `conceptId` | Concept attached to the latest revision |
| `status` | Latest revision's `Draft`, `Approved` or `Retracted` state |
| `setting` | Latest revision's `Employment`, `Coursework`, `PersonalProject` or `Other` setting |
| `createdFrom` | First included UTC creation date, `YYYY-MM-DD` |
| `createdThrough` | Last included UTC creation date, `YYYY-MM-DD` |

The API defaults to excluding archives; the existing journal's initial all-entry view keeps its previous archive inclusion. Filters combine with AND. PostgreSQL applies owner and revision filters before the existing pagination mechanism. Ordering remains descending creation time and entry ID. Cursor scope includes a SHA-256 digest of the owner and normalized filters, so a cursor cannot be reused under a different owner/filter set. Invalid filters or cursors return HTTP 400. Queries do not join learning attempts or create evidence observations. No schema migration is required.

## Verification

Nine new PostgreSQL integration cases passed against a disposable PostgreSQL 18 database. They cover real authenticated accounts, owner isolation, changed-filter/foreign cursors, matches behind an unfiltered first page, latest-revision semantics, literal wildcard and SQL-like input, UTC day-end precision, archives and invalid filters.

The targeted browser suite passed nine cases across desktop, tablet and 320-pixel phone viewports, covering applied parameters, next-page continuity, clear/empty states, failure/retry and stale-response cancellation. Light/night screenshots were inspected without horizontal overflow. Browser transport fixtures are synthetic; database behavior is verified separately by the integration suite. Evidence is under `.tmp/journal-validation`, `.tmp/journal-browser-final.log` and `client/test-results/journal/`.

Final broader verification: all 112 API integration cases and 36 client unit tests passed; client lint/build and mobile contract generation checks passed. The 51-case UI suite passed 50 cases directly. One tablet case encountered a Windows error writing an existing screenshot file; its focused rerun passed using a separate output directory. Logs are `.tmp/journal-integration.log`, `.tmp/journal-client-tests-final.log`, `.tmp/journal-ui-final.log` and `.tmp/journal-ui-tablet-recheck.log`. The concept-pagination checks also passed in the final suite. Existing import/roadmap checks now distinguish status text from filter options and verify reset against the current journal count and offline-roadmap wording.

## Remaining issue scope

Issue #24 remains open: automatic approved-exposure linkage and approval-retraction withdrawal are separate work, with their own evidence-authority requirements. This increment delivers lexical search and filters while retaining existing imported provenance. It does not implement semantic retrieval, artifact export, reflection-derived drafts or claim that factual approval demonstrates understanding. Changes and tests are local; remote CI has not run.
