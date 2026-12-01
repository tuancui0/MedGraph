/** The graph of material waiting for medical review, drawn with the same canvas and list as the real explorer. */
import { useQuery } from '@tanstack/react-query';
import { X } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Badge, Button, EducationalNotice, EmptyState, PageHeader, QueryView, Tabs } from '../../components/ui';
import { useKnowledgeTypes } from '../shared/lookups';
import { fresh } from '../knowledge/unreviewedAccess';
import { Warning, WhenEnabled } from '../knowledge/UnreviewedShared';
import { GraphCanvas } from './GraphCanvas';
import { GraphListView } from './GraphListView';
import { toViewModel, typeStyle, type GraphData } from './model';

export function UnreviewedGraphPage() {
  return (
    <>
      <PageHeader title="Unreviewed graph"
        description="Connections between lessons that are waiting for a medical reviewer."
        breadcrumbs={[{ label: 'Unreviewed material', to: '/unreviewed' }, { label: 'Graph' }]} />
      <Warning />
      <WhenEnabled><Graph /></WhenEnabled>
      <EducationalNotice />
    </>
  );
}

function Graph() {
  const types = useKnowledgeTypes();
  const query = useQuery({
    ...fresh,
    queryKey: ['unreviewed', 'graph'],
    queryFn: () => unwrap(api.GET('/api/v1/unreviewed/graph')),
  });
  return (
    <QueryView query={query}>
      {(data) => data.nodes.length === 0
        ? <EmptyState title="Nothing is waiting for review">Reviewed concepts are in the knowledge graph.</EmptyState>
        : <>
          {data.truncated && <p role="status" className="mb-3 text-sm text-warning">Only part of the waiting material is shown ({data.nodes.length} concepts).</p>}
          <Explorer data={data} types={types.data ?? []} />
        </>}
    </QueryView>
  );
}

function Explorer({ data, types }: { data: GraphData; types: NonNullable<ReturnType<typeof useKnowledgeTypes>['data']> }) {
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [view, setView] = useState<'graph' | 'list'>('graph');
  const [resetCount, setResetCount] = useState(0);
  const model = useMemo(() => toViewModel(data, types), [data, types]);
  const highlight = useMemo(() => ({ selectedId, path: null }), [selectedId]);
  const selected = data.nodes.find((n) => n.id === selectedId);
  const label = (id: string) => data.nodes.find((n) => n.id === id)?.label;
  const links = selected ? data.edges.filter((e) => e.sourceId === selected.id || e.targetId === selected.id) : [];

  return (
    <>
      <Tabs label="View" value={view} onChange={setView} tabs={[{ id: 'graph', label: 'Graph' }, { id: 'list', label: 'List' }]} />
      <p aria-live="polite" className="mb-3 text-sm text-muted">{data.nodes.length} concepts · {data.edges.length} relationships</p>
      <div className="grid items-start gap-3 lg:grid-cols-[minmax(0,1fr)_22rem]">
        <section aria-label="Graph" className="h-[70dvh] min-h-96 overflow-hidden rounded-xl border border-line bg-canvas">
          {view === 'list'
            ? <GraphListView data={data} types={types} selectedId={selectedId} onSelect={setSelectedId} />
            : <GraphCanvas key={resetCount} model={model} anchorId={null} highlight={highlight} onSelect={setSelectedId}
              onExpand={setSelectedId} onReset={() => { setSelectedId(null); setResetCount((n) => n + 1); }} />}
        </section>
        <aside aria-label="Concept details" className="rounded-xl border border-line bg-white p-5">
          {!selected ? <p className="text-sm text-muted">Select a concept to see its connections and open its lesson.</p> : (
            <>
              <div className="flex items-start justify-between gap-2">
                <h2 className="text-lg font-semibold">{selected.label}</h2>
                <Button variant="ghost" small aria-label="Close details" onClick={() => setSelectedId(null)}><X aria-hidden className="size-4" /></Button>
              </div>
              <p className="mt-1 flex gap-2"><Badge>{typeStyle(types, selected.typeCode).name}</Badge><Badge tone="warning">Unreviewed</Badge></p>
              <ul className="my-3 flex flex-col gap-1 text-sm">
                {links.map((e) => {
                  const other = e.sourceId === selected.id ? e.targetId : e.sourceId;
                  return (
                    <li key={e.id}>
                      {label(e.sourceId) === selected.label ? '' : '← '}{e.label}{' '}
                      <button type="button" className="text-left text-blue underline" onClick={() => setSelectedId(other)}>{label(other)}</button>
                    </li>
                  );
                })}
                {links.length === 0 && <li className="text-muted">No proposed relationships.</li>}
              </ul>
              <Link className="font-medium text-blue underline" to={`/unreviewed/${selected.id}`}>Open lesson</Link>
            </>
          )}
        </aside>
      </div>
    </>
  );
}
