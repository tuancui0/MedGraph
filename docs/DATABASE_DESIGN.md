# MedGraph — Database Design

PostgreSQL 18. **Implemented:** every table below except media (eight EF migrations, see section 5).

## 1. Conventions

| Rule | Detail |
|---|---|
| Names | `snake_case`, plural tables. `references` is a reserved word, so the table is `reference_sources` |
| Keys | `id uuid` primary key on every table, generated in the application with `Guid.CreateVersion7()`. Join tables also have `id` plus a unique constraint on the pair. Identity's composite-key tables keep Identity's keys |
| Timestamps | `created_at`, `updated_at` as `timestamptz` (UTC) on every table, set by a save interceptor |
| Soft delete | `deleted_at` on taxonomy nodes and reference_sources (later: media, quizzes, questions, notes). Concepts use `archived_at`. Users are deactivated with `is_active`. Unique indexes are partial |
| Immutable | knowledge_versions (once out of Draft), content_reviews, quiz_attempts after submission, audit_logs |
| Enums | `text` with the C# member name (for example `UnderReview`) and a `check` constraint. Lower-case values shown below for unbuilt tables are provisional. User-configurable vocabularies are tables |
| Concurrency | `xmin` as row version |
| Deletes | Foreign keys are `restrict` by default; `cascade` only for pure children (options, answers, aliases, tokens, join rows) |

## 2. ERD

### 2.1 Identity and taxonomy

```mermaid
erDiagram
  users ||--o{ user_roles : has
  roles ||--o{ user_roles : grants
  users ||--o{ refresh_tokens : holds
  specialties ||--o{ subjects : contains
  subjects ||--o{ chapters : contains
  chapters ||--o{ topics : contains
  topics ||--o{ topic_knowledge_items : orders
  knowledge_items ||--o{ topic_knowledge_items : listed_in
  specialties ||--o{ knowledge_specialties : tags
  knowledge_items ||--o{ knowledge_specialties : tagged
```

### 2.2 Knowledge, references, media, graph

```mermaid
erDiagram
  knowledge_types ||--o{ knowledge_items : classifies
  knowledge_items ||--o{ knowledge_aliases : known_as
  knowledge_items ||--|{ knowledge_versions : versioned
  knowledge_versions ||--o{ content_reviews : reviewed
  knowledge_versions ||--o{ knowledge_references : cites
  reference_sources ||--o{ knowledge_references : cited
  knowledge_versions ||--o{ knowledge_version_media : shows
  media_assets ||--o{ knowledge_version_media : used
  relation_types ||--o{ knowledge_relations : types
  knowledge_items ||--o{ knowledge_relations : source
  knowledge_items ||--o{ knowledge_relations : target
  knowledge_relations ||--o{ relation_references : evidenced
  reference_sources ||--o{ relation_references : supports
  knowledge_relations ||--o{ content_reviews : reviewed
  quizzes ||--o{ content_reviews : reviewed
```

### 2.3 Learning, assessment, audit

```mermaid
erDiagram
  users ||--o{ learning_progress : tracks
  knowledge_items ||--o{ learning_progress : studied
  users ||--o{ learning_activities : history
  users ||--o{ bookmarks : saves
  knowledge_items ||--o{ bookmarks : saved
  users ||--o{ notes : writes
  knowledge_items ||--o{ notes : about
  users ||--o{ highlights : marks
  knowledge_versions ||--o{ highlights : in
  quizzes ||--|{ questions : contains
  questions ||--o{ quiz_options : offers
  knowledge_items |o--o{ questions : assesses
  topics |o--o{ quizzes : covers
  users ||--o{ quiz_attempts : takes
  quizzes ||--o{ quiz_attempts : attempted
  quiz_attempts ||--o{ quiz_attempt_answers : records
  questions ||--o{ quiz_attempt_answers : answers
  users |o--o{ audit_logs : acts
```

## 3. Tables

`id`, `created_at`, `updated_at` are omitted below. `?` marks nullable.

### Identity

| Table | Columns | Constraints and indexes |
|---|---|---|
| users | email, normalized_email, password_hash, display_name, is_active, is_medical_reviewer, last_login_at?, Identity columns | unique normalized_email |
| roles | name, normalized_name | unique normalized_name |
| user_roles | user_id, role_id | PK (user_id, role_id) |
| refresh_tokens | user_id, token_hash, family_id, expires_at, used_at?, revoked_at?, replaced_by_id?, user_agent? | unique token_hash; index (user_id), (family_id) |

Identity's claim, login and token tables are mapped with the same naming.

### Specialties

| Table | Columns | Constraints and indexes |
|---|---|---|
| specialties | name, normalized_name, slug, description?, color_token?, icon?, sort_order, deleted_at? | unique slug; unique normalized_name (live rows) |
| subjects | specialty_id, name, normalized_name, slug, description?, sort_order, deleted_at? | unique (specialty_id, slug) and (specialty_id, normalized_name) (live rows) |
| chapters | subject_id, name, normalized_name, slug, description?, sort_order, deleted_at? | as subjects, per subject |
| topics | chapter_id, name, normalized_name, slug, description?, sort_order, deleted_at? | as subjects, per chapter |
| topic_knowledge_items | topic_id, knowledge_item_id, sort_order | unique (topic_id, knowledge_item_id) |

A node with live children cannot be archived until they are moved or archived.

### Knowledge

| Table | Columns | Constraints and indexes |
|---|---|---|
| knowledge_types | code, normalized_code, name, description?, color_token, icon, is_active | unique normalized_code |
| knowledge_items | knowledge_type_id, slug, canonical_name, normalized_name, current_published_version_id?, archived_at?, created_by | unique slug (all rows); unique (knowledge_type_id, normalized_name) where not archived; trigram GIN on normalized_name |
| knowledge_aliases | knowledge_item_id, alias, normalized_alias | unique (knowledge_item_id, normalized_alias); trigram GIN |
| knowledge_versions | knowledge_item_id, version_number, status, title, summary, content `jsonb`, content_schema_version, search_title, search_summary, search_body, search_vector (generated), change_note?, origin (`Human`,`Import`,`Ai`), created_by, contributor_ids `uuid[]`, submitted_at?, approved_by?, approved_at?, published_by?, published_at?, review_due_at? | unique (knowledge_item_id, version_number); one open and one published version per item (partial unique); GIN on search_vector; checks: approver not a contributor, published rows are approved |
| knowledge_specialties | knowledge_item_id, specialty_id, is_primary | unique pair; partial unique (knowledge_item_id) where is_primary |
| content_reviews | knowledge_version_id?, knowledge_relation_id?, quiz_id?, reviewer_id, decision (`Claimed`,`ChangesRequested`,`Rejected`,`Approved`,`Published`,`Reopened`,`Retired`), comment? | check exactly one target; index on each |
| content_settings | show_unreviewed (boolean) | single row (check on a fixed id); absent means off; changes are audited |

`normalized_name` = lower-cased, unaccented, whitespace-collapsed. The creation screen also lists similar
names and aliases to prevent duplicate concepts.

**Seed knowledge types:** Concept, Organ, Disease, Symptom, Drug, AnatomyStructure,
PhysiologicalProcess, Procedure, Other. Administrators can add more.

#### `content` JSONB (schema version 1)

```json
{
  "learningObjectives": [{ "id": "uuid", "text": "string" }],
  "introduction": { "type": "doc", "content": [] },
  "mainTheory":   { "type": "doc", "content": [] },
  "keyConcepts":  [{ "id": "uuid", "term": "string", "explanation": "string", "knowledgeItemId": "uuid|null" }]
}
```

Rich-text fields hold ProseMirror/Tiptap JSON; every block has a stable `blockId`. Title and summary are
columns. Illustrations, related knowledge and references come from relational tables, not from this JSON.
Maximum size 1 MB.

### References and media

| Table | Columns | Constraints and indexes |
|---|---|---|
| reference_sources | type (`Book`,`JournalArticle`,`Guideline`,`Website`,`Other`), title, normalized_title, authors `jsonb`, container_title?, publisher?, publication_year?, edition?, volume?, issue?, pages?, doi?, normalized_doi?, isbn?, url?, accessed_on?, license_name?, license_url?, usage_notes?, ai_use (`Unknown`,`Permitted`,`Prohibited`), created_by, verified_by?, verified_at?, deleted_at? | unique normalized_doi (live rows); check: at least one of doi, isbn, url, publisher; trigram GIN on normalized_title |
| knowledge_references | knowledge_version_id, reference_source_id, locator?, note?, sort_order | unique (version, source, locator) with nulls not distinct |
| media_assets | storage_provider, object_key, original_file_name, content_type, size_bytes, sha256, width?, height?, alt_text, caption?, license_name, license_url?, attribution, source_url?, uploaded_by, deleted_at? | unique object_key; index sha256 |
| knowledge_version_media | knowledge_version_id, media_asset_id, sort_order, caption_override? | unique pair |

`ai_use` defaults to `unknown`; Phase 7 may only index sources marked `permitted`.

### Knowledge graph

| Table | Columns | Constraints and indexes |
|---|---|---|
| relation_types | code, label, inverse_label, description, is_symmetric, canonical_type_id? , color_token, is_active | unique code |
| knowledge_relations | source_item_id, target_item_id, relation_type_id, context?, context_key, certainty (`Established`,`ContextDependent`,`Uncertain`), evidence_note?, status, created_by, contributor_ids `uuid[]`, submitted_at?, approved_by?, approved_at?, published_at?, replaces_relation_id? | check source <> target; one open and one published row per (source, target, type, context_key); indexes (source, status), (target, status), type; checks: approver not a contributor, published rows are approved |
| relation_references | knowledge_relation_id, reference_source_id, locator?, note? | unique (relation, source, locator) with nulls not distinct |

**Direction rules** (applied by the application on write):

- Seed types: `PART_OF`, `CONTAINS`, `CAUSES`, `ASSOCIATED_WITH`, `REGULATES`, `TREATS`, `HAS_SYMPTOM`, `LOCATED_IN`, `CONTRAINDICATED_FOR`.
- `CONTAINS` has `canonical_type_id = PART_OF`: it is stored as `PART_OF` with ends swapped, so one fact is never two edges. If authors need a "contains" meaning that is not the inverse of "part of", clear the mapping (decision D7).
- Symmetric types (`ASSOCIATED_WITH`) store the smaller id as source.

A published relation is immutable. A correction is a new row with `replaces_relation_id`; publishing it
retires the old one. Statuses: Draft, Submitted, UnderReview, Approved, Published, Rejected, Retired.
Learners see an edge only when the relation **and both items** are published and not archived.

### Learning

| Table | Columns | Constraints and indexes |
|---|---|---|
| learning_progress | user_id, knowledge_item_id, status (`in_progress`,`completed`), first_viewed_at, last_viewed_at, completed_at?, completed_version_id? | unique (user, item); index (user, status) |
| learning_activities | user_id, type (`LessonViewed`,`LessonCompleted`,`LessonReopened`,`QuizSubmitted`,`BookmarkAdded`), knowledge_item_id?, quiz_attempt_id?, occurred_at | index (user, occurred_at desc) |
| bookmarks | user_id, knowledge_item_id | unique pair |
| notes | user_id, knowledge_item_id, body, deleted_at? | index (user, item) |
| highlights | user_id, knowledge_version_id, field, block_id, start_offset, end_offset, quoted_text, color, comment? | check end > start; index (user, version) |

- Topic and chapter progress are computed, not stored.
- A completed lesson with a newer published version is shown as "updated since you completed it".
- Highlights belong to a version; after an update they are listed with their quoted text rather than repositioned.
- **Needs review** (computed): across the user's latest submitted attempt per quiz, a knowledge item scores below 70 % of available points. Time spent and graph clicks are ignored. Threshold is configurable (D8).

### Assessment

| Table | Columns | Constraints and indexes |
|---|---|---|
| quizzes | title, description?, topic_id?, status (`Draft`,`Submitted`,`Published`,`Archived`), pass_score_percent, time_limit_seconds?, max_attempts?, shuffle_questions, shuffle_options, created_by, contributor_ids `uuid[]`, published_by?, published_at? | index (topic_id, status); check publisher not a contributor |
| questions | quiz_id, knowledge_item_id?, type (`SingleChoice`,`MultipleChoice`,`TrueFalse`,`Matching`,`FillBlank`), prompt, explanation, points, sort_order | check points > 0; replaced as a set, past attempts keep snapshots |
| quiz_options | question_id, text, match_id?, match_text?, is_correct, sort_order | unique match_id |
| quiz_attempts | quiz_id, user_id, status (`InProgress`,`Submitted`,`Expired`), started_at, deadline_at?, submitted_at?, snapshot `jsonb`, score?, max_score?, passed? | one in-progress attempt per user and quiz; index (user, started_at desc) |
| quiz_attempt_answers | quiz_attempt_id, question_id (snapshot id, no foreign key), knowledge_item_id?, response `jsonb`, is_correct?, points_awarded?, points_possible | unique (attempt, question) |

- `snapshot` freezes questions and answer key at start, so later edits never change past results. It is never returned before submission.
- Matching: `match_id` is a separate random id for the right-hand side, so ids reveal nothing.
- Fill-in-the-blank: accepted answers are options with `is_correct = true`, compared after trimming, case folding and whitespace collapsing.
- Scoring: choice and true/false are all-or-nothing; matching and fill-blank award points per correct pair or blank (D8).
- Publishing a quiz requires an explanation and a valid answer key per question, approved by a medical reviewer who did not write or edit it.
- `contributor_ids` lists everyone who created or edited the record; it enforces the no-self-approval rule. A new draft copied from **unpublished** text inherits its contributors; one copied from published (already approved) text does not.

### Administration

| Table | Columns | Constraints and indexes |
|---|---|---|
| audit_logs | actor_id?, action, entity_type, entity_id?, summary `jsonb`, ip_address?, trace_id, occurred_at | index (entity_type, entity_id, occurred_at desc), (actor_id, occurred_at desc). Append-only: the application database role has no UPDATE or DELETE on it |

### Future (Phase 7, not created)

`ai_conversations`, messages and embedding tables with `vector` columns. Dimensions depend on the model chosen then.

## 4. Search

The application stores lower-cased, accent-free copies of title, summary and content text. PostgreSQL derives
`search_vector` from them (weights A, B, C) with the language-neutral `simple` configuration, so no
`unaccent` extension and no stemming are used. Learner search matches published versions, plus substrings of
concept names and aliases. Duplicate suggestions use trigram similarity.

## 5. Migrations

| Order | Migration | Contents | State |
|---|---|---|---|
| 1 | `InitialIdentity` | `pg_trgm`, Identity, refresh tokens, audit_logs | Applied |
| 2 | `Specialties` | specialties, subjects, chapters, topics | Applied |
| 3 | `References` | reference_sources, knowledge_references | Applied |
| 4 | `Knowledge` | types, items, aliases, specialties, versions, reviews, topic_knowledge_items, remaining foreign keys | Applied |
| 5 | `KnowledgeGraph` | relation types, relations, relation references; review records gain relationship and quiz targets | Applied |
| 6 | `LearningAndAssessment` | quizzes, questions, options, attempts, answers, progress, activities, bookmarks, notes, highlights | Applied |
| 7 | `IndexNames` | Names partial indexes after the rule they enforce | Applied |
| 8 | `UnreviewedAccess` | Adds `content_settings` | Applied |
| later | Media | | Planned |

Each schema change ships with its EF migration and an update to this file. Migrations are applied by the
`migrate` job, never automatically by a production API instance. Destructive changes need a backup step and
a written rollback.

Splitting migrations by phase refines the master prompt's "initial migrations": tables are created when the
code that uses them is built and tested.

## 6. Seed data

| Layer | Contents | Environment |
|---|---|---|
| Reference data (idempotent) | roles, knowledge types, relation types | all |
| Bootstrap admin | from `ADMIN_EMAIL`, `ADMIN_PASSWORD`, only if no admin exists | all |
| Example taxonomy | Anatomy, Physiology, Pathology, Pharmacology, Biochemistry, Microbiology, Cardiology, Neurology as editable rows | demo |
| Demo content | Target 50–100 concepts, 100–200 relations, 10–20 references, 30–50 questions on cardiovascular, nervous, respiratory, digestive and musculoskeletal systems | demo |

Demo content is versioned JSON imported through the same services as manual entry. It enters as **Draft or
Submitted** and becomes visible only after a qualified reviewer approves it. Every item names its source.
Automated tests use synthetic fixtures with obviously non-medical names, in a separate test database.
