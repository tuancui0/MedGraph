# MedGraph — API Specification (v1)

The generated OpenAPI document (`/swagger/v1/swagger.json`) is the executable contract; this file is updated in
the same change as any contract change.

| Sections | State |
|---|---|
| 2 auth and users, 3 taxonomy, 4 knowledge, 5 references, 6 graph, 7 learning, 8 quizzes, 9 administration | **Implemented** |
| 5 media, `/knowledge/{id}/related` | Planned (use `/graph/nodes/{id}` for related concepts) |

The frontend's types are generated from `frontend/openapi.json`, an export of the OpenAPI document
(`npm run gen:api`). Re-export it whenever a contract changes.

## 1. Conventions

- Base path `/api/v1`. JSON, `camelCase`, UTC ISO-8601 timestamps, UUID ids, enums as strings.
- `Authorization: Bearer <accessToken>`. Everything requires authentication unless marked **Anon**.
- Role column: **Anon**, **Any** (signed in), **Author** (Teacher or Admin), **Reviewer** (medical reviewer permission), **Admin**, **Owner** (resource owner).
- Successful responses return the DTO directly, without a wrapper.

### Pagination

`?page=1&pageSize=20&sort=name&q=` (`pageSize` maximum 100; `sort` is allow-listed, `-` prefix for descending).

```json
{ "items": [], "page": 1, "pageSize": 20, "totalCount": 0, "totalPages": 0 }
```

### Errors (`application/problem+json`)

```json
{
  "type": "https://medgraph/errors/validation",
  "title": "One or more fields are invalid.",
  "status": 400,
  "code": "validation_failed",
  "traceId": "string",
  "errors": { "email": ["Email is required."] }
}
```

| Status | Use |
|---|---|
| 200 / 201 / 204 | Success; 201 includes `Location` |
| 400 | Malformed or invalid input, including characters that cannot be stored (`invalid_characters`) |
| 401 | Missing or expired credentials |
| 403 | Authenticated but not allowed |
| 404 | Not found, **or not visible to this user** (drafts, others' notes) |
| 409 | Uniqueness or state conflict (`invalid_state_transition`, `duplicate_concept`) |
| 412 / 428 | Stale or missing `If-Match` on versioned writes |
| 413 / 415 | Upload too large or wrong type |
| 422 | Valid shape, unmet domain rule (`reference_required`, `self_approval_forbidden`) |
| 429 | Rate limited, with `Retry-After` |
| 503 | Database unavailable (`service_unavailable`), with `Retry-After` |

Editable resources return `ETag`; `PUT` and workflow actions require `If-Match`.

## 2. Auth and users

| Method and path | Role | Description |
|---|---|---|
| POST `/auth/register` | Anon | `{email, password, displayName}` → 201 session. Always Student |
| POST `/auth/login` | Anon | `{email, password}` → session; sets refresh cookie |
| POST `/auth/refresh` | Anon + cookie | Rotates cookie → session |
| POST `/auth/logout` | Anon + cookie | Revokes token family, clears cookie → 204 |
| GET `/auth/me` | Any | Current user |
| GET / PUT `/users/me` | Any | Profile |
| POST `/users/me/password` | Any | `{currentPassword, newPassword}`; revokes other sessions |
| GET `/admin/users` | Admin | Filter `q, role, isActive` |
| GET `/admin/users/{id}` | Admin | |
| PUT `/admin/users/{id}/roles` | Admin | `{roles: []}`; the last admin cannot be demoted |
| PUT `/admin/users/{id}/reviewer` | Admin | `{isMedicalReviewer}` |
| PUT `/admin/users/{id}/status` | Admin | `{isActive}`; not on oneself |

```ts
Session = { accessToken: string; expiresAt: string; user: User }
User    = { id; email; displayName; roles: ('Student'|'Teacher'|'Admin')[]; isMedicalReviewer: boolean }
```

Cookie endpoints require header `X-MedGraph-Client: web` and, when an `Origin` is sent, an allowed one (403 `untrusted_client`). A reused refresh token ends that sign-in, so a client must not refresh in parallel (for example from two tabs).
Passwords need 10+ characters with upper case, lower case and a digit; five failures lock the account for 15 minutes. Login errors do not reveal whether an email exists.

## 3. Taxonomy

| Method and path | Role | Description |
|---|---|---|
| GET `/specialties` | Any | List with counts |
| GET `/specialties/{id}` | Any | Detail with subjects |
| POST `/specialties`, PUT `/specialties/{id}` | Admin | |
| DELETE `/specialties/{id}` | Admin | Archive; 409 if it has live children |
| GET `/subjects?parentId=` , GET `/subjects/{id}` | Any | `parentId` is the specialty; detail includes chapters |
| POST, PUT, DELETE `/subjects[/{id}]` | Admin | |
| GET `/chapters?parentId=` , GET `/chapters/{id}` | Any | Detail includes topics |
| POST, PUT, DELETE `/chapters[/{id}]` | Author | |
| GET `/topics?parentId=` , GET `/topics/{id}` | Any | Detail: ordered published lessons; `entries` for authors |
| POST, PUT, DELETE `/topics[/{id}]` | Author | |
| PUT `/topics/{id}/knowledge` | Author | `{knowledgeItemIds: []}` replaces the ordered list; requires `If-Match` |
| PUT `/{specialties\|subjects\|chapters\|topics}/order` | as above | `{parentId?, orderedIds: []}` |

Specialty and knowledge reads also accept the slug. Create and update bodies: `{name, description?, slug?}` plus the parent id (`specialtyId`, `subjectId`, `chapterId`).

## 4. Knowledge

| Method and path | Role | Description |
|---|---|---|
| GET `/knowledge` | Any | Published. Filters `q, typeId, specialtyId, topicId` |
| GET `/knowledge/{id}` | Any | Published lesson |
| GET `/knowledge/{id}/related` | Any | Published neighbours grouped by relation type (planned, Phase 3) |
| GET `/knowledge/manage` | Author | All items; filters `status, typeId, authorId, q` |
| GET `/knowledge/{id}/manage` | Author | Identity, aliases, specialties, latest version; returns `ETag` |
| GET `/knowledge/duplicates?name=&typeId=` | Author | Similar names and aliases |
| POST `/knowledge` | Author | Create item and draft version 1 |
| PUT `/knowledge/{id}` | Author | Canonical name, type, aliases, specialties |
| DELETE `/knowledge/{id}` | Admin | Archive |
| GET `/knowledge/{id}/versions` | Author | History |
| POST `/knowledge/{id}/versions` | Author | New draft from published version; 409 if one is open |
| GET `/knowledge/{id}/versions/{versionId}` | Author | Full version |
| PUT `/knowledge/{id}/versions/{versionId}` | Author | Edit draft |
| PUT `.../versions/{versionId}/references` | Author | `{references: [{referenceId, locator?, note?}]}` |
| PUT `.../versions/{versionId}/media` | Author | `[{mediaId, caption?}]` |
| POST `.../{versionId}/submit` · `/withdraw` | Author | |
| POST `.../{versionId}/claim` · `/approve` · `/request-changes` · `/reject` | Reviewer | Comment required for the last two |
| POST `.../{versionId}/publish` | Reviewer or Admin | `{reviewDueAt?}`; requires approval and a reference |
| POST `.../{versionId}/reopen` | Reviewer | Approved → Draft |
| GET `/reviews/queue` | Reviewer | Submitted and under-review versions, excluding the caller's own |

There is no bulk review endpoint: the bulk review page calls claim, approve and publish for each item, with the
`If-Match` of the version it displayed, so every rule and history record applies per item.
| GET `/knowledge-types` | Any | |
| POST, PUT `/knowledge-types[/{id}]` | Admin | `If-Match` takes the `version` value from the list |

Teachers edit, submit and withdraw versions they created; Admins may do so for any draft. Anyone who edited a
version cannot review it.

**Concept identity** (name, aliases, type, specialties) may be changed by its creator only before first
publication and while the open version is a draft; afterwards by a medical reviewer; by an Admin at any time.
The slug is fixed after first publication.

Not yet returned by `KnowledgeDetail`: `media` and `viewer` (bookmark, progress). Topic detail returns
`lessons` (published) and, for authors, `entries` (all); progress and quizzes come later.

```ts
KnowledgeSummary = { id; slug; title; summary; type: TypeRef; specialties: Ref[]; publishedAt }
KnowledgeDetail  = KnowledgeSummary & {
  aliases: string[];
  version: { id; number; publishedAt; reviewDueAt?; approvedBy: string };
  content: LessonContentV1;
  media: Media[];
  references: Citation[];
  viewer: { isBookmarked: boolean; progress: 'not_started'|'in_progress'|'completed'; updatedSinceCompletion: boolean };
}
```

### Unreviewed lessons

Never-published lessons whose version is `Submitted` or `UnderReview`, readable only while switched on.

| Endpoint | Access | Notes |
|---|---|---|
| GET `/unreviewed/access` | Any | `{ enabled }`; false until changed |
| PUT `/unreviewed/access` | Admin | Body `{ enabled }`; audited |
| GET `/unreviewed/lessons` | Any | Paged. 404 while switched off |
| GET `/unreviewed/lessons/{id}` | Any | Content and citations only: no authors, notes or review comments. 404 while off or not waiting |
| GET `/unreviewed/graph` | Any | `GraphResponse` of up to 300 waiting concepts and the `Submitted`/`UnderReview` relationships between them. Drafts, rejected and published work are left out. 404 while off |

## 5. References and media

| Method and path | Role | Description |
|---|---|---|
| GET `/references`, GET `/references/{id}` | Author | Learners get citations inside knowledge responses |
| POST, PUT `/references[/{id}]` | Author | Editing clears verification. A source cited by published content is edited by reviewers or Admins only |
| POST `/references/{id}/verify` | Reviewer | |
| DELETE `/references/{id}` | Admin | 409 if cited |
| POST `/media` | Author | `multipart/form-data`: file, altText, licenseName, attribution, sourceUrl? |
| GET `/media/{id}` · `/media/{id}/content` | Any | Content only if used by published content, or to Authors. `/content` returns bytes or a short-lived signed URL |
| PUT, DELETE `/media/{id}` | Author | Delete: 409 if used |

## 6. Knowledge graph

Learner responses contain only published items and relationships. `includeUnpublished=true` is honoured for
Authors and ignored for everyone else. List parameters repeat the key (`nodeTypes=Organ&nodeTypes=Drug`).

| Method and path | Role | Query | Result |
|---|---|---|---|
| GET `/graph` | Any | `rootId?, specialtyId?, depth=1 (1–3), nodeTypes[], relationTypes[], limit=100 (2–300), includeUnpublished`; `rootId` or `specialtyId` required | `GraphResponse` |
| GET `/graph/nodes/{id}` | Any | `includeUnpublished` | `GraphNodeDetail` |
| GET `/graph/nodes/{id}/neighbors` | Any | `direction=Both\|In\|Out, nodeTypes[], relationTypes[], exclude[] (≤150), offset=0, limit=50 (1–100)` | `GraphResponse` |
| GET `/graph/search` | Any | `q (≥2 chars), nodeTypes[], specialtyId?, limit=10 (≤25)` | `GraphNode[]` |
| GET `/graph/path` | Any | `from, to, maxLength=4 (≤6), relationTypes[], directed=false` | `GraphPath` |

**Limits.** Large graphs are bounded on the server rather than paged by offset: a response holds at most
`limit` nodes and 1,500 edges and sets `truncated`. More of a neighbourhood is fetched with `neighbors`,
passing the ids already shown in `exclude` (at most 150, so the request line stays within server limits) and
`offset` to move past pages that bring nothing new around very busy concepts.
In specialty mode the most connected concepts come first and `totalAvailable` gives the full count.
Node detail lists at most 100 relationships. Path search stops after 5,000 visited concepts and then reports
`found: false, truncated: true`.

```ts
GraphNode = { id; slug; label; typeCode; summary; degree; specialtyIds: string[]; isPublished }
GraphEdge = { id; sourceId; targetId; typeCode; label; directed;
              certainty: 'Established'|'ContextDependent'|'Uncertain'; context: string|null; status }
GraphResponse   = { rootId: string|null; nodes; edges; truncated; totalAvailable: number|null }
GraphNodeDetail = { node: GraphNode;
                    related: { relationId; typeCode; label; direction: 'in'|'out'|'both'; certainty; context; node: NodeRef; references: Citation[] }[];
                    relatedTruncated; references: Citation[] }   // references of the published lesson
GraphPath       = { found; length: number|null; nodes; edges; truncated }
```

### Relationship management

| Method and path | Role | Description |
|---|---|---|
| GET `/graph/relation-types` | Any | |
| POST, PUT `/graph/relation-types[/{id}]` | Admin | `If-Match` takes the list item's `version` |
| GET `/graph/relations` | Author | Paged; filters `itemId, typeId, status` |
| GET, POST, PUT `/graph/relations[/{id}]` | Author | Body includes `references` and `replacesRelationId?` (must share a concept with the new one); the response shows it as `replaces`; editable in Draft by creator or Admin |
| DELETE `/graph/relations/{id}` | Creator or Admin (draft), Admin (published) | A never-reviewed draft is deleted; a published relationship is retired |
| POST `/graph/relations/{id}/{submit\|withdraw}` | Author | |
| POST `/graph/relations/{id}/{claim\|approve\|request-changes\|reject\|reopen}` | Reviewer | Comment required to request changes or reject |
| POST `/graph/relations/{id}/publish` | Reviewer or Admin | Needs a reference and two published concepts |

## 7. Learning

All data is scoped to the signed-in user. No endpoint, including Admin ones, returns another user's notes,
highlights, progress or attempts (404).

| Method and path | Description |
|---|---|
| GET `/learning/dashboard` | Counts, lessons to continue, recent attempts, concepts needing review |
| GET `/learning/progress` | By specialty and topic |
| GET `/learning/history` | Paged activity |
| GET `/learning/review-topics` | Concepts under 70 % on the latest attempt of each quiz |
| GET `/learning/knowledge/{id}` | `{isBookmarked, progress: 'NotStarted'\|'InProgress'\|'Completed', updatedSinceCompletion}` |
| PUT `/learning/knowledge/{id}/view` | Records a visit |
| PUT / DELETE `/learning/knowledge/{id}/completion` | Complete / reopen |
| GET `/bookmarks` · PUT / DELETE `/bookmarks/{knowledgeItemId}` | Idempotent |
| GET `/notes?knowledgeItemId=` · POST `/notes` · PUT / DELETE `/notes/{id}` | |
| GET `/highlights?knowledgeItemId=` · POST `/highlights` · PUT / DELETE `/highlights/{id}` | A highlight is `{field, blockId, startOffset, endOffset, quotedText, color}` on the current version |

## 8. Quizzes

| Method and path | Role | Description |
|---|---|---|
| GET `/quizzes`, GET `/quizzes/{id}` | Any | Published overviews with own attempt counts; **never questions or answers** |
| POST `/quizzes/{id}/attempts` | Any | Start or resume → `AttemptView` |
| GET `/quizzes/attempts` | Owner | Paged history |
| GET `/quizzes/attempts/{attemptId}` | Owner | Finalises an overdue attempt |
| PUT `/quizzes/attempts/{attemptId}/answers/{questionId}` | Owner | Autosave; 409 `attempt_closed` after submission or deadline |
| POST `/quizzes/attempts/{attemptId}/submit` | Owner | Scores once; repeating returns the same result |
| GET `/quizzes/manage`, GET `/quizzes/{id}/manage` | Author | Includes the answer key |
| POST `/quizzes`, PUT `/quizzes/{id}` | Author | Settings; draft only, creator or Admin |
| PUT `/quizzes/{id}/questions` | Author | Replaces the whole ordered list (up to 100) |
| POST `/quizzes/{id}/submit` · `/withdraw` · `/unpublish` · `/archive` | Author (creator or Admin) | |
| POST `/quizzes/{id}/publish` · `/request-changes` | Reviewer | Not by a contributor |

```ts
AttemptView = { attemptId; quizId; quizTitle; status; deadlineAt; serverTime;
                questions: AttemptQuestion[] | null;   // while in progress: no answer key, explanation or pairing
                result: AttemptResult | null }         // once finished
Response    = { optionIds: string[]|null; pairs: {optionId, matchId}[]|null; texts: string[]|null }
```

Question types: `SingleChoice`, `MultipleChoice`, `TrueFalse`, `Matching`, `FillBlank` (one blank per question).

## 9. Administration and operations

| Method and path | Role | Description |
|---|---|---|
| GET `/admin/dashboard` | Admin | `{metrics: {group, key, value}[]}` counted from the database |
| GET `/admin/audit-logs` | Admin | Paged; filters `actorId, entityType, entityId, action, from, to` |
| GET `/reviews/queue` | Reviewer | Lesson versions; relationships and quizzes are listed through their management endpoints |
| GET `/health/live`, `/health/ready` | Anon | Outside `/api/v1` |

Swagger UI at `/swagger` in development.
