import cytoscape, { type Core, type ElementDefinition, type LayoutOptions, type StylesheetJson } from 'cytoscape';
import fcose from 'cytoscape-fcose';
import type { GraphViewModel, NodeShape } from '../model';
import type { GraphRenderer, GraphRendererEvents, Highlight } from './GraphRenderer';

cytoscape.use(fcose);

/** Above this size, animation and edge drawing during movement are switched off to stay responsive. */
const LARGE = 150;
const ZOOM_STEP = 1.25;

const shapes: Record<NodeShape, string> = {
  circle: 'ellipse', square: 'rectangle', capsule: 'round-rectangle', diamond: 'diamond', triangle: 'triangle',
  pentagon: 'pentagon', hexagon: 'hexagon', octagon: 'octagon',
};

const style = [
  {
    selector: 'node',
    style: {
      'background-color': 'data(color)', shape: 'data(shape)', width: 34, height: 34, label: 'data(label)',
      'font-family': 'Inter Variable, sans-serif', 'font-size': 13, color: '#172033', 'text-valign': 'bottom',
      'text-margin-y': 6, 'text-wrap': 'wrap', 'text-max-width': '140px', 'text-outline-width': 3,
      'text-outline-color': '#f6f8fb',
      // Labels disappear when too small to read, which also speeds up large views.
      'min-zoomed-font-size': 8,
    },
  },
  { selector: 'node[?draft]', style: { 'background-opacity': 0.45, 'border-width': 2, 'border-style': 'dashed', 'border-color': '#4a5872' } },
  {
    selector: 'edge',
    style: {
      width: 1.5, 'line-color': '#8c9bb0', 'curve-style': 'bezier', 'line-style': 'data(line)',
      'target-arrow-shape': 'none', 'target-arrow-color': '#8c9bb0', label: 'data(label)', 'font-size': 11,
      color: '#4a5872', 'text-rotation': 'autorotate', 'text-background-color': '#f6f8fb',
      'text-background-opacity': 1, 'text-background-padding': '2px', 'min-zoomed-font-size': 9,
    },
  },
  { selector: 'edge[?directed]', style: { 'target-arrow-shape': 'triangle' } },
  { selector: 'edge[?draft]', style: { opacity: 0.5 } },
  { selector: '.faded', style: { opacity: 0.18 } },
  { selector: 'node.chosen', style: { 'border-width': 5, 'border-style': 'solid', 'border-color': '#17a2a4' } },
  { selector: 'edge.lit', style: { width: 3, 'line-color': '#1d5fa8', 'target-arrow-color': '#1d5fa8', 'z-index': 10 } },
] as unknown as StylesheetJson;

export function createCytoscapeRenderer(): GraphRenderer {
  let cy: Core | null = null;
  let highlight: Highlight = { selectedId: null, path: null };
  const handlers: { [E in keyof GraphRendererEvents]: Set<GraphRendererEvents[E]> } = { select: new Set(), expand: new Set() };
  const reducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;

  function layout(core: Core, fixed: { nodeId: string; position: { x: number; y: number } }[]) {
    const large = core.nodes().length > LARGE;
    const incremental = fixed.length > 0;
    const arranging = core.layout({
      name: 'fcose',
      // fcose requires 'proof' quality whenever it starts from existing positions.
      quality: incremental ? 'proof' : 'default',
      randomize: !incremental,
      fixedNodeConstraint: incremental ? fixed : undefined,
      animate: !large && !reducedMotion(),
      animationDuration: 300,
      nodeSeparation: 90,
      idealEdgeLength: () => 110,
      packComponents: false,
      fit: false,
      padding: 70,
    } as unknown as LayoutOptions);
    // Fitting once the layout has finished uses the final positions and container size.
    if (!incremental) arranging.one('layoutstop', () => void core.fit(undefined, padding(core)));
    arranging.run();
  }

  /** Less margin on narrow screens, where space is scarce. */
  const padding = (core: Core) => Math.min(70, Math.round(core.width() * 0.1));

  function paint() {
    if (!cy) return;
    const core = cy;
    core.batch(() => {
      core.elements().removeClass('faded chosen lit');
      const { selectedId, path } = highlight;
      if (selectedId) core.getElementById(selectedId).addClass('chosen');

      let focus = core.collection();
      if (path) {
        for (const id of [...path.nodeIds, ...path.edgeIds]) focus = focus.union(core.getElementById(id));
      } else if (selectedId && core.getElementById(selectedId).nonempty()) {
        focus = core.getElementById(selectedId).closedNeighborhood();
      }
      if (focus.empty()) return;
      core.elements().difference(focus).addClass('faded');
      focus.edges().addClass('lit');
    });
  }

  function zoomBy(factor: number) {
    if (!cy) return;
    cy.zoom({ level: cy.zoom() * factor, renderedPosition: { x: cy.width() / 2, y: cy.height() / 2 } });
  }

  return {
    mount(container) {
      cy = cytoscape({ container, style, minZoom: 0.08, maxZoom: 3 });
      cy.on('tap', 'node', (event) => handlers.select.forEach((h) => h(event.target.id())));
      cy.on('tap', (event) => {
        if (event.target === cy) handlers.select.forEach((h) => h(null));
      });
      cy.on('dbltap', 'node', (event) => handlers.expand.forEach((h) => h(event.target.id())));
    },

    setData(data: GraphViewModel, anchorId) {
      if (!cy) return;
      const core = cy;
      const wanted = new Set([...data.nodes.map((n) => n.id), ...data.edges.map((e) => e.id)]);
      const kept = core.nodes().filter((n) => wanted.has(n.id())).nodes()
        .map((n) => ({ nodeId: n.id(), position: { ...n.position() } }));
      const anchor = anchorId ? kept.find((k) => k.nodeId === anchorId)?.position : undefined;
      let added = 0;

      core.batch(() => {
        core.elements().filter((e) => !wanted.has(e.id())).remove();
        const fresh: ElementDefinition[] = [];
        for (const node of data.nodes) {
          const existing = core.getElementById(node.id);
          const values = { ...node, shape: shapes[node.shape] };
          if (existing.nonempty()) existing.data(values);
          else {
            // Start new nodes on a ring around the node they were expanded from.
            const angle = added++ * 2.4;
            const centre = anchor ?? { x: 0, y: 0 };
            fresh.push({ group: 'nodes', data: values, position: { x: centre.x + 130 * Math.cos(angle), y: centre.y + 130 * Math.sin(angle) } });
          }
        }
        core.add(fresh);
        core.add(data.edges.filter((e) => core.getElementById(e.id).empty()).map((e) => ({ group: 'edges' as const, data: e })));
        for (const edge of data.edges) core.getElementById(edge.id).data({ label: edge.label, line: edge.line, draft: edge.draft });
      });

      // Edge drawing while panning is the main cost of big graphs.
      (core as unknown as { renderer(): { hideEdgesOnViewport?: boolean } }).renderer().hideEdgesOnViewport = data.nodes.length > LARGE;
      if (added > 0) layout(core, kept);
      paint();
    },

    highlight(next) {
      highlight = next;
      paint();
    },
    zoomIn: () => zoomBy(ZOOM_STEP),
    zoomOut: () => zoomBy(1 / ZOOM_STEP),
    fit: () => { if (cy) cy.fit(undefined, padding(cy)); },
    focus(nodeId) {
      const node = cy?.getElementById(nodeId);
      if (cy && node?.nonempty()) cy.animate({ center: { eles: node }, zoom: Math.max(cy.zoom(), 1) }, { duration: reducedMotion() ? 0 : 250 });
    },
    relayout: () => { if (cy) layout(cy, []); },
    resize: () => void cy?.resize(),
    on(event, handler) {
      const set = handlers[event] as Set<typeof handler>;
      set.add(handler);
      return () => void set.delete(handler);
    },
    destroy() {
      cy?.destroy();
      cy = null;
      handlers.select.clear();
      handlers.expand.clear();
    },
  };
}
