import type { KnowledgeType } from '../../api/types';
import { cx, humanize } from '../../lib/utils';
import { typeStyle, type GraphData } from './model';

/** The graph as text: every concept and relationship, usable with a keyboard or screen reader. */
export function GraphListView({ data, types, selectedId, onSelect }: {
  data: GraphData; types: KnowledgeType[]; selectedId: string | null; onSelect: (id: string) => void;
}) {
  const labels = new Map(data.nodes.map((n) => [n.id, n.label]));
  return (
    <ul className="h-full overflow-y-auto p-3">
      {data.nodes.map((node) => {
        const edges = data.edges.filter((e) => e.sourceId === node.id);
        return (
          <li key={node.id} className="border-b border-line py-2 last:border-0">
            <button type="button" onClick={() => onSelect(node.id)} aria-pressed={node.id === selectedId}
              className={cx('rounded-md px-2 py-1 text-left font-medium text-blue hover:underline', node.id === selectedId && 'bg-blue/10')}>
              {node.label}
            </button>
            <span className="text-sm text-muted"> {typeStyle(types, node.typeCode).name} · {node.degree} relationship{node.degree === 1 ? '' : 's'}{!node.isPublished && ' · draft'}</span>
            {edges.length > 0 && (
              <ul className="ml-4 text-sm">
                {edges.map((edge) => (
                  <li key={edge.id}>
                    {edge.label}{' '}
                    <button type="button" className="text-blue underline" onClick={() => onSelect(edge.targetId)}>{labels.get(edge.targetId)}</button>
                    {edge.certainty !== 'Established' && <span className="text-muted"> ({humanize(edge.certainty).toLowerCase()})</span>}
                    {edge.context && <span className="text-muted"> — {edge.context}</span>}
                  </li>
                ))}
              </ul>
            )}
          </li>
        );
      })}
    </ul>
  );
}
