# Local publication — 26 November 2026

The owner explicitly delegated approval of all new materials to Codex on 26 November: «пока можешь сам одобрить все новые материалы». This supersedes the human-only hold for this local release. Review records identify **Codex AI - owner-delegated review 2026-11-26**; they do not assert a human editorial review.

Published the 23 current revisions in `catalog.v2.json`: 138 scenarios and their learning material. The four retained older revisions remain Draft. Definitions and content digests are unchanged. Per-topic findings are in [the review manifest](review-2026-11-26.json); complete lesson/question/key copies remain in [the review index](README.md). The older Draft notices in those generated review copies describe their original authoring state.

Reviewed the explanations, stated assumptions, choice IDs, answer keys, ordering protocols, feedback, ownership/transaction boundaries and limits. The 26 runnable beginner/demo cases passed again, including the intentionally invalid CS1002 program. Structural validation checked all 23 current lessons and 138 scenarios. Manual labs for every systems topic were not executed and quiz completion does not certify a job level.

Primary references rechecked for the important boundary claims: [EF Core transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions), [PostgreSQL 18 isolation](https://www.postgresql.org/docs/18/transaction-iso.html), [RabbitMQ acknowledgements](https://www.rabbitmq.com/docs/confirms), [scoped background services](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service). Full reference records remain pinned in each immutable pack.

Publication used the existing maintainer `review` and `publish` commands with the exact installed UUID and digest of every current pack. Activated the full curriculum: digest `7CFED85C288AB604649ED7762F2ABD6E24C1D83DE5AF1D6951FEA330946C4219`, roadmap `7a5cdd6f-4512-754d-7e1b-8360ad4bc11b`. Activated the separate beginner roadmap: `de780509-d9bc-534e-9c4a-693b12e3a1bc`, digest `67B2DD05B564F6E02102B2816149DA7C31C75F79EE419F6B0C9433B4FB1C9AFD`.

A private pre-publication PostgreSQL dump is retained at `.tmp/sensei-before-code-demo-publish.dump`. Evidence: `.tmp/code-demo-curriculum-validate.log`, `.tmp/code-demo-publication.log`, `.tmp/code-demo-publication-resume.log`, `.tmp/code-demo-content-snippets.log`. The resume log continues after a Windows assembly lock interrupted the first run; previously published digests were checked and skipped.
