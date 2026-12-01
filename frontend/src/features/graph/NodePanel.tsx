import { useQuery } from '@tanstack/react-query';
import { BookOpen, Crosshair, Expand, X } from 'lucide-react';
import { api, unwrap } from '../../api/client';
import type { KnowledgeType } from '../../api/types';
import { CitationList } from '../../components/CitationList';
import { Badge, Button, ButtonLink, QueryView } from '../../components/ui';
import { humanize } from '../../lib/utils';
import { typeStyle } from './model';

export function NodePanel({ nodeId, preview, types, expanding, onSelect, onExpand, onCentre, onClose }: {
  nodeId: string;
  preview: boolean;
  types: KnowledgeType[];
  expanding: boolean;
  onSelect: (id: string) => void;
  onExpand: (id: string) => void;
  onCentre: (id: string) => void;
  onClose: () => void;
}) {
  const query = useQuery({
    queryKey: ['graph', 'node', nodeId, preview],
    queryFn: () => unwrap(api.GET('/api/v1/graph/nodes/{id}', { params: { path: { id: nodeId }, query: { includeUnpublished: preview } } })),
  });

  return (
    <div className="flex flex-col gap-4 p-4">
      <div className="flex justify-end">
        <button type="button" onClick={onClose} aria-label="Close details" className="rounded-lg p-1.5 text-muted hover:bg-canvas"><X className="size-5" /></button>
      </div>
      <QueryView query={query} rows={3}>
        {({ node, related, relatedTruncated, references }) => (
          <>
            <div>
              <h2 className="text-xl font-semibold">{node.label}</h2>
              <div className="mt-1 flex flex-wrap gap-2">
                <Badge>{typeStyle(types, node.typeCode).name}</Badge>
                {!node.isPublished && <Badge tone="warning">Draft</Badge>}
              </div>
              <p className="mt-2 text-sm">{node.summary || <span className="text-muted">No published summary.</span>}</p>
            </div>
            <div className="flex flex-wrap gap-2">
              {node.isPublished && <ButtonLink small to={`/knowledge/${node.slug}`}><BookOpen aria-hidden className="size-4" />Open lesson</ButtonLink>}
              <Button small variant="secondary" busy={expanding} onClick={() => onExpand(node.id)}><Expand aria-hidden className="size-4" />Expand</Button>
              <Button small variant="secondary" onClick={() => onCentre(node.id)}><Crosshair aria-hidden className="size-4" />Centre here</Button>
            </div>
            <section>
              <h3 className="mb-1 font-semibold">Related concepts</h3>
              {related.length === 0 && <p className="text-sm text-muted">No relationships yet.</p>}
              <ul className="flex flex-col gap-2">
                {related.map((r) => (
                  <li key={r.relationId} className="text-sm">
                    <span className="text-muted">{r.label} </span>
                    <button type="button" className="font-medium text-blue underline" onClick={() => onSelect(r.node.id)}>{r.node.label}</button>
                    {r.certainty !== 'Established' && <span className="text-muted"> ({humanize(r.certainty).toLowerCase()})</span>}
                    {r.context && <p className="text-muted">{r.context}</p>}
                    {r.references.length > 0 && (
                      <details className="mt-1">
                        <summary className="cursor-pointer text-muted">Evidence ({r.references.length})</summary>
                        <div className="mt-1"><CitationList citations={r.references} /></div>
                      </details>
                    )}
                  </li>
                ))}
              </ul>
              {relatedTruncated && <p className="mt-2 text-sm text-warning">Only the first {related.length} relationships are listed.</p>}
            </section>
            <section>
              <h3 className="mb-1 font-semibold">References</h3>
              <CitationList citations={references} />
            </section>
          </>
        )}
      </QueryView>
    </div>
  );
}
