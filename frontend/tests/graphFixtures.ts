// Synthetic test data only. Application code never contains graph content.
import type { GraphEdge, GraphNode, KnowledgeType } from '../src/api/types';

export const node = (id: string, change: Partial<GraphNode> = {}): GraphNode => ({
  id, slug: `slug-${id}`, label: `Node ${id}`, typeCode: 'Concept', summary: `Summary ${id}`, degree: 1,
  specialtyIds: [], isPublished: true, ...change,
});

export const edge = (id: string, sourceId: string, targetId: string, change: Partial<GraphEdge> = {}): GraphEdge => ({
  id, sourceId, targetId, typeCode: 'CAUSES', label: 'causes', directed: true, certainty: 'Established', context: null,
  status: 'Published', ...change,
});

const type = (code: string, colorToken: string, icon: string): KnowledgeType => ({
  id: `type-${code}`, code, name: code, description: null, colorToken, icon, isActive: true, version: 1,
});

export const types = [type('Concept', 'blue', 'circle'), type('Organ', 'teal', 'hexagon')];
