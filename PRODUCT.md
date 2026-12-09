# Sensei++

## Current client scope — 6 December 2026

Material reading and concept knowledge are separate. Learn shows actual material states and resume/bookmark actions; Profile shows concept estimates and concept pages with descriptions and associated materials. Reading never raises a knowledge estimate. Materials can cover multiple concepts, and concepts can have several materials. See [the implemented reading/concept model](docs/40-materials-and-concepts.md).

The client separates Learn (reading and topic discovery), Practice, Interviews and Profile. The new online practice preview provides an RU/EN message-acknowledgement mini-lesson, an editable component model with failure experiments, a C# DI repair laboratory with isolated compilation and behavioral tests, and HTTP retry cases. Mini-lessons show one step at a time; standalone exercises use a laboratory workspace. Drafts persist on the server. New content remains Draft until editorial review; existing packs are not automatically published. See [the runtime and release boundaries](docs/46-practice-scenarios.md).

Each concept has two independent estimates. Practice uses only a new transfer case, with reduced evidence weight when assistance is used. Work experience uses explicit agent updates from real own-project code checks and approved corporate reports. Neither channel changes the other. Reading and learning steps do not change either estimate. The old schema-1 practice/sync writes are retired; new exercises require the online web client.

Personal and Work accounts are separate. Work accounts belong to one company and provide the knowledge base, private reading state, account settings and company/project management according to current authority. Platform Admins review company requests, create companies and provision initial managers; managers provision employees and manage direct project assignments. Existing Personal emails require owner consent before transition, except verified emails on a company domain approved by a platform Admin. Private history is recovered through a verified personal email and remains unavailable to company roles. There is no team entity or inherited team access. Personal Practice, interview preparation, code-check history and knowledge estimates remain private. Work also provides video interviews for observers, project leads, and organization managers to interview invited candidates; saved results belong only to their creating Work account. See [Work candidate interviews](docs/52-work-interviews.md). See [company onboarding](docs/b2b/company-onboarding.md) and [the account and organization model](docs/b2b/organizations-and-accounts.md). GitLab repository permission has its own authorization boundary. Work code review now precedes the existing questionnaire; optional minor patch previews and unchecked HOTFIX integrate with final report cards. See [the review implementation](docs/49-work-code-review.md). Reflect and Experience remain retired.

Profile editing saves a display name, a built-in robot/mentor avatar and a searchable catalog specialization. Technology stack is derived from synced work code references with source links, independently of answer scores. Manual stack entry and custom avatar uploads are unavailable.

Sensei++ is a graduation project for the professional development of software developers. It connects technical materials, practical exercises, code-understanding checks and concept knowledge.

Final-check report cards now extend the current agent quiz: leads receive final Q/A and AI feedback, observers receive only title/summary, and Personal can retain generic interview bullets beside separate experience changes. Work sending and Personal saving are independent. See [report-card scope and acceptance](docs/48-report-cards.md); the staged-code review and unchecked HOTFIX extension is described in [the review implementation](docs/49-work-code-review.md).

Work checks can use approved GitLab issues and supporting context from GitLab.com or configured self-managed instances. Provider-neutral adapters keep source identity, approval and report access separate from GitLab transport. Reports preserve the exact approved snapshot and require current source access. See [GitLab task context and setup](docs/53-gitlab-task-context.md).

## People and purpose

Students and working developers can learn without employment, access to an employer repository, or an external AI provider. The initial content favors C#/.NET, while the learning model supports other technical domains. The product acts as a teacher and a senior engineering colleague: it helps people explain mechanisms, practice reasoning, retain useful knowledge, and preserve the context behind their decisions.

## Core loop

1. Start with a technical material, practical exercise or code-understanding check.
2. Explain or apply the relevant reasoning; inspect feedback and unresolved questions.
3. Practice a gap and return later to check recall or transfer.
4. Review saved results and changes to concept estimates.

Learning, practice, interviews and the knowledge profile share one Personal account. Work accounts use separate identities and a company scope. Private records belong to their owner; learning results distinguish checked answers, self-assessment, assistance, and optional model interpretation.

## Durable commitments

- Preserve provenance and uncertainty. Exposure, a read material, and a single answer do not establish complete competence.
- Keep factual approval with the user. Model feedback does not certify knowledge or approve an achievement.
- Support short, recoverable sessions and useful learning without mandatory daily streaks.
- Allow the user to inspect context before external AI processing; basic learning does not require employer code or paid AI.
- Support saved learning and later synchronization without confusing local persistence with server confirmation.

## Brand direction

The creator explicitly chose an interface maximally similar to Duolingo, with sky blue replacing green as the primary brand color. The current web identity uses a white canvas, rounded tactile controls, cheerful colored navigation, and Sensei++'s own blue robot mentor. Green remains a semantic success signal. The authoritative visual system is [DESIGN.md](DESIGN.md).

## Scope and truth

The product does not certify complete understanding, replace tests or human review, fabricate business impact, or rank people by commits, XP, or a universal competence score. Dashboard path links are navigation to learning, practice and the knowledge profile; their appearance does not establish assessed progression.

This file records product intent, not proof that every requirement has shipped. Behavioral detail and acceptance criteria remain in [the product brief](docs/inputs/product-brief.md) and [the domain analysis and requirements](docs/12-domain-analysis-and-requirements.md). Neither planning document alone establishes current implementation status.
