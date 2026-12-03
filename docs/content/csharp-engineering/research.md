# Source research and selection — 16 November 2026

The shortlist was checked against GitHub's REST repository metadata on 16 November 2026. This is a comparison of relevant popular candidates, **not an exhaustive worldwide ranking**. Exact stars, canonical repository names, last push dates, archive flags and GitHub-reported license identifiers are retained in [the raw snapshot](research/github-repositories.json). Stars are a discovery signal, not evidence of accuracy or teaching quality.

## Popular broad learning resources

| Repository | Snapshot stars | Contribution to the Sensei path |
|---|---:|---|
| [System Design Primer](https://github.com/donnemartin/system-design-primer) | 378,078 | Breadth of system-design constraints, failure analysis and interview-style reasoning. Its explicit flashcard approach is relevant to explanation/retrieval practice. |
| [Developer Roadmap](https://github.com/nilbuild/developer-roadmap) | 372,153 | Skill dependencies and backend/system-design coverage. The old `kamranahmedse/developer-roadmap` address resolved to this canonical owner at check time. |
| [Coding Interview University](https://github.com/jwasham/coding-interview-university) | 364,433 | Computer-science and data-structure foundation check; not adopted as the entire .NET job curriculum. |
| [OSSU Computer Science](https://github.com/ossu/computer-science) | 211,163 | A reminder that serious foundations need substantial practice and cannot be represented by a short technology checklist. |
| [Papers We Love](https://github.com/papers-we-love/papers-we-love) | 111,575 | Discovery of deeper primary readings; original papers are linked directly when used. |
| [System Design 101](https://github.com/ByteByteGoHq/system-design-101) | 91,231 | Breadth comparison for distributed-system concepts; its diagrams were not copied. |
| [Awesome Scalability](https://github.com/binhnguyennus/awesome-scalability) | 75,801 | Operational trade-offs, workload evidence and real-world scale topics. |
| [System Design](https://github.com/karanpratapsingh/system-design) | 46,928 | Cross-check of networking, storage and scaling coverage. |

## More specific .NET resources

| Repository | Snapshot stars | Selection decision |
|---|---:|---|
| [Awesome .NET](https://github.com/quozd/awesome-dotnet) | 21,722 | Library/ecosystem discovery; a library inventory is not used as lesson progression. |
| [Awesome .NET Core](https://github.com/thangchung/awesome-dotnet-core) | 21,458 | Same role; individual library documentation remains the technical authority. |
| [ASP.NET Core Developer Roadmap](https://github.com/MoienTajik/AspNetCore-Developer-Roadmap) | 19,671 | Relevant topic coverage from language and web basics through production backend concerns. |
| [Official .NET eShop](https://github.com/dotnet/eShop) | 11,024 | Later implementation-reading lab; its full reference architecture is not prescribed for every small application. |
| [TheAlgorithms / C-Sharp](https://github.com/TheAlgorithms/C-Sharp) | 8,215 | Later algorithms practice; no implementation source was imported. |
| [C-Sharp-Algorithms](https://github.com/aalhour/C-Sharp-Algorithms) | 6,167 | Alternative algorithm/data-structure reference. |
| [.NET Developer Roadmap](https://github.com/milanm/DotNet-Developer-Roadmap) | 3,762 | Particularly relevant .NET progression by topic/seniority despite fewer stars than broad resources. Paid bundles are not required or imported. |
| [Awesome Distributed Systems](https://github.com/zhenlohuang/awesome-distributed-systems) | 956 | Additional reading discovery; its last push was in 2023, so current technology recommendations need independent verification. |

AI-For-Beginners was included in the metadata comparison but excluded from this first path because AI is outside the selected C#-to-backend/systems scope.

## Resulting editorial decisions

1. Order by conceptual prerequisites: language/state → async/ownership → HTTP/data/security → operational evidence → distributed failure/consistency/design.
2. Keep mechanisms and trade-offs central. Learning every framework on a popular diagram is not the goal.
3. Author original cases for Sensei: integer division, list aliasing, deferred queries, cancellation uncertainty, owner isolation, cache staleness, duplicate delivery, majority partitions and durable answer submission.
4. Put open reasoning in saved explanation/self-review and manual labs. Use binary checks only when assumptions make the outcome well-defined.
5. Link primary technical references: Microsoft Learn, PostgreSQL, RabbitMQ, RFC 9110, AWS's outbox guidance and original Raft/CAP papers. Never cite a star count as an answer key.

The GitHub API reports `NOASSERTION` or no license field for several repositories. That does not establish permission to redistribute their contents. This increment uses external repositories for discovery and comparison only; no external text, image, flashcard deck or code file is bundled. The lessons and examples are original Codex-assisted drafts with direct references and complete review copies.

## Reference checks

[Reference URL checks](research/reference-checks.json) retain the automated HEAD results for 42 distinct primary URLs. Three HEAD requests failed or timed out (RFC 9110 and two PostgreSQL pages); all three were subsequently opened successfully through the browser search tool. The CAP PDF has an imperfect text extraction, so its primary PDF is provided directly for review. A reachable URL alone is not technical or human rubric approval.
