# MedGraph — Project Overview

Status: **MVP features implemented, not yet deployed** (see the [roadmap](DEVELOPMENT_ROADMAP.md)).
Last updated: 2026-12-01.

## 1. Vision

MedGraph is a Medical Knowledge Graph Learning Platform for medical and healthcare students.
Knowledge is organised as connected concepts, not only as standalone articles.

> "Learn medical knowledge through connections, not isolated information."

MedGraph is **educational**. It does not diagnose, recommend treatment, or replace clinical judgement.
Every learner-facing page that shows medical content carries this notice.

## 2. Users and roles

| Role | Can do |
|---|---|
| Student | Browse published knowledge, study lessons, explore the graph, take quizzes, keep notes, bookmarks and highlights, track progress |
| Teacher | Everything a Student can, plus author content, organise topics, manage references, quizzes and relationships |
| Administrator | Everything a Teacher can, plus manage users and roles, specialties and subjects, moderation, audit logs |

**Medical reviewer** is a permission, not a fourth role. An Administrator grants it to a Teacher or
Administrator who is qualified to approve medical content. Nobody can approve content they wrote or edited.
See assumption A3.

## 3. MVP scope

A student can register, log in, browse specialties → subjects → chapters → topics, read lessons,
explore the graph, open related concepts, see references and illustrations, bookmark, take notes,
take quizzes and track progress.

An administrator can manage users, specialties, subjects and chapters, knowledge, relationships and
references, review and publish content, and see content history and audit logs.

**Out of scope for the MVP:** AI tutor, RAG, semantic search, AI-generated content (Phase 7);
Neo4j; native mobile apps; payments; multi-tenant organisations; real-time collaboration.

## 4. Repository state found in Phase 0

| Item | Finding |
|---|---|
| Source code | None. The folder held only `AGENTS.md` |
| Version control | Not a git repository |
| `.NET SDK` | 9.0.304 only (ASP.NET Core 8.0 and 9.0 runtimes) |
| Node.js / npm | 22.17.1 / 11.11.0 |
| Docker | CLI 29.4.0, Compose 5.1.2; daemon was **not running** |
| PostgreSQL | Local PostgreSQL 18 client installed; something is listening on port 5432 |

Consequences for Phase 1 are listed as prerequisites in
[DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md#prerequisites-before-phase-1).

## 5. Headline finding: Graph Nexus

Graph Nexus must **not be integrated in its current form**. Its repository states that it was
reconstructed from a commercial library (KeyLines by Cambridge Intelligence), it has no
repository licence, it contains a script that alters that product's expiry checks, and the default
branch's package entry point imports files that are not committed. Details, evidence and the proposed
alternative are in [GRAPH_LIBRARY_EVALUATION.md](GRAPH_LIBRARY_EVALUATION.md).

The library choice is an **open decision for the project owner**. Nothing has been substituted.

## 6. Assumptions

These were needed to complete the design. Please confirm or correct them.

| # | Assumption |
|---|---|
| A1 | A **lesson** is the published content of a knowledge item. A **topic** is an ordered list of lessons. There is no separate lesson entity. |
| A2 | A subject belongs to exactly one primary specialty. Knowledge items can belong to many specialties. |
| A3 | Approval needs the medical reviewer permission and the reviewer must not have written or edited the content. |
| A4 | Self-registration always creates a Student. Teachers and Admins are promoted by an Admin. The first Admin is created from environment variables. |
| A5 | UI and content language is English for the MVP. UI strings are kept in one place so another language can be added. |
| A6 | Students see only published content. Teachers can preview drafts they are allowed to edit. |
| A7 | Learning completion is declared by the student; mastery signals come only from quiz results. |
| A8 | A single deployment serving one organisation. |
| A9 | Content from external sources is used only where its licence permits the intended use. |

## 7. Medical content policy

1. A version cannot be published without at least one reference.
2. A relationship cannot be published without at least one reference and a reviewer decision.
   Reviewers may publish several items in one action only after seeing each in full and confirming they checked it; every
   item still gets its own review record.
3. Seed and imported content enters as **unapproved**. No script may mark content published. **One exception, approved
   2026-12-01:** `content/demo.mjs` publishes its own fictional, non-medical `[DEMO]` data on a local computer, through a
   temporary reviewer account named as automatic and deactivated afterwards.
4. References are entered from the source itself. DOIs, authors and dates are never invented; unknown fields stay empty.
5. Each published version records its approver, publication date and next review date.
6. Relationships state their certainty: established, context-dependent, or uncertain.
7. AI-generated content (future) stays unapproved until a qualified person reviews it.
8. **Exception, approved 2026-12-01:** an administrator may let signed-in users read lessons that are still waiting for
   review, and their proposed relationships as a graph, in a separate read-only area that warns on every page. Off by default. It approves and publishes nothing,
   and the library, knowledge graph, quizzes and progress never include them. Intended for trials, not for real students.

### Source licensing

OpenStax *Anatomy and Physiology 2e* is a natural candidate for the demo domain, but the pages checked on
2026-12-01 ([preface](https://openstax.org/books/anatomy-and-physiology-2e/pages/preface),
[introduction](https://openstax.org/books/anatomy-and-physiology-2e/pages/1-introduction)) state:

- licence **CC BY-NC-SA 4.0** (non-commercial, share-alike, attribution required), and
- no use in training or **ingestion into large language models or generative AI offerings** without prior written permission.

So it must not be fed to an AI to produce seed content, it cannot support a commercial product without
permission, and it would need permission before any Phase 7 retrieval feature. It can still be cited as a
reference by human authors. The starter drafts in [content/](../content/README.md) summarise CDC and WHO web pages in new wording. The terms of
those pages have **not** been checked.

`content/anatomy.mjs` copies names and definitions unchanged from the Uberon `human-view` ontology, whose licence is
CC BY 3.0 (checked 2026-12-01 on the OBO Foundry page and in the project repository). No other source has been
licence-checked for import.

## 8. Documents

| Document | Contents |
|---|---|
| [ARCHITECTURE.md](ARCHITECTURE.md) | System design, module boundaries, security, infrastructure |
| [GRAPH_LIBRARY_EVALUATION.md](GRAPH_LIBRARY_EVALUATION.md) | Graph Nexus inspection and alternatives |
| [DATABASE_DESIGN.md](DATABASE_DESIGN.md) | ERD, tables, constraints, seed plan |
| [API_SPECIFICATION.md](API_SPECIFICATION.md) | REST contracts |
| [UI_UX_SPECIFICATION.md](UI_UX_SPECIFICATION.md) | Design system and page map |
| [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md) | Phases, acceptance criteria, risks, open decisions |
| [DEPLOYMENT.md](DEPLOYMENT.md) | Production setup, migrations, backup, smoke checklist |
| [QA_REPORT.md](QA_REPORT.md) | What was verified, defects fixed, open risks |
