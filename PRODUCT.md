# Sensei++

## Current client scope — 3 December 2026

Material reading and concept knowledge are separate. Learn shows actual material states and resume/bookmark actions; Profile shows concept estimates and concept pages with descriptions and associated materials. Reading never raises a knowledge estimate. Materials can cover multiple concepts, and concepts can have several materials. See [the implemented reading/concept model](docs/40-materials-and-concepts.md).

The client separates Learn (reading and topic discovery), Practice (personal practical sessions, code-understanding checks and changes to topic estimates), Interviews and Profile. Practice includes code analysis, sequences/matching and short mixed tests using the existing exercise engine. These are guided exercises, not a code execution environment. Both practical results and synced code checks contribute to topic estimates; the interface preserves their separate sources.

Work is reserved for a future organization workspace: organization tasks and their linked completed or outstanding checks. It is not a personal work journal and is not exposed in the current navigation. No organization implementation is included in this change. Reflect and Experience remain retired.

Profile editing saves a display name, a built-in robot/mentor avatar and a searchable catalog specialization. Technology stack is derived from synced work code references with source links, independently of answer scores. Manual stack entry and custom avatar uploads are unavailable.

Sensei++ is a graduation project for the professional development of software developers. It connects technical learning, reflection on engineering work, and truthful accounts of personal experience.

## People and purpose

Students and working developers can learn without employment, access to an employer repository, or an external AI provider. The initial content favors C#/.NET, while the learning model supports other technical domains. The product acts as a teacher and a senior engineering colleague: it helps people explain mechanisms, practice reasoning, retain useful knowledge, and preserve the context behind their decisions.

## Core loop

1. Start with a technical topic, exercise, or engineering episode.
2. Explain or apply the relevant reasoning; inspect feedback and unresolved questions.
3. Practice a gap and return later to check recall or transfer.
4. Review and explicitly approve a particular version of an experience record before reusing its claims.

Learning, work reflection, and experience presentation share context. They are modes within one product rather than separate account types. Private records belong to their owner; learning results distinguish checked answers, self-assessment, assistance, and optional model interpretation.

## Durable commitments

- Preserve provenance and uncertainty. Exposure, a read material, and a single answer do not establish complete competence.
- Keep factual approval with the user. Model feedback never automatically acknowledges a change or approves an achievement.
- Support short, recoverable sessions and useful learning without mandatory daily streaks.
- Allow the user to inspect context before external AI processing; basic learning does not require employer code or paid AI.
- Support saved learning and later synchronization without confusing local persistence with server confirmation.

## Brand direction

The creator explicitly chose an interface maximally similar to Duolingo, with sky blue replacing green as the primary brand color. The current web identity uses a white canvas, rounded tactile controls, cheerful colored navigation, and Sensei++'s own blue robot mentor. Green remains a semantic success signal. The authoritative visual system is [DESIGN.md](DESIGN.md).

## Scope and truth

The product does not certify complete understanding, replace tests or human review, fabricate business impact, or rank people by commits, XP, or a universal competence score. Dashboard path links are navigation to learning, reflection, and experience; their appearance does not establish assessed progression.

This file records product intent, not proof that every requirement has shipped. Behavioral detail and acceptance criteria remain in [the product brief](docs/inputs/product-brief.md) and [the domain analysis and requirements](docs/12-domain-analysis-and-requirements.md). Neither planning document alone establishes current implementation status.
