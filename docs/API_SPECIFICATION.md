# MedGraph — API Specification (v1)

Status: proposed in Phase 0. From Phase 1 the generated OpenAPI document is the executable contract;
this file is updated in the same change as any contract change.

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
| 400 | Malformed or invalid input |
| 401 | Missing or expired credentials |
| 403 | Authenticated but not allowed |
| 404 | Not found, **or not visible to this user** (drafts, others' notes) |
| 409 | Uniqueness or state conflict (`invalid_state_transition`, `duplicate_concept`) |
| 412 / 428 | Stale or missing `If-Match` on versioned writes |
| 413 / 415 | Upload too large or wrong type |
| 422 | Valid shape, unmet domain rule (`reference_required`, `self_approval_forbidden`) |
| 429 | Rate limited, with `Retry-After` |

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

Cookie endpoints require header `X-MedGraph-Client: web` and an allowed `Origin`. Login errors do not reveal whether an email exists.

## 3. Taxonomy

| Method and path | Role | Description |
|---|---|---|
| GET `/specialties` | Any | List with counts |
| GET `/specialties/{id}` | Any | Detail with subjects |
| POST `/specialties`, PUT `/specialties/{id}` | Admin | |
| DELETE `/specialties/{id}` | Admin | Archive; 409 if it has live children |
| GET `/subjects?specialtyId=` , GET `/subjects/{id}` | Any | Detail includes chapters |
| POST, PUT, DELETE `/subjects[/{id}]` | Admin | |
| GET `/chapters?subjectId=` , GET `/chapters/{id}` | Any | Detail includes topics |
| POST, PUT, DELETE `/chapters[/{id}]` | Author | |
| GET `/topics?chapterId=` , GET `/topics/{id}` | Any | Detail includes ordered published lessons, own progress, quizzes |
| POST, PUT, DELETE `/topics[/{id}]` | Author | |
| PUT `/topics/{id}/knowledge` | Author | `{knowledgeItemIds: []}` replaces ordered list |
| PUT `/{specialties\|subjects\|chapters\|topics}/order` | as above | `{parentId?, orderedIds: []}` |

`{id}` on read endpoints also accepts the slug where it is globally unique (specialties, knowledge).

## 4. Knowledge

| Method and path | Role | Description |
|---|---|---|
| GET `/knowledge` | Any | Published. Filters `q, typeId, specialtyId, topicId` |
| GET `/knowledge/{id}` | Any | Published lesson |
| GET `/knowledge/{id}/related` | Any | Published neighbours grouped by relation type |
| GET `/knowledge/manage` | Author | All items; filters `status, authorId` |
| GET `/knowledge/duplicates?name=&typeId=` | Author | Similar names and aliases |
| POST `/knowledge` | Author | Create item and draft version 1 |
| PUT `/knowledge/{id}` | Author | Canonical name, type, aliases, specialties |
| DELETE `/knowledge/{id}` | Admin | Archive |
| GET `/knowledge/{id}/versions` | Author | History |
| POST `/knowledge/{id}/versions` | Author | New draft from published version; 409 if one is open |
| GET `/knowledge/{id}/versions/{versionId}` | Author | Full version |
| PUT `/knowledge/{id}/versions/{versionId}` | Author | Edit draft |
| PUT `.../versions/{versionId}/references` | Author | `[{referenceId, locator?, note?}]` |
| PUT `.../versions/{versionId}/media` | Author | `[{mediaId, caption?}]` |
| POST `.../{versionId}/submit` · `/withdraw` | Author | |
| POST `.../{versionId}/claim` · `/approve` · `/request-changes` · `/reject` | Reviewer | Comment required for the last two |
| POST `.../{versionId}/publish` | Reviewer or Admin | `{reviewDueAt?}`; requires approval and a reference |
| POST `.../{versionId}/reopen` | Reviewer | Approved → Draft |
| GET `/reviews/queue` | Reviewer | Submitted and under-review versions, relations, quizzes |
| GET `/knowledge-types` | Any | |
| POST, PUT `/knowledge-types[/{id}]` | Admin | |

Teachers edit versions they created; Admins may edit any draft. Anyone who edited a version cannot approve it.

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

## 5. References and media

| Method and path | Role | Description |
|---|---|---|
| GET `/references`, GET `/references/{id}` | Author | Learners get citations inside knowledge and graph responses |
| POST, PUT `/references[/{id}]` | Author | Editing a verified source clears verification |
| POST `/references/{id}/verify` | Reviewer | |
| DELETE `/references/{id}` | Admin | 409 if cited |
| POST `/media` | Author | `multipart/form-data`: file, altText, licenseName, attribution, sourceUrl? |
| GET `/media/{id}` · `/media/{id}/content` | Any | Content only if used by published content, or to Authors. `/content` returns bytes or a short-lived signed URL |
| PUT, DELETE `/media/{id}` | Author | Delete: 409 if used |

## 6. Knowledge graph

Learner responses contain only published items and relations. `includeUnpublished=true` is honoured for Authors.

| Method and path | Role | Query | Result |
|---|---|---|---|
| GET `/graph` | Any | `rootId?, specialtyId?, depth=1 (1–3), nodeTypes[], relationTypes[], limit=100 (≤300)` — one of `rootId` or `specialtyId` required | `GraphResponse` |
| GET `/graph/nodes/{id}` | Any | | `GraphNodeDetail` |
| GET `/graph/nodes/{id}/neighbors` | Any | `direction=both\|in\|out, nodeTypes[], relationTypes[], exclude[], limit=50 (≤100)` | `GraphResponse` |
| GET `/graph/search` | Any | `q (≥2 chars), nodeTypes[], specialtyId?, limit=10 (≤25)` | `GraphNode[]` |
| GET `/graph/path` | Any | `from, to, maxLength=4 (≤6), relationTypes[], directed=false` | `GraphPath` |

`exclude` is limited to 300 ids. A missing path returns 200 with `found: false`.

```ts
GraphNode = { id; slug; label; typeCode; summary; degree: number; specialtyIds: string[] }
GraphEdge = { id; sourceId; targetId; typeCode; label; directed: boolean;
              certainty: 'established'|'context_dependent'|'uncertain'; context?: string;
              status?: string /* preview only */ }
GraphResponse   = { rootId?: string; nodes: GraphNode[]; edges: GraphEdge[]; truncated: boolean; totalAvailable?: number }
GraphNodeDetail = { node: GraphNode;
                    related: { typeCode; label; direction: 'in'|'out'; certainty; context?; node: Ref; relationId }[];
                    references: Citation[] }
GraphPath       = { found: boolean; length?: number; nodes: GraphNode[]; edges: GraphEdge[] }
```

### Relationship management

| Method and path | Role | Description |
|---|---|---|
| GET `/graph/relation-types` | Any | |
| POST, PUT `/graph/relation-types[/{id}]` | Admin | |
| GET `/graph/relations` | Author | Filters `itemId, typeId, status` |
| GET, POST, PUT `/graph/relations[/{id}]` | Author | Includes references; editable in Draft only |
| DELETE `/graph/relations/{id}` | Owner (draft) / Admin | Draft is deleted; published is retired |
| POST `/graph/relations/{id}/{submit\|withdraw}` | Author | |
| POST `/graph/relations/{id}/{claim\|approve\|request-changes\|reject\|publish\|reopen}` | Reviewer (publish also Admin) | |

## 7. Learning

| Method and path | Role | Description |
|---|---|---|
| GET `/learning/dashboard` | Any | Counts, continue-learning, recent scores, needs review |
| GET `/learning/progress` | Any | By specialty → topic |
| GET `/learning/history` | Any | Paged activity |
| GET `/learning/review-topics` | Any | Items needing review with the evidence |
| PUT `/learning/knowledge/{id}/view` | Any | Records a visit |
| PUT / DELETE `/learning/knowledge/{id}/completion` | Any | Complete / reopen |
| GET `/bookmarks` | Owner | |
| PUT / DELETE `/bookmarks/{knowledgeItemId}` | Owner | Idempotent |
| GET `/notes?knowledgeItemId=` | Owner | |
| POST `/notes`, PUT / DELETE `/notes/{id}` | Owner | |
| GET `/highlights?knowledgeItemId=` | Owner | |
| POST `/highlights`, PUT / DELETE `/highlights/{id}` | Owner | |

All personal data is scoped to the token's user. No endpoint, including Admin ones, returns another user's notes.

## 8. Quizzes

| Method and path | Role | Description |
|---|---|---|
| GET `/quizzes` | Any | Published; filters `topicId, knowledgeItemId` |
| GET `/quizzes/{id}` | Any | Overview, **no questions or answers** |
| GET `/quizzes/manage`, GET `/quizzes/{id}/manage` | Author | Includes answer key |
| POST, PUT, DELETE `/quizzes[/{id}]` | Author | |
| POST, PUT, DELETE `/quizzes/{id}/questions[/{questionId}]` | Author | Draft quizzes only |
| POST `/quizzes/{id}/submit` · `/withdraw` | Author | Draft ↔ submitted |
| POST `/quizzes/{id}/publish` · `/request-changes` | Reviewer | Publish approves a submitted quiz; not by a contributor |
| POST `/quizzes/{id}/unpublish` · `/archive` | Author or Admin | Unpublish returns to draft for editing |
| POST `/quizzes/{id}/attempts` | Any | Start or resume → `AttemptView` |
| GET `/quizzes/attempts` | Owner | History |
| GET `/quizzes/attempts/{attemptId}` | Owner | `AttemptView`, or `AttemptResult` once submitted |
| PUT `/quizzes/attempts/{attemptId}/answers/{questionId}` | Owner | Autosave |
| POST `/quizzes/attempts/{attemptId}/submit` | Owner | Scores once; repeating returns the same result. Late answers are ignored |

```ts
AttemptView   = { attemptId; deadlineAt?; questions: {
                    id; type; prompt; points;
                    options?: { id; text }[];
                    matchChoices?: { id; text }[];
                    blankCount?: number;
                    response?: Response }[] }   // no isCorrect, explanation or pairing
Response      = { optionIds?: string[]; pairs?: { optionId; matchId }[]; texts?: string[] }
AttemptResult = { score; maxScore; passed; submittedAt;
                  questions: (QuestionView & { response; correct: Response; isCorrect; pointsAwarded; explanation; knowledgeItem?: Ref })[] }
```

## 9. Administration and operations

| Method and path | Role | Description |
|---|---|---|
| GET `/admin/dashboard` | Admin | Real counts: users, content by status, pending reviews, overdue reviews |
| GET `/admin/audit-logs` | Admin | Filters `actorId, entityType, entityId, action, from, to` |
| GET `/health/live`, `/health/ready` | Anon | Outside `/api/v1` |

Teachers see their own drafts and queues through the management endpoints above.

Swagger UI at `/swagger` in development.
