# MedGraph — Development Roadmap

Phases run in order. A phase starts only after the previous one is verified and approved.

| Phase | State |
|---|---|
| 0 Discovery and planning | Done |
| 1 Foundation | Done |
| 2 Knowledge management | Done except **media (images)** and the demo content import |
| 3 Knowledge graph | Done |
| 4 Learning experience | Done |
| 5 Quality | Reviewed ([QA report](QA_REPORT.md)). Open: accessibility audit, other browsers and devices, concurrent-user load |
| 6 Deployment | Configuration, scripts and documentation ready and verified locally. **Not deployed**: needs a host, domain and certificate ([guide](DEPLOYMENT.md)) |
| 7 AI expansion | Out of MVP |

## Prerequisites before Phase 1

- [ ] Confirm decisions D1–D4.
- [x] Install the .NET 10 SDK.
- [ ] Upgrade Node.js to ≥ 22.22 or a current LTS (or stay on React Router 7).
- [x] Start Docker Desktop and confirm `docker info` succeeds.
- [x] Initialise git with a `.gitignore` (`main` plus feature branches).

## Every phase

Plan → list files → implement in small steps → test → fix → verify in the running app → update docs →
report done and remaining. A phase is done only when its acceptance criteria are demonstrated.

## Phase 1 — Foundation

Work, in order:
1. Repository skeleton, `.gitignore`, `.env.example`, solution and Vite project, lint and format.
2. Compose `db`; DbContext, naming conventions, interceptors, `Initial` migration, reference seed.
3. Problem-details errors, logging, health checks, Swagger.
4. Identity, JWT, refresh rotation, policies, rate limiting, bootstrap admin, audit service.
5. Frontend design tokens, shared components, layouts, auth pages, guarded routes, profile.
6. Generated API types; `migrate`, `api`, `web` containers.
7. Tests and architecture tests.

Accept when: frontend and backend start; database connects; register, login, refresh and logout work;
the role matrix is tested (401/403); token reuse revokes the family; Swagger is reachable;
`docker compose up` starts a healthy stack from a clean volume.

## Phase 2 — Knowledge management

Taxonomy → references → media and storage → knowledge items and versions → workflow and reviews →
search → management UI, review queue, user management, audit view → learner browse pages → demo import.

Accept when: an admin creates a specialty with no code change; content is organised; a teacher submits;
a different qualified reviewer approves and publishes; self-approval and publishing without a reference are
refused; students see only published content; editing leaves the published version intact; concurrent edits
conflict instead of overwriting.

## Phase 3 — Knowledge graph

Entry condition: **D1 decided** and the chosen library's API verified against its installed types.

Relation types and relations with review → traversal and graph endpoints → management UI → adapter and
mapper with tests → explorer (canvas, selection, expand, search, filters, path, list view) → lesson links.

Accept when: data comes only from the API; rendering matches the response; selection, expansion, search,
filters, path, depth limit and reset work; unpublished data never reaches students; loading, empty, error
and truncated states exist; a 300-node view stays usable (measured and recorded).

## Phase 4 — Learning experience

Lesson reader additions → progress → bookmarks, notes, highlights → quiz authoring and publishing →
attempts, autosave, scoring → results → dashboard.

Accept when: state survives reload; scoring tests cover every question type and edge case; no response
before submission contains answers or explanations; another user's data is inaccessible; dashboard figures
match database records.

## Phase 5 — Quality assurance

Consistency, architecture and security review; authorisation matrix; constraint tests; accessibility and
responsive checks at 360, 768, 1024 and 1440; query plans for search and graph; end-to-end flows; docs.

Accept when: no critical defects; protected resources reject unauthorised access; primary student and admin
flows pass automated end-to-end tests.

## Phase 6 — Deployment

Production Dockerfiles, Nginx with HTTPS and security headers, secrets, persistent volumes, backups with a
**tested restore**, migration procedure, logging, smoke tests, `DEPLOYMENT.md`.

Deploying to a real server requires the owner's explicit approval and target details.

## Phase 7 — AI expansion (not in MVP)

Only on explicit request. Needs source licences that permit AI use, evaluation of answer quality, and human
review of all generated content.

## Known gaps

- Selection lists (specialties, topics) show the first 100 entries.
- Leaving an editor through in-app links does not warn about unsaved text (closing or reloading the page does).
- Highlighting works with a pointer or keyboard text selection within one paragraph.

- Library search sorts by title or date, not relevance.
- Refresh tokens are never purged.
- Reviewers may verify a source they created; only content approval enforces independence.

## Technical risks

| ID | Risk | Impact | Mitigation |
|---|---|---|---|
| T1 | Graph Nexus provenance and licence; default branch cannot be imported | Legal exposure; Phase 3 blocked | Do not integrate; decide D1; adapter isolates the library |
| T2 | No qualified medical reviewer available | Nothing can be published; demo looks empty | Name reviewers early (D2); start with a small dataset |
| T3 | Source licences restrict commercial or AI use | Content must be removed or rewritten | Record licence and AI-use per source; check before authoring (D3) |
| T4 | Writing 50–100 sourced concepts is substantial manual work | Schedule slip | Build tools first; grow content topic by topic from Phase 2 |
| T5 | Toolchain gaps (no .NET 10 SDK, Node too old for React Router 8, Docker stopped, port 5432 busy) | Phase 1 blocked or confusing failures | Prerequisite checklist; host port 5433 |
| T6 | Very new major versions (.NET 10 packages, Vite 8, TypeScript 6/7) | Incompatibilities | Pin versions; prove the skeleton builds first |
| T7 | Highly connected nodes make unreadable graphs | Poor main feature | Server caps, filters, truncation notice, measured tests |
| T8 | Answer leakage in quizzes | Assessment invalid | Separate DTOs; tests inspect raw JSON |
| T9 | Token or authorisation flaws | Account or content compromise | Rotation, deny-by-default, matrix tests, review in Phase 5 |
| T10 | Content JSON schema changes | Old lessons fail to render | `content_schema_version` with explicit upgraders |
| T11 | Storage provider churn (MinIO community archived) | Rework | Storage interface; local default; decide D5 before production |

## Open decisions

| ID | Question | Recommendation | Needed by |
|---|---|---|---|
| D1 | Which graph library? | Cytoscape.js; do not use Graph Nexus | Phase 3 (ideally now) |
| D2 | Who are the medical reviewers, and is author ≠ reviewer acceptable? | At least one qualified reviewer besides the authors; keep the rule | Phase 2 |
| D3 | Commercial or non-commercial project, and which sources? | Decide before writing content | Phase 2 |
| D4 | Language of UI and content: English, Vietnamese, or both? | One for the MVP; English assumed | Phase 1 |
| D5 | Production file storage? | Managed S3-compatible service, or SeaweedFS if self-hosted (evaluate) | Phase 6 |
| D6 | Hosting target and domain? | Single Linux host with Compose for the MVP | Phase 6 |
| D7 | Treat `CONTAINS` purely as the inverse of `PART_OF`? | Yes | Phase 3 |
| D8 | Review-needed threshold (70 %) and partial credit rules? | As documented | Phase 4 |
| D9 | Email verification and password reset? Neither is in the requested features and both need an email provider | Add password reset before real users; admin-assisted until then is not yet specified | Phase 6 |
