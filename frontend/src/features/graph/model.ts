import type { GraphEdge, GraphNode, GraphResponse, KnowledgeType } from '../../api/types';

/** The most nodes the explorer keeps on screen, matching the server's limit for one response. */
export const MAX_NODES = 300;
/** The most ids the neighbours endpoint accepts as already shown. */
export const MAX_EXCLUDE = 150;

export type GraphData = { nodes: GraphNode[]; edges: GraphEdge[] };

export const emptyGraph: GraphData = { nodes: [], edges: [] };

/**
 * Adds a response to what is on screen without duplicates, up to the node limit. Edges whose ends did not fit
 * are left out.
 */
export function mergeGraphs(base: GraphData, ...additions: GraphData[]): GraphData & { dropped: number } {
  const nodes = new Map(base.nodes.map((n) => [n.id, n]));
  const edges = new Map(base.edges.map((e) => [e.id, e]));
  let dropped = 0;
  for (const addition of additions) {
    for (const node of addition.nodes) {
      if (nodes.has(node.id) || nodes.size < MAX_NODES) nodes.set(node.id, node);
      else dropped++;
    }
    for (const edge of addition.edges) edges.set(edge.id, edge);
  }
  return {
    nodes: [...nodes.values()],
    edges: [...edges.values()].filter((e) => nodes.has(e.sourceId) && nodes.has(e.targetId)),
    dropped,
  };
}

/** Neighbour requests send the shown ids closest to the node first, since only so many fit. */
export function excludeFor(data: GraphData, nodeId: string): string[] {
  const adjacent = new Set(
    data.edges.flatMap((e) => (e.sourceId === nodeId ? [e.targetId] : e.targetId === nodeId ? [e.sourceId] : [])));
  const others = data.nodes.map((n) => n.id).filter((id) => id !== nodeId);
  return [...others.filter((id) => adjacent.has(id)), ...others.filter((id) => !adjacent.has(id))].slice(0, MAX_EXCLUDE);
}

// ----- view model: everything a renderer needs, free of API and library types -----

export type NodeShape = 'circle' | 'square' | 'capsule' | 'diamond' | 'triangle' | 'pentagon' | 'hexagon' | 'octagon';

export type ViewNode = { id: string; label: string; color: string; shape: NodeShape; draft: boolean };

export type ViewEdge = {
  id: string; source: string; target: string; label: string; directed: boolean;
  line: 'solid' | 'dashed' | 'dotted'; draft: boolean;
};

export type GraphViewModel = { nodes: ViewNode[]; edges: ViewEdge[] };

const palette: Record<string, string> = {
  blue: '#1d5fa8', teal: '#0b7678', red: '#b3261e', amber: '#8a5a00', violet: '#7a4fb5', green: '#2f6b2f',
  plum: '#a23b72', brown: '#8f4e1c', slate: '#56677a',
};

const shapes: Record<string, NodeShape> = {
  circle: 'circle', square: 'square', capsule: 'capsule', diamond: 'diamond', triangle: 'triangle',
  pentagon: 'pentagon', hexagon: 'hexagon', cycle: 'octagon',
};

export function typeStyle(types: KnowledgeType[], code: string): { color: string; shape: NodeShape; name: string } {
  const type = types.find((t) => t.code === code);
  return {
    color: palette[type?.colorToken ?? ''] ?? palette.slate,
    shape: shapes[type?.icon ?? ''] ?? 'circle',
    name: type?.name ?? code,
  };
}

const lines = { Established: 'solid', ContextDependent: 'dashed', Uncertain: 'dotted' } as const;

export function toViewModel(data: GraphData, types: KnowledgeType[]): GraphViewModel {
  return {
    nodes: data.nodes.map((n) => {
      const { color, shape } = typeStyle(types, n.typeCode);
      return { id: n.id, label: n.label, color, shape, draft: !n.isPublished };
    }),
    edges: data.edges.map((e) => ({
      id: e.id, source: e.sourceId, target: e.targetId, label: e.label, directed: e.directed,
      line: lines[e.certainty], draft: e.status !== 'Published',
    })),
  };
}

export function describeTruncation(response: GraphResponse | undefined, dropped: number): string | null {
  if (dropped > 0) return `The view holds at most ${MAX_NODES} concepts. ${dropped} could not be added; narrow the filters or reset.`;
  if (!response?.truncated) return null;
  const total = response.totalAvailable;
  return total !== null && total !== undefined
    ? `Showing ${response.nodes.length} of ${total} concepts. Filter by type to see others, or search for one.`
    : `Only part of this neighbourhood is shown (${response.nodes.length} concepts). Reduce the depth, filter, or expand a concept.`;
}
