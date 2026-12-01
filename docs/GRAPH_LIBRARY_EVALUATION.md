# Graph Library Evaluation

Date: 2026-12-01. Subject: <https://github.com/dark-kazansky/graph-nexus>.
Method: static reading of a clone placed outside this project. **No code from the repository was executed**,
and none was copied into MedGraph.

Commits inspected: `main` `f102e56` (2026-11-19), `develop/risky-enhancement` `7ba8e0f` (2026-11-21),
`feature/rush-graph-layout-analytics` `99b4ced` (2026-11-23); `feature/enhance-performance` `5d8918d`
checked for file presence only.

## 1. Verdict

**Do not integrate Graph Nexus.** Status: proposed, awaiting the owner's decision (D1).

## 2. Provenance and licensing (blocking)

| Evidence | Where |
|---|---|
| States the source was rebuilt from a bundle that "is in fact KeyLines by Cambridge Intelligence" | `PROGRESS.md` on `main` |
| First commit is titled "Reconstruction of graphvizs/KeyLines from test.js" | commit `dab489a` |
| Modules are annotated "Refactored from the minified bundle" | many files under `src/` |
| The bundle carries an evaluation licence with a 2024-03-07 expiry; the notes ask the owner to confirm they hold rights | `GAPS.md`, "Licensing note" |
| A script rewrites KeyLines / KronoGraph expiry thresholds to a new date | `references/license_control.py` (commit `ae35593`) |
| Vendor evaluation build committed, header: "KeyLines v7.5.0 … eval … Evaluation expires on Thu Mar 07 2024 … Copyright © Cambridge Intelligence Limited. All rights reserved." | e.g. `references/Advanced Node Styles/public/keylines.umd.js` on the three non-default branches (1,724 files under `references/`) |
| No repository-level `LICENSE`; `package.json` has no `license` field. Licence files on other branches cover third-party material only (four under `assets/`, one at `references/Kronograph/license.txt`) | all inspected branches |

KeyLines is a commercial product of Cambridge Intelligence. Without a licence from the rights holder,
using code derived from it exposes this project to infringement claims, and with no licence file there is
no permission to use the repository at all.

`src/graph-nexus.js` describes itself as original code written against the documented public API and not
derived from the vendor build. That statement could not be verified, it does not grant a licence, and it
ships in a repository and npm `files` list that include the reconstructed sources.

This is an engineering assessment, not legal advice.

## 3. Technical state (independent of licensing)

| Check | Result |
|---|---|
| `main`: `src/graph-nexus.js` imports | **9 of 11 relative imports do not exist** (`graphEngine`, `layouts`, `exporters`, `combos`, `map`, `decorations`, `timebar`, `webgl`, `camera3d`). Importing `graph-nexus` as ES module cannot succeed |
| `main`: build script | References `src/graph-nexus-umd.js`, which is absent |
| `main`: README | Refers to `assets/` and `Examples/`, both absent |
| `main`: `dist/` | Prebuilt CJS and UMD bundles are committed and cannot be rebuilt from that branch |
| Other branches | The `graph-nexus.js` imports checked on `develop/risky-enhancement` and `feature/rush-graph-layout-analytics` resolve; they carry the vendor material above |
| npm registry | No package named `graph-nexus` (404) |
| Maturity | Version 1.0.0, no tags, very recent large rewrites |

## 4. API observed (record only, not an integration contract)

Taken from `src/graph-nexus.d.ts` and `src/graph-nexus.js` on `main`; **not verified at runtime**.

- Factory: `GraphNexus.create(target | definition) → Promise<Chart>`; React wrapper `<Chart data options on onReady />` at `graph-nexus/react`.
- Data: `{ type: 'LinkChart', items: (Node | Link)[] }`; links use `id1`, `id2`.
- Chart: `load`, `merge`, `expand`, `layout`, `zoom`, `pan`, `filter`, `hide`/`show`, `selection`, `setProperties`, `foreground`, `graph()` (`neighbours`, `shortestPaths`, centrality), `destroy`.
- Events: `click`, `double-click`, `context-menu`, `hover`, pointer and drag events, `selection-change`, `view-change`.

The feature set would cover MedGraph's needs on paper. That does not change the verdict.

## 5. Alternatives

Versions and licences read from the npm registry on 2026-12-01.

| Library | Version | Licence | Fit |
|---|---|---|---|
| **Cytoscape.js** (recommended) | 3.35.0 | MIT | Built for node-link graphs: pan, zoom, drag, selection, style selectors, built-in path algorithms, ships types. Force layout via `cytoscape-fcose` 2.2.0 (MIT). Canvas rendering is ample for a few hundred visible nodes |
| Sigma.js + graphology | 4.0.6 / 0.26.0 | MIT | WebGL, strong for thousands of nodes; rich labels and interactions need more custom work |
| React Flow (`@xyflow/react`) | 13.0.3 | MIT | Excellent React integration; aimed at editable diagrams, weaker at network layouts |

Why Cytoscape.js: the depth and node caps keep views at or below 300 nodes, where its interaction and
styling features matter more than raw throughput.

Before Phase 3, each method used must be checked against the installed package's `index.d.ts` and
official documentation. Rendering to canvas also means providing an accessible list view of the same data.

## 6. If the owner holds rights to Graph Nexus

Integration can be reconsidered only with evidence of a written licence from Cambridge Intelligence
covering this use, or an independently verifiable original implementation published with a licence and no
vendor material. A team that holds a KeyLines licence should use the vendor's official package instead.

## 7. Isolation: the Graph Adapter

Whatever is chosen, only `frontend/src/features/graph/adapters/` imports the library (enforced by an ESLint
`no-restricted-imports` rule).

```ts
export interface GraphRenderer {
  mount(container: HTMLElement, options: GraphViewOptions): void;
  setData(data: GraphViewModel): void;                  // replace
  addData(data: GraphViewModel, anchorId: string): void; // neighbour expansion
  select(nodeId: string | null): void;
  highlight(nodeIds: string[], edgeIds: string[]): void; // selection and paths
  setVisibility(filter: GraphVisibilityFilter): void;
  zoomIn(): void;
  zoomOut(): void;
  focus(nodeId: string): void;
  fit(): void;
  runLayout(): Promise<void>;
  on<E extends keyof GraphRendererEvents>(e: E, h: GraphRendererEvents[E]): () => void; // returns unsubscribe
  destroy(): void;
}
```

`GraphViewModel` is produced from API DTOs by a pure, unit-tested mapper. No library types appear outside the adapter.
This interface is MedGraph's own; it is not the API of any library.
