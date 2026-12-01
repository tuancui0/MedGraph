# MedGraph — QA and Deployment Review

Date: 2026-12-01. Branch `feature/backend-foundation`, uncommitted working tree.

## Verdict

The automated checks pass and a production-like stack was verified **on a local Windows machine with Docker**
using a self-signed certificate and synthetic data. **Nothing has been deployed to a real server.** Before real
users, close the items under "Not verified" and "Open risks".

## Results

| Check | Result |
|---|---|
| Backend unit tests | 54 passed |
| Backend integration tests (PostgreSQL 18) | 63 passed |
| Frontend tests | 28 passed |
| Type check, lint, production build | Clean |
| Known vulnerable packages (NuGet, npm audit) | None reported |
| Browser tests, installed Chrome, production stack | 16 of 16 passed |
| Smoke test, production stack over HTTPS (clean volume) | 29 of 29 passed |
| Smoke test, local stack over HTTP | 27 of 27 passed |

## What was checked

| Area | How |
|---|---|
| Authorisation | Every operation in the OpenAPI document called anonymously and as a student; review and admin operations as a teacher without permission |
| Input and error handling | Several thousand malformed requests over every operation; unknown routes, methods, oversized bodies; database outage |
| Concurrency | Six identical requests at once: view, complete, bookmark, sign-in, start quiz, save answer, publish |
| Database | Unique, check and foreign-key rules attacked with raw SQL; upgrade of existing data from an earlier schema; model matches migrations |
| Workflows (browser) | Roles, curriculum, reference, lesson, review and publication, relationship review, topic ordering, quiz authoring, registration, study, graph, quiz, progress after reload and sign-in |
| Responsive | No sideways scrolling on 17 pages at 360, 768, 1024 and 1440 px; phone menu and graph sheet |
| Operations | Exposure, non-root users, read-only filesystem, API recreation, full restart, repeated migration, database outage, backup, restore, refusal of a damaged backup, secrets absent from logs |

The operations drills ran before the last fixes (database outage response, narrow-screen header, graph
expansion); the scripts they exercise have not changed since. After the outage fix, recovery was checked by an
integration test and not repeated on the production stack.

**Later change, same day (unreviewed material area, migration `UnreviewedAccess`):** backend 54 unit and 64
integration tests and 31 frontend tests passed; type check, lint and build were clean; 16 of 16 browser tests passed on
a local HTTP stack, plus a one-off browser check of the new area (off, on, off; no sideways scrolling at 360, 768 and
1440 px). The production stack, smoke tests and vulnerability scans were not repeated; the table above predates it.
After adding the unreviewed graph: 65 integration and 32 frontend tests passed, 16 of 16 browser tests passed again,
and the one-off browser check covered the graph (drawing, selection, lesson link, three widths).

After adding bulk review (frontend only): 36 frontend tests passed, type check, lint and build were clean, 16 of 16
browser tests passed, and a one-off browser run on a throwaway stack published 173 lessons and 222 relationships
through the bulk page with no failures. Backend tests were not rerun because backend code did not change.

## Defects found and fixed

| # | Severity | Defect | Fix and regression check |
|---|---|---|---|
| 1 | High | Cached notes and progress stayed in the browser after a session expired or another account signed in on the same tab | Cache cleared when the account changes (`session.test.tsx`) |
| 2 | High | Production web container failed to start: it could not write its own configuration | File ownership (production stack start) |
| 3 | Medium | A null character in any text field, or an empty graph filter, caused 21 distinct server errors | 400 response; blank filters ignored (hostile-input test) |
| 4 | Medium | Simultaneous lesson views failed with 409; the same pattern affected completion, bookmarks and quiz start | Retry on duplicate, single-statement delete (concurrency test) |
| 5 | Medium | After a mistyped password, signing in from two places at once failed | Single-statement update (concurrency test) |
| 6 | Medium | Graph expansion stalled near 200 concepts around a busy node although thousands remained | Neighbour paging (API and explorer tests, load measurement) |
| 7 | Medium | A "correction" could retire an unrelated relationship, and reviewers were not shown what would be retired | Must share a concept; shown before publishing (graph test) |
| 8 | Medium | The API contract declared nullable objects as non-null, so type checks could not protect the frontend | Contract export corrected (type check) |
| 9 | Medium | Every page scrolled sideways on a narrow phone when the display name was long | Header truncation (browser test) |
| 10 | Medium | Database outage returned a generic 500 | 503 with `Retry-After` (outage test) |
| 11 | Medium | A quiz closed in another tab left the student unable to leave the question screen | Shows the result (`session.test.tsx`) |
| 12 | Low | Session renewal shared the sign-in rate limit, so a shared network address could be locked out by page loads | Separate limit (rate-limit test) |
| 13 | Low | Opening a lesson or expanding the graph refetched everything on screen | Targeted refresh |
| 14 | Low | Partial indexes had generated names that did not match the design | Rename migration `IndexNames` |
| 15 | Hardening | Nginx kept the API's old address after recreation; no container health checks; proxy trusted from any network; no TLS configuration | Dynamic resolution, health checks, trusted subnet, production configuration (operations drills) |

## Graph performance

Synthetic data: 5,008 concepts, about 14,900 relationships, one node with about 4,900 links. One user, local
machine; median of four calls.

| Request | Time |
|---|---|
| Specialty overview, 100 / 300 nodes | 614 / 354 ms |
| Neighbourhood of the busiest node, depth 1 / 3, 300 nodes | 100 / 78 ms |
| Neighbours, node details, search | 47–60 ms |
| Shortest path | about 110 ms |
| Explorer first drawing (100 nodes) | 1.8 s after navigation |
| Panning at 300 nodes, 323 edges | median frame 17 ms, 95th percentile 58 ms |

## Not verified

- A real server, real certificate, real DNS, or Linux host behaviour (including client addresses behind its networking).
- Load from many simultaneous users, and long-running stability.
- Accessibility audit (keyboard and screen reader) beyond labelled controls used by the tests.
- Firefox, Safari and real mobile devices; only desktop Chrome with emulated sizes.
- Penetration test and operating-system image scan.
- Renewal of certificates and scheduled backups, which must be set up on the host.

## Open risks

- **No password reset or email verification.** Registration is open.
- **No images in lessons:** the media module is not built.
- **No qualified medical review has happened.** All test content is synthetic; the platform ships with no medical content.
- Account lockout can be triggered deliberately; access tokens outlive deactivation by up to 15 minutes.
- No monitoring or alerting; a single host without redundancy.
- Selection lists show only the first 100 specialties or topics; leaving an editor through an in-app link does not warn about unsaved text.
