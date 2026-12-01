# MedGraph — Architecture

The backend modules (except Media) and the React frontend are implemented. Related: [DATABASE_DESIGN.md](DATABASE_DESIGN.md), [API_SPECIFICATION.md](API_SPECIFICATION.md).

## 1. Overview

A **modular monolith**: one React SPA, one ASP.NET Core API, one PostgreSQL database.

```mermaid
flowchart LR
  B[Browser: React SPA] -->|HTTPS| N[Nginx]
  N -->|static files| W[Frontend build]
  N -->|/api| A[MedGraph.API]
  A --> M[Modules]
  M --> I[Infrastructure]
  I --> P[(PostgreSQL + pgvector)]
  I --> S[(File storage: local or S3-compatible)]
```

Why: one team, one deployable, transactional consistency between content, graph and review.
Module boundaries keep a later split possible. Neo4j is not needed: traversals are shallow (depth ≤ 3,
path length ≤ 6) and capped.

## 2. Technology and versions

| Area | Choice | Note |
|---|---|---|
| Runtime | **.NET 10 LTS** | .NET 8 and 9 reached end of support on 2026-11-10 ([Microsoft announcement](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/)). SDK must be installed |
| Data access | EF Core 10.0.x, Npgsql provider 10.0.x, EFCore.NamingConventions | Match major versions to the runtime |
| Auth | ASP.NET Core Identity + JWT bearer | |
| Validation | FluentValidation | |
| API docs | Swashbuckle.AspNetCore | Swagger UI, disabled or protected in production |
| Database | PostgreSQL 18 (`pgvector/pgvector` image) | Extensions: `pg_trgm`, `unaccent`; `vector` deferred to Phase 7 |
| Frontend | React 19, Vite 8, Tailwind CSS 4 | |
| TypeScript | **5.9** | `openapi-typescript` and `typescript-eslint` do not yet accept 7 (the former not 6 either) |
| Routing | React Router 7 | 8.x requires Node ≥ 22.22.0 |
| Server state | TanStack Query | |
| Client state | Zustand, only for auth session and graph view state | |
| Forms | React Hook Form + Zod | |
| Graph | Cytoscape.js 3.35 with `cytoscape-fcose` | MIT; behind the [Graph Adapter](GRAPH_LIBRARY_EVALUATION.md#7-isolation-the-graph-adapter) |

Exact versions are pinned in lock files at Phase 1.

### Additional dependencies and why

| Dependency | Reason |
|---|---|
| Tiptap | Structured rich-text editing and read-only rendering from JSON, so no raw HTML is stored or injected |
| openapi-typescript, openapi-fetch | Types generated from the API contract, and a small client checked against them |
| lucide-react, @fontsource-variable/inter | Icons, and the self-hosted typeface the design uses |
| Tiptap table, subscript and superscript extensions | Editing every element the lesson format allows |
| Serilog | Structured logs |
| EFCore.NamingConventions | `snake_case` tables and columns |
| AWSSDK.S3 (when S3 storage is enabled) | Standard S3 client |
| xUnit, Testcontainers.PostgreSql, Vitest, Testing Library, Playwright | Tests against real PostgreSQL and a real browser |

Not used: MediatR, AutoMapper and FluentAssertions 8+ (commercial licensing terms), generic repositories,
CQRS or event-sourcing frameworks.

## 3. Repository layout

```
MedGraph/
  AGENTS.md
  docker-compose.yml          .env.example          .gitignore
  frontend/
    src/
      app/                    router, providers, layouts
      components/ui/          shared design-system components
      features/<feature>/     pages, components, hooks, api, schemas
        graph/adapters/       only place allowed to import the graph library
      lib/                    http client, auth, query client
      types/api.d.ts          generated from OpenAPI
  backend/
    MedGraph.sln
    MedGraph.API/             controllers, middleware, DI composition, Program.cs
    MedGraph.Modules/         one project, one folder per module
      <Module>/Domain/        entities, enums, domain rules
      <Module>/Application/   services, DTOs, validators
      <Module>/Contracts/     what other modules may use
    MedGraph.Infrastructure/  DbContext, EF configurations, migrations, seeders, storage, tokens
    MedGraph.Shared/          result/error types, paging, clock, current user
  tests/
    MedGraph.UnitTests/  MedGraph.IntegrationTests/  e2e/
  deployment/                 Dockerfiles, nginx, scripts
  docs/
```

## 4. Layers

| Layer | Location | May depend on |
|---|---|---|
| Presentation | `MedGraph.API` | Modules, Infrastructure (composition only), Shared |
| Application | `Modules/*/Application` | own Domain, other modules' Contracts, Shared, EF Core abstractions |
| Domain | `Modules/*/Domain` | Shared only |
| Infrastructure | `MedGraph.Infrastructure` | Modules, Shared |

Controllers bind input, call one application service and map the result. No rules in controllers.

Persistence: one `MedGraphDbContext` implements a narrow interface per module
(for example `IKnowledgeDbContext`) exposing only that module's sets. This avoids a repository layer
while keeping ownership visible. The cost is that Application code depends on EF Core; accepted.

## 5. Module boundaries

| Module | Owns (tables) | Responsibility | Uses |
|---|---|---|---|
| Identity | users, roles, user_roles and other Identity tables, refresh_tokens | Accounts, tokens, profile, reviewer permission | — |
| Specialties | specialties, subjects, chapters, topics, topic_knowledge_items | Taxonomy and ordering | Knowledge |
| Knowledge | knowledge_types, knowledge_items, knowledge_aliases, knowledge_versions, knowledge_specialties, content_reviews | Content, versions, workflow, review records, search | References, Media, Specialties |
| References | reference_sources, knowledge_references | Sources and citations | — |
| Media | media_assets, knowledge_version_media | Upload, validation, storage, licence metadata | — |
| KnowledgeGraph | relation_types, knowledge_relations, relation_references | Relationships, their review, traversal | Knowledge (incl. review records), References |
| Learning | learning_progress, learning_activities, bookmarks, notes, highlights | Study state, dashboard | Knowledge, Assessment |
| Assessment | quizzes, questions, quiz_options, quiz_attempts, quiz_attempt_answers | Authoring, attempts, scoring | Knowledge (incl. review records), Learning |
| Administration | audit_logs | Audit trail, admin overview, user administration endpoints | Contracts of all modules |

Rules:

1. A module writes only its own tables.
2. Cross-module access goes through `Contracts` interfaces. Where a join is needed for performance
   (graph and search), Knowledge exposes a **read-only** published-content query.
3. A module never references another module's Domain or Application namespace. Contracts hold interfaces and DTOs only, so two modules may use each other's contracts.
4. Every module records audit entries through the Administration contract.
5. Architecture tests fail the test run on a forbidden namespace reference.

Implementation notes:

- Review records are owned by Knowledge; KnowledgeGraph and Assessment write them through `IReviewLog`.
- Modules report dashboard counts through `IDashboardContributor`, so Administration reads no other module's tables.
- Learning and Assessment use each other only through contracts (quiz history one way, scores the other).

- Identity entities derive from the ASP.NET Core Identity store types, the one exception to "Domain depends only on Shared".
- References declares `IVersionVisibility`, implemented by Knowledge, so it can protect sources cited by published content.
- Knowledge also uses Identity (display names) and Specialties contracts; Specialties uses `IKnowledgeLookup` for topic lessons.
- The `knowledge_references` to `knowledge_versions` foreign key is configured with the version entity.

## 6. Content workflow

```mermaid
stateDiagram-v2
  [*] --> Draft
  Draft --> Submitted: author submits
  Submitted --> Draft: author withdraws
  Submitted --> UnderReview: reviewer claims
  UnderReview --> Draft: changes requested (comment required)
  UnderReview --> Rejected: rejected (comment required)
  UnderReview --> Approved: reviewer, not the author
  Approved --> Draft: reopened (approval voided)
  Approved --> Published: reviewer or admin publishes
  Published --> Superseded: newer version published
  Rejected --> [*]
```

- Status belongs to a **version**. Editing a published item creates a new draft; the published one stays visible.
- Content is editable only in Draft.
- Publishing is one transaction: check references → supersede old version → set the item's published pointer → audit.
- Relationships follow the same states with their own review records.
- Archiving an item hides it and its edges from learners without deleting history.

## 7. Cross-cutting concerns

### Authentication and authorisation
- Access token: JWT, 15 minutes, kept in memory only.
- Refresh token: random, 14 days, `HttpOnly; Secure; SameSite=Strict` cookie scoped to `/api/v1/auth`; only its hash is stored; rotated on every use; reuse revokes the whole token family.
- Refresh and logout also require a custom header and an allowed `Origin` (CSRF defence).
- Deactivating a user or changing roles revokes refresh tokens; access tokens expire within 15 minutes.
- Policies: `Authenticated`, `ContentAuthor`, `MedicalReviewer`, `AdminOnly`, plus resource checks (own draft, own note). Fallback policy denies anonymous access.
- Rate limiting and account lockout on authentication endpoints.

### Input, output and files
- FluentValidation on every write DTO; Zod mirrors the rules in the UI.
- Rich text is validated against an allow-list of node and mark types; link schemes limited to `https` and `mailto`.
- Uploads: allow-listed image types verified by content signature, size limit, generated object keys. SVG is rejected in the MVP.

### Errors and logging
- RFC 9457 `application/problem+json` from one exception handler; stable `code` and `traceId`.
- Serilog JSON logs with correlation id. Passwords, tokens and note bodies are never logged.
- `audit_logs` records privileged actions in the same transaction as the change.

### Consistency and performance
- Optimistic concurrency through PostgreSQL `xmin`, surfaced as `ETag` / `If-Match`.
- Graph traversal: breadth-first, one query per depth level, node cap applied server-side, `truncated` flag returned.
- All I/O is asynchronous with cancellation tokens. No caching layer until measurements justify it.

### Storage
`IFileStorage` has a local-volume implementation for development and an S3-compatible one for production.
MinIO's community repository is reported archived in 2026, so it is not the default
([repository](https://github.com/minio/minio)); provider choice is decision D5.

## 8. Infrastructure

| Compose service | Notes |
|---|---|
| `db` | PostgreSQL + pgvector, named volume (PostgreSQL 18 images mount `/var/lib/postgresql`), health check, host port **5433** to avoid the local 5432 |
| `migrate` | The API image run with `--migrate`: applies migrations and reference data using the schema-owner role, then grants the restricted role. `api` waits for success |
| `api` | Non-root container, health endpoints |
| `web` | Unprivileged Nginx serving the frontend build and proxying `/api`, with a content security policy; TLS and HSTS in production. JSON is never compressed there, because that would weaken ETags |

Production settings are in `docker-compose.prod.yml`; see [DEPLOYMENT.md](DEPLOYMENT.md). Configuration comes from environment variables. `.env` is git-ignored; `.env.example` has placeholders only.
The API refuses to start in production with a missing or weak signing key.

## Frontend

`src/api` holds the only HTTP client (token attach, single-flight refresh serialised across tabs, problem details to
`ApiError`). Server data lives in TanStack Query; only the session and toasts are global client state. List filters
and graph queries live in the address. Lesson text is rendered to React elements from an allow-list, never as HTML.
Pages load on demand, and the graph library and editor download only when used.

## 9. Testing

| Level | Focus |
|---|---|
| Unit | Workflow state machine, scoring, graph traversal, relation normalisation, DTO-to-view-model mapper |
| Integration | API + real PostgreSQL: authorisation matrix, constraints, publish transaction, no answer leakage |
| Architecture | Module dependency rules |
| UI | Component tests for forms and states; Playwright for the main student and admin flows |
