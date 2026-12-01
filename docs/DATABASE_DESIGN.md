# MedGraph — Database Design

Status: proposed in Phase 0. Entity classes, EF Core configurations, migrations and seeders are written
from this document starting in Phase 1. PostgreSQL 18.

## 1. Conventions

| Rule | Detail |
|---|---|
| Names | `snake_case`, plural tables. `references` is a reserved word, so the table is `reference_sources` |
| Keys | `id uuid` primary key on every table, generated in the application with `Guid.CreateVersion7()`. Join tables also have `id` plus a unique constraint on the pair. Identity's composite-key tables keep Identity's keys |
| Timestamps | `created_at`, `updated_at` as `timestamptz` (UTC) on every table, set by a save interceptor |
| Soft delete | `deleted_at timestamptz null` on: users, specialties, subjects, chapters, topics, knowledge_items, reference_sources, media_assets, quizzes, questions, notes. EF global query filters; unique indexes are partial (`where deleted_at is null`) |
| Immutable | knowledge_versions (once out of Draft), content_reviews, quiz_attempts after submission, audit_logs |
| Enums | `text` with a `check` constraint. User-configurable vocabularies are tables |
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
| users | email, normalized_email, password_hash, display_name, is_active, is_medical_reviewer, last_login_at?, deleted_at?, Identity columns | unique normalized_email (all rows) |
| roles | name, normalized_name | unique normalized_name |
| user_roles | user_id, role_id | PK (user_id, role_id) |
| refresh_tokens | user_id, token_hash, family_id, expires_at, used_at?, revoked_at?, replaced_by_id?, user_agent? | unique token_hash; index (user_id), (family_id) |

Identity's claim, login and token tables are mapped with the same naming.

### Specialties

| Table | Columns | Constraints and indexes |
|---|---|---|
| specialties | name, slug, description?, color_token?, icon?, sort_order, deleted_at? | unique slug, unique lower(name) among live rows |
| subjects | specialty_id, name, slug, description?, sort_order, deleted_at? | unique (specialty_id, slug); index (specialty_id, sort_order) |
| chapters | subject_id, title, slug, summary?, sort_order, deleted_at? | unique (subject_id, slug) |
| topics | chapter_id, title, slug, summary?, sort_order, deleted_at? | unique (chapter_id, slug) |
| topic_knowledge_items | topic_id, knowledge_item_id, sort_order | unique (topic_id, knowledge_item_id) |

A node with live children cannot be archived until they are moved or archived.

### Knowledge

| Table | Columns | Constraints and indexes |
|---|---|---|
| knowledge_types | code, name, description?, color_token, icon, is_active | unique code |
| knowledge_items | knowledge_type_id, slug, canonical_name, normalized_name, current_published_version_id?, archived_at?, created_by, deleted_at? | unique slug; unique (knowledge_type_id, normalized_name) among live rows; trigram GIN on normalized_name; FK to version is deferrable |
| knowledge_aliases | knowledge_item_id, alias, normalized_alias | unique (knowledge_item_id, normalized_alias); trigram GIN |
| knowledge_versions | knowledge_item_id, version_number, status, title, summary, content `jsonb`, content_schema_version, search_vector, change_note?, origin (`human`,`import`,`ai`), created_by, contributor_ids `uuid[]`, submitted_at?, approved_by?, approved_at?, published_by?, published_at?, review_due_at? | unique (knowledge_item_id, version_number); partial unique (knowledge_item_id) where status in (Draft, Submitted, UnderReview, Approved); partial unique (knowledge_item_id) where status = Published; GIN on search_vector; check approved_by not in contributor_ids; check published rows have approved_by and published_at |
| knowledge_specialties | knowledge_item_id, specialty_id, is_primary | unique pair; partial unique (knowledge_item_id) where is_primary |
| content_reviews | knowledge_version_id?, knowledge_relation_id?, quiz_id?, reviewer_id, decision (`claimed`,`changes_requested`,`rejected`,`approved`,`published`,`retired`), comment? | check exactly one target; index on each target. `quiz_id` is added by the Phase 4 migration |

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
| reference_sources | type (`book`,`journal_article`,`guideline`,`website`,`other`), title, authors `jsonb`, container_title?, publisher?, publication_year?, edition?, volume?, issue?, pages?, doi?, isbn?, url?, accessed_on?, license_name?, license_url?, usage_notes?, ai_use (`permitted`,`prohibited`,`unknown`), verified_by?, verified_at?, deleted_at? | unique lower(doi) when present; check at least one of doi, isbn, url, publisher; trigram GIN on title |
| knowledge_references | knowledge_version_id, reference_source_id, locator?, note?, sort_order | unique (version, source, locator) with nulls not distinct |
| media_assets | storage_provider, object_key, original_file_name, content_type, size_bytes, sha256, width?, height?, alt_text, caption?, license_name, license_url?, attribution, source_url?, uploaded_by, deleted_at? | unique object_key; index sha256 |
| knowledge_version_media | knowledge_version_id, media_asset_id, sort_order, caption_override? | unique pair |

`ai_use` defaults to `unknown`; Phase 7 may only index sources marked `permitted`.

### Knowledge graph

| Table | Columns | Constraints and indexes |
|---|---|---|
| relation_types | code, label, inverse_label, description, is_symmetric, canonical_type_id? , color_token, is_active | unique code |
| knowledge_relations | source_item_id, target_item_id, relation_type_id, context?, context_hash (generated), certainty (`established`,`context_dependent`,`uncertain`), evidence_note?, status, origin, created_by, contributor_ids `uuid[]`, approved_by?, approved_at?, published_at?, review_due_at?, replaces_relation_id? | check source <> target; partial unique (source, target, type, context_hash) where status in (Draft, Submitted, UnderReview, Approved); separate partial unique on the same columns where status = Published; indexes (source_item_id, status), (target_item_id, status), (relation_type_id); check approved_by not in contributor_ids |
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
| learning_activities | user_id, activity_type (`lesson_viewed`,`lesson_completed`,`lesson_reopened`,`quiz_submitted`,`bookmark_added`), knowledge_item_id?, quiz_attempt_id?, occurred_at | index (user, occurred_at desc) |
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
| quizzes | title, description?, topic_id?, status (`draft`,`submitted`,`published`,`archived`), pass_score_percent, time_limit_seconds?, max_attempts?, shuffle_questions, shuffle_options, origin, created_by, contributor_ids `uuid[]`, published_by?, published_at?, deleted_at? | index (topic_id, status); check published_by not in contributor_ids |
| questions | quiz_id, knowledge_item_id?, type (`single_choice`,`multiple_choice`,`true_false`,`matching`,`fill_blank`), prompt, explanation, points, sort_order, settings `jsonb`, deleted_at? | check points > 0; index (quiz_id, sort_order) |
| quiz_options | question_id, text, match_id?, match_text?, is_correct, sort_order | unique match_id |
| quiz_attempts | quiz_id, user_id, status (`in_progress`,`submitted`,`expired`), started_at, deadline_at?, submitted_at?, snapshot `jsonb`, score?, max_score?, passed? | partial unique (user, quiz) where status = in_progress; index (user, submitted_at desc) |
| quiz_attempt_answers | quiz_attempt_id, question_id, response `jsonb`, is_correct?, points_awarded? | unique (attempt, question) |

- `snapshot` freezes questions and answer key at start, so later edits never change past results. It is never returned before submission.
- Matching: `match_id` is a separate random id for the right-hand side, so ids reveal nothing.
- Fill-in-the-blank: accepted answers are options with `is_correct = true`, compared after trimming, case folding and whitespace collapsing.
- Scoring: choice and true/false are all-or-nothing; matching and fill-blank award points per correct pair or blank (D8).
- Publishing a quiz requires an explanation and a valid answer key per question, approved by a medical reviewer who did not write or edit it.
- `contributor_ids` lists everyone who created or edited the record; it enforces the no-self-approval rule.

### Administration

| Table | Columns | Constraints and indexes |
|---|---|---|
| audit_logs | actor_id?, action, entity_type, entity_id?, summary `jsonb`, ip_address?, trace_id, occurred_at | index (entity_type, entity_id, occurred_at desc), (actor_id, occurred_at desc). Append-only: the application database role has no UPDATE or DELETE on it |

### Future (Phase 7, not created)

`ai_conversations`, messages and embedding tables with `vector` columns. Dimensions depend on the model chosen then.

## 4. Search

`search_vector` = weighted title (A), summary (B) and plain text of the content (C), built by the
application at save time, using an `unaccent`-aware text search configuration. Name and alias lookup uses
trigram similarity. Learner search joins only `current_published_version_id`.

## 5. Migrations

1. Phase 1: `Initial` — extensions, Identity, refresh tokens, audit_logs.
2. Phase 2: taxonomy, knowledge, references, media, reviews.
3. Phase 3: relation types, relations, relation references.
4. Phase 4: learning and assessment.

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
