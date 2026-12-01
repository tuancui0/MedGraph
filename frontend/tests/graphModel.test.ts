import { describe, expect, it } from 'vitest';
import type { GraphEdge, GraphNode } from '../src/api/types';
import { describeTruncation, excludeFor, MAX_EXCLUDE, MAX_NODES, mergeGraphs, toViewModel } from '../src/features/graph/model';
import { edge, node, types } from './graphFixtures';

const nodes = (count: number, prefix = 'n'): GraphNode[] => Array.from({ length: count }, (_, i) => node(`${prefix}${i}`));

describe('mergeGraphs', () => {
  it('adds without duplicating and keeps the newest copy', () => {
    const merged = mergeGraphs(
      { nodes: [node('a'), node('b')], edges: [edge('e1', 'a', 'b')] },
      { nodes: [node('b', { degree: 7 }), node('c')], edges: [edge('e1', 'a', 'b'), edge('e2', 'b', 'c')] });

    expect(merged.nodes.map((n) => n.id)).toEqual(['a', 'b', 'c']);
    expect(merged.nodes[1].degree).toBe(7);
    expect(merged.edges.map((e) => e.id)).toEqual(['e1', 'e2']);
    expect(merged.dropped).toBe(0);
  });

  it('stops at the node limit and drops edges to missing ends', () => {
    const merged = mergeGraphs({ nodes: nodes(MAX_NODES - 1), edges: [] },
      { nodes: [node('x'), node('y')], edges: [edge('kept', 'n0', 'x'), edge('lost', 'n0', 'y')] });

    expect(merged.nodes).toHaveLength(MAX_NODES);
    expect(merged.dropped).toBe(1);
    expect(merged.edges.map((e) => e.id)).toEqual(['kept']);
  });
});

describe('excludeFor', () => {
  it('lists neighbours first and never more than the server accepts', () => {
    const all = nodes(MAX_EXCLUDE + 20);
    const last = all.at(-1)!.id;
    const exclude = excludeFor({ nodes: all, edges: [edge('e', last, 'n0')] }, 'n0');

    expect(exclude[0]).toBe(last);
    expect(exclude).toHaveLength(MAX_EXCLUDE);
    expect(exclude).not.toContain('n0');
  });
});

describe('toViewModel', () => {
  it('maps types, certainty, direction and draft state without leaking API shapes', () => {
    const uncertain: GraphEdge = edge('e', 'a', 'b', { certainty: 'Uncertain', directed: false, status: 'Draft' });
    const model = toViewModel({ nodes: [node('a', { typeCode: 'Organ' }), node('b', { typeCode: 'Unknown', isPublished: false })], edges: [uncertain] }, types);

    expect(model.nodes[0]).toMatchObject({ color: '#0b7678', shape: 'hexagon', draft: false });
    expect(model.nodes[1]).toMatchObject({ color: '#56677a', shape: 'circle', draft: true });
    expect(model.edges[0]).toEqual({ id: 'e', source: 'a', target: 'b', label: 'causes', directed: false, line: 'dotted', draft: true });
  });
});

describe('describeTruncation', () => {
  it('explains why a view is partial', () => {
    const response = { rootId: null, nodes: nodes(2), edges: [], truncated: true, totalAvailable: 9 };

    expect(describeTruncation(response, 0)).toContain('2 of 9');
    expect(describeTruncation({ ...response, totalAvailable: null }, 0)).toContain('Reduce the depth');
    expect(describeTruncation({ ...response, truncated: false }, 0)).toBeNull();
    expect(describeTruncation(response, 3)).toContain('3 could not be added');
  });
});
