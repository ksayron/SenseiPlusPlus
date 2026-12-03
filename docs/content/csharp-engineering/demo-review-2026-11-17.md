# Demo slice — editorial review, 17 November 2026

Prepared for Wednesday, 18 November. Content remains English. This is a **Codex technical/editorial review**, not an assertion of human approval. Original revisions in the local database remain Draft under the [existing publication policy](../../24-curated-learning-content.md).

## Result of this pass

The previous first lesson asked a complete beginner to understand variables, branches, loops and methods together. The new path separates these into five small steps, each with a manual task and explicit expected results:

| Order | Complete lesson, questions, keys and criteria | Revision |
|---|---|---:|
| 1 | [Run, change and repair your first console program](review/cse-first-program.v2.md) | 2 |
| 2 | [Variables, expressions and integer division](review/cse-expressions-values.v1.md) | 1 |
| 3 | [Conditions and loops](review/cse-decisions-loops.v1.md) | 1 |
| 4 | [Method inputs, return values and validation](review/cse-methods-results.v1.md) | 1 |
| 5 | [Value copies, references and null](review/cse-values-null.v2.md) | 2 |

Two additional independent demo topics were revised:

- [Async, task lifetime and cancellation](review/cse-async-cancellation.v2.md).
- [Message delivery, idempotency and the outbox](review/cse-messaging-idempotency.v2.md).

The seven topics contain 42 exercises across the existing six formats. The full latest survey contains 23 topics / 138 exercises. The 20 original pack definitions and the original v1 catalog remain unchanged, including their digests and historical identities.

## Review findings and corrections

- **First program:** distinguish an SDK from a runtime; verify the installed SDK; use an empty practice directory; show the actual commands and console output; save and rebuild deliberately; explain an invalid-source diagnostic separately from incorrect behavior. Include a deliberate missing-semicolon exercise. Avoid introducing loops or methods in the first question.
- **Expressions:** trace assignment before using the new value; distinguish operand types from the receiving variable's type; give fractional division a separate lesson and discuss culture-dependent display without changing the numeric expected result.
- **Conditions/loops:** use an explicit trace table and check limits 0, 1 and 3; distinguish an exclusive bound from an inclusive one.
- **Methods/validation:** distinguish returning from printing; show an executable local-function example; distinguish parsing failure from a parsed negative quantity; explicitly limit the example to small values instead of claiming a complete overflow policy.
- **Values/references:** introduce List, Add, Count and new before asking for aliasing predictions; draw mutation separately from reassignment; show an actual null guard before the struct/reference-field extension. Keep the correct guarded snippet's **No issue** key.
- **Async:** explain Task results and ownership; replace an unnecessary DbContext distractor with a directly relevant discarded-task misconception; provide deterministic pre-cancellation rather than a timer race; observe terminal completion separately from requesting cancellation.
- **Messaging:** state manual-ack and retry-capable-queue assumptions; define the unique receipt's consumer/message scope; address concurrent duplicates, rollback, external effects and retention; preserve the relay's republish window. Clarify the early-ack failure requirement instead of describing an uncommitted change as durable work.
- **Criteria:** the four revised packs now have question-specific criteria, hints, misconceptions and reference subsets. Open explanations remain saved self-review, with no automatic claim of technical correctness.
- **Discovery:** installing a revised Draft cannot rename the published topic. Publishing the newest reviewed revision refreshes the shared discovery title; publishing an older revision later cannot roll it back.

Primary references were reopened on 17 November: Microsoft Learn SDK/CLI/language/task documentation, RabbitMQ 4.4 acknowledgement documentation and AWS transactional-outbox guidance. Full per-pack source/version records are in the review copies above. No repository text, diagram or code was imported.

## Verification

- `python scripts/Build-LearningCurriculum.py --check` verifies both retained and current artifacts.
- `python scripts/Test-LearningDemo.py` compiles/runs the **exact lesson and prediction snippets**: 26 runnable cases passed, including input rejection, list/struct aliasing, cancellation and the disconnected save task. The intentionally invalid program produced CS1002. SDK installation itself was not tested on a clean machine.
- Release backend build passed with zero warnings/errors.
- The 12 curriculum/publication integration checks passed against PostgreSQL 18, including unchanged v1 catalog digest, the beginner prerequisite chain, publication gating and out-of-order publication metadata.
- Backend unit/architecture checks: **64 + 4 passed**. Client unit checks: **36 passed**; lint and production build passed.
- Final browser acceptance: **18/18 passed**, including wrong-answer/correction history and evidence. Full API integration regression: **119/119 passed**, no skips. An earlier isolated HTTP 500 did not recur and is retained in the implementation guide; no unverified root-cause fix is claimed. Tests use explicitly synthetic review labels on renamed fixture copies in disposable databases. Remote CI was not run.

## Exact release candidates

These are the installed originals. No review or publication is implied by this table.

| Pack / revision | Installed pack UUID | Exact content digest |
|---|---|---|
| first-program / 2 | `c4568c53-79c5-6f5d-581c-52f4511cc321` | `D4A4976D9149B1C7BD17A4D3D0CFE98C1BBA356F151362DF3B5B3966B1C6142E` |
| expressions-values / 1 | `7dba52b4-a9ac-40fb-79cc-999df24dc92e` | `266CBA15CB02E7E4B299B36C060E85AED39E5F14DC28D796983A4F57D7514244` |
| decisions-loops / 1 | `d4c22df2-6c41-b6e1-140d-c4fb240a2f78` | `59B0EDABD4AA40965BCD5EE81E7C70ECADABBBDBA3A70586B6DC46B0E29209E5` |
| methods-results / 1 | `1ca60876-3ca5-03e3-501a-a7b1d9f250cd` | `252259C7D24C95016E86CA2D89EDD6DCFC2178BC7AC8D04E26E605302D6AAF4A` |
| values-null / 2 | `ec4408d8-5f1e-1102-bfbe-e134fde5a7ce` | `967728D3C81BC175285FEC8404EDEE45A72183C4F919F643F89B7E7183D189C9` |
| async-cancellation / 2 | `c5dd6f3d-eec6-5009-440a-d40e46a31533` | `6CE9A81B0ABA56F95E89F8B9E4541542E2C1E67EF2823B65B6528D2893DE653F` |
| messaging-idempotency / 2 | `7bc641fa-6cc2-5994-4733-a57f4104e91f` | `4502C1351D27C100E3333FB078902323CDEF9FED10526A3DB3AC88772CDF5BDA` |

Read the complete linked copies before recording an identified human review with substantive findings for these exact digests. The existing per-pack review/publish commands in the [maintainer guide](../../30-csharp-engineering-curriculum.md#install-and-review) remain applicable. Neither the authoring script nor the snippet verifier records an approval.

The five-step beginner roadmap is bundled separately, so it can activate once its five exact packs are published without waiting for every systems lesson:

```powershell
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-curriculum=validate', '--scope=beginner-demo')

# After actual review/publication of all five included packs:
./scripts/Start-Local.ps1 -Service Backend -BackendArguments @('--learning-curriculum=activate', '--scope=beginner-demo', '--digest=67B2DD05B564F6E02102B2816149DA7C31C75F79EE419F6B0C9433B4FB1C9AFD')
```

Beginner roadmap identity: `de780509-d9bc-534e-9c4a-693b12e3a1bc`.

Latest full catalog digest: `7CFED85C288AB604649ED7762F2ABD6E24C1D83DE5AF1D6951FEA330946C4219`.

## Suggested demo, 5–7 minutes

1. Use a new account and open the first beginner lesson. Show the exact commands, changed output and the deliberate compiler error.
2. Open expressions practice. Submit the wrong trace result, read its explanation, then use the explicit answer-aware retry. Show that the original wrong assessment remains in history.
3. Reload the session and open its summary. Verify that feedback survived; explain why seeing the answer does not create fresh independent mastery evidence.
4. Show the reference mutation/null lesson and one async or messaging failure scenario for the advanced end of the same product.

The practical labs run in the learner's own environment. The app saves quiz attempts and explanations; it does not compile user submissions or certify a senior job level.
