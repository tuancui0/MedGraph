# MedGraph — UI/UX Specification

Status: implemented, except lesson illustrations (the media module is not built). Character: a calm, precise academic product. Reading comes first.

## 1. Design tokens

| Token | Value | Use | Contrast on white |
|---|---|---|---|
| `primary` navy | `#14284B` | App bar, headings, primary buttons | 14.6:1 |
| `secondary` medical blue | `#1D5FA8` | Links, active states, focus ring | 6.5:1 |
| `accent` teal | `#0B7678` | Progress, positive emphasis, accent text | 5.4:1 |
| `accent-soft` | `#17A2A4` | Large fills and non-text decoration only | 3.1:1 |
| `bg` | `#F6F8FB` | Page background | |
| `surface` | `#FFFFFF` | Cards, panels | |
| `border` | `#DCE3EC` | Dividers (decorative) | |
| `text` | `#172033` | Body text | 16.3:1 |
| `text-muted` | `#4A5872` | Secondary text | 7.2:1 |
| `success` / `warning` / `danger` | `#1E7B4A` / `#8A5A00` / `#B3261E` | Status, always with icon and word | ≥ 5.2:1 |

- **Type:** Inter (self-hosted), system fallback. Sizes 14 (meta, minimum), 16 body, 18 lesson text, 20, 24, 30. Lesson line height 1.7, measure about 70 characters.
- **Space:** 4 px scale; card padding 20–24; section gap 32.
- **Shape:** radius 8 controls, 12 cards. One subtle shadow for cards, one for overlays.
- **Motion:** 150–200 ms, honours `prefers-reduced-motion`.
- Avoid heavy gradients, decorative animation and crowded dashboards. Dark mode is not in the MVP.

## 2. Components

One implementation each in `components/ui`: Button, IconButton, Input, Textarea, Select, Combobox, Checkbox,
FormField, Card, Table with pagination, Tabs, Badge (status and knowledge type), Breadcrumbs, Dialog,
Drawer, Toast, Tooltip, ProgressBar, Skeleton, EmptyState, ErrorState, CitationList, EducationalNotice,
RichTextViewer, RichTextEditor.

Every data view designs four states: **loading** (skeleton), **empty** (what and next action),
**error** (message, retry, trace id) and **content**. A 403 and a 404 page exist.

## 3. Layouts

| Layout | Structure |
|---|---|
| Auth | Centred card with short product line |
| App | Top bar (logo, global search, user menu) + left navigation: Dashboard, Specialties, Library, Graph, Quizzes, Progress |
| Admin | Same shell with the management navigation, filtered by role |

## 4. Page map

R = required in the master prompt.

| # | Page | Route | Access | Key content | Phase |
|---|---|---|---|---|---|
| R1 | Login | `/login` | Anon | Email, password | 1 |
| R2 | Register | `/register` | Anon | Name, email, password rules | 1 |
| R3 | Student Dashboard | `/` | Any | Continue learning, progress, recent scores, needs review | 4 (shell in 1) |
| R4 | Specialty Explorer | `/specialties` | Any | Specialty cards with counts | 2 |
| — | Specialty Detail | `/specialties/:slug` | Any | Subjects, graph link | 2 |
| R5 | Subject Detail | `/subjects/:id` | Any | Chapters | 2 |
| R6 | Chapter Detail | `/chapters/:id` | Any | Topics, progress | 2 |
| — | Topic | `/topics/:id` | Any | Ordered lessons, quizzes | 2 |
| — | Unreviewed material | `/unreviewed`, `/unreviewed/:id` | Any, while an administrator allows it | Read-only; warning in English and Vietnamese on every page; no bookmark, progress or highlights. Switch on the administration overview, with confirmation | 5 |
| — | Unreviewed graph | `/unreviewed/graph` | Any, while allowed | Same canvas and list view as the explorer, with the warning; selecting a concept shows its proposed relationships and lesson link. No search, filters, expansion or paths | 5 |
| R7 | Knowledge Library | `/knowledge` | Any | Search, filters, pagination (state in URL) | 2 |
| R8 | Knowledge Detail (lesson reader) | `/knowledge/:slug` | Any | Lesson, references, notes, bookmark, graph link | 2, extended in 4 |
| R9 | Graph Explorer | `/graph?root=` | Any | Three panes | 3 |
| — | Quiz List | `/quizzes` | Any | | 4 |
| R10 | Quiz Interface | `/quizzes/attempts/:id` | Owner | One question per view, navigator, timer, autosave, submit confirmation | 4 |
| R11 | Quiz Results | `/quizzes/attempts/:id/results` | Owner | Score, review, explanations, links to lessons | 4 |
| R12 | Learning Progress | `/progress` | Any | By specialty and topic, history, bookmarks | 4 |
| R13 | User Profile | `/profile` | Any | Name, password | 1 |
| R14 | Admin Dashboard | `/admin` | Admin | Counts, pending and overdue reviews | 2, extended in 5 |
| R15 | Knowledge Management | `/manage/knowledge`, `/:id/edit` | Author | Table, editor, references, media, version history, workflow bar | 2 |
| R16 | Specialty Management | `/manage/specialties` | Author (specialties and subjects: Admin only) | Tree of specialty → topic with ordering | 2 |
| R17 | Reference Management | `/manage/references` | Author | Table, form, licence and verification | 2 |
| — | Review Queue | `/review` | Reviewer | Diff against published version, decision, comment | 2 |
| — | Review in bulk | `/review/bulk` | Reviewer | Lessons or relationships, 50 per page, each shown in full with citations; select, attest to having read them, publish. Uses the ordinary claim, approve and publish endpoints one item at a time; failures are listed. Relationships wait until both concepts are published | 5 |
| — | Relationship Management | `/manage/relations` | Author | Table, form with evidence | 3 |
| — | Quiz Management | `/manage/quizzes`, `/:id/edit` | Author | Quiz and question builder | 4 |
| — | User Management | `/admin/users` | Admin | Roles, reviewer permission, status | 2 |
| — | Audit Logs | `/admin/audit` | Admin | Filterable log | 2 |

## 5. Knowledge Graph Explorer

```
┌──────────────┬──────────────────────────────────┬────────────────────┐
│ Search       │ [Graph | List]    Depth [1 2 3]  │ Node name   [type] │
│ Specialty    │                                  │ Summary            │
│ Node types   │            canvas                │ Related concepts   │
│ Relations    │                                  │  grouped by type   │
│ Path finder  │  [+] [−] [Fit] [Reset]    Legend │ References         │
│              │  "Showing 100 of 143 nodes"      │ [Open lesson]      │
│   280 px     │              flexible            │      360 px        │
└──────────────┴──────────────────────────────────┴────────────────────┘
```

| Interaction | Behaviour |
|---|---|
| Entry | No root: prompt to search or choose a specialty (never a fake default graph) |
| Click node | Select, highlight incident edges, dim others, fill right panel, put id in URL |
| Double-click / "Expand" | Fetch neighbours and add them around the node without resetting positions |
| Search | Typeahead from the API; choosing centres or loads that node |
| Filters | Specialty reloads; type filters send parameters to the API and update the view |
| Path | Choose two nodes, highlight the returned path; say clearly when none is found |
| Reset | Restore the initial query, layout and filters |
| Cap reached | Banner explaining truncation and how to narrow |
| Open lesson | Go to `/knowledge/:slug`; back returns to the same graph state |

**Edge meaning** is shown by label, arrow and line style, not colour alone: solid = established,
dashed = context-dependent, dotted = uncertain. Node types use colour plus shape or icon, with a legend.

**Accessibility:** the List view presents the same nodes and relationships as keyboard-navigable text.
Toolbar buttons are labelled; `+`, `−`, `0` (fit) and `Esc` (clear selection) work when the canvas has focus.

## 6. Lesson reader

Order: title, type and specialties → summary → learning objectives → introduction → main theory →
key concepts → illustrations (alt text, caption, attribution) → related knowledge → references →
review dates and educational notice.

Table of contents on wide screens (≥ 1536 px), content centre, notes and actions right. Selecting text offers
highlight. "Mark as completed" sits at the end and in the action rail.

## 7. Responsive behaviour

| Width | Navigation | Graph Explorer | Lesson |
|---|---|---|---|
| ≥ 1536 | Fixed sidebar | Three panes | Three columns |
| 1280–1535 | Fixed sidebar | Filters and canvas; details slide in | Content + rail |
| 1024–1279 | Drawer | Filters and canvas; details slide in | Content + rail |
| 768–1023 | Drawer | Canvas; filters and details as drawers | Single column |
| < 768 | Drawer | Canvas; details as bottom sheet, list view offered | Single column |

Tables become stacked rows below 768. Touch targets are at least 44 px. No horizontal page scroll at 360 px.

## 8. Accessibility and content

- Target WCAG 2.1 AA: keyboard operability, visible focus, labelled fields, errors linked to fields, dialogs trap and restore focus.
- Plain language; sentence case; errors say what happened and what to do.
- Workflow status is always written, for example "Under review".
- Unsaved editor changes warn before navigation; save conflicts offer reload without silently overwriting.
