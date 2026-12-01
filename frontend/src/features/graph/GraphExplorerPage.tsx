import { useMutation, useQuery } from '@tanstack/react-query';
import { SlidersHorizontal } from 'lucide-react';
import { useCallback, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { GraphPath, GraphResponse } from '../../api/types';
import { Button, Checkbox, EducationalNotice, EmptyState, ErrorState, Loading, PageHeader, Select } from '../../components/ui';
import { toast } from '../../components/ui/toast';
import { usePermissions } from '../../lib/auth';
import { cx } from '../../lib/utils';
import { SearchPicker, useKnowledgeTypes, useRelationTypes, useSpecialtyOptions, type Picked } from '../shared/lookups';
import { GraphCanvas } from './GraphCanvas';
import { GraphListView } from './GraphListView';
import { describeTruncation, emptyGraph, excludeFor, MAX_NODES, mergeGraphs, toViewModel, typeStyle, type GraphData } from './model';
import { NodePanel } from './NodePanel';

const EXPAND_PAGE = 50;

const csv = (value: string | null) => value?.split(',').filter(Boolean) ?? [];

function searchGraph(preview: boolean) {
  return async (term: string) =>
    (await unwrap(api.GET('/api/v1/graph/search', { params: { query: { q: term, includeUnpublished: preview } } })))
      .map((n) => ({ id: n.id, label: n.label, detail: `${n.typeCode} · ${n.degree} relationships` }));
}

/** Checkbox filter where "everything ticked" means no filter. */
function CodeFilter({ title, options, excluded, onChange }: {
  title: string; options: { code: string; label: string; color?: string }[]; excluded: string[]; onChange: (excluded: string[]) => void;
}) {
  return (
    <fieldset>
      <legend className="mb-1 text-sm font-semibold text-navy">{title}</legend>
      {options.map((o) => (
        <Checkbox key={o.code} checked={!excluded.includes(o.code)}
          label={<span className="flex items-center gap-2">{o.color && <span aria-hidden className="size-3 rounded-full" style={{ background: o.color }} />}{o.label}</span>}
          onChange={(e) => onChange(e.target.checked ? excluded.filter((c) => c !== o.code) : [...excluded, o.code])} />
      ))}
    </fieldset>
  );
}

export function GraphExplorerPage() {
  const [params, setParams] = useSearchParams();
  const permissions = usePermissions();
  const types = useKnowledgeTypes();
  const relationTypes = useRelationTypes();
  const specialties = useSpecialtyOptions();

  // The query lives in the address, so a view can be shared and Back from a lesson restores it.
  const rootId = params.get('root') ?? undefined;
  const specialtyId = params.get('specialty') ?? undefined;
  const depth = Math.min(3, Math.max(1, Number(params.get('depth')) || 1));
  const preview = permissions.isAuthor && params.get('preview') === '1';
  const selectedId = params.get('node');
  const hiddenTypes = csv(params.get('hideTypes'));
  const hiddenRelations = csv(params.get('hideRelations'));

  const update = useCallback((changes: Record<string, string | null>) => {
    setParams((current) => {
      const next = new URLSearchParams(current);
      for (const [key, value] of Object.entries(changes)) {
        if (value) next.set(key, value);
        else next.delete(key);
      }
      return next;
    }, { replace: true });
  }, [setParams]);

  // Filtering happens on the server: only the wanted codes are requested.
  const included = (all: { code: string }[] | undefined, hidden: string[]) =>
    hidden.length && all ? all.map((t) => t.code).filter((c) => !hidden.includes(c)) : undefined;
  const storedRelations = relationTypes.data?.filter((t) => !t.canonicalTypeId);
  const nodeTypes = included(types.data, hiddenTypes);
  const edgeTypes = included(storedRelations, hiddenRelations);
  const nothingSelected = nodeTypes?.length === 0 || edgeTypes?.length === 0;
  const filtersReady = (!hiddenTypes.length || !!types.data) && (!hiddenRelations.length || !!relationTypes.data);
  const hasQuery = !!(rootId || specialtyId);

  const queryKey = JSON.stringify([rootId, specialtyId, depth, preview, nodeTypes, edgeTypes]);
  const graph = useQuery({
    queryKey: ['graph', 'view', queryKey],
    enabled: hasQuery && filtersReady && !nothingSelected,
    queryFn: () => unwrap(api.GET('/api/v1/graph', {
      params: { query: { rootId, specialtyId, depth, includeUnpublished: preview, nodeTypes, relationTypes: edgeTypes } },
    })),
  });

  // Neighbours and paths added by the user belong to one query and are dropped when it changes.
  const [extra, setExtra] = useState<{ key: string; additions: GraphData[]; anchor: string | null }>({ key: '', additions: [], anchor: null });
  const [path, setPath] = useState<{ key: string; result: GraphPath } | null>(null);
  const [resetCount, setResetCount] = useState(0);
  const [view, setView] = useState<'graph' | 'list'>('graph');
  const [filtersOpen, setFiltersOpen] = useState(false);

  const additions = extra.key === queryKey ? extra.additions : [];
  const activePath = path?.key === queryKey ? path.result : null;
  const data = useMemo(
    () => (graph.data ? mergeGraphs(emptyGraph, graph.data, ...additions) : null),
    // `additions` is stable while `extra` and the query are unchanged.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [graph.data, extra, queryKey]);
  const model = useMemo(() => (data ? toViewModel(data, types.data ?? []) : null), [data, types.data]);
  const highlight = useMemo(() => ({
    selectedId,
    path: activePath?.found ? { nodeIds: activePath.nodes.map((n) => n.id), edgeIds: activePath.edges.map((e) => e.id) } : null,
  }), [selectedId, activePath]);

  const add = (addition: GraphData, anchor: string | null) =>
    setExtra((current) => ({ key: queryKey, anchor, additions: [...(current.key === queryKey ? current.additions : []), addition] }));

  const expand = useMutation({
    meta: { keepCache: true },

    mutationFn: async (id: string) => {
      const shown = new Set(data?.nodes.map((n) => n.id));
      const exclude = excludeFor(data ?? emptyGraph, id);
      // A busy concept can have more neighbours on screen than can be excluded, so move on past pages
      // that bring nothing new.
      for (let offset = 0; ; offset += EXPAND_PAGE) {
        const response: GraphResponse = await unwrap(api.GET('/api/v1/graph/nodes/{id}/neighbors', {
          params: { path: { id }, query: { exclude, offset, limit: EXPAND_PAGE, includeUnpublished: preview, nodeTypes, relationTypes: edgeTypes } },
        }));
        const more = response.truncated && offset + EXPAND_PAGE < MAX_NODES;
        if (!more || response.nodes.some((n) => !shown.has(n.id))) return { id, response };
      }
    },
    onSuccess: ({ id, response }) => {
      const shown = new Set(data?.nodes.map((n) => n.id));
      const fresh = response.nodes.filter((n) => !shown.has(n.id)).length;
      add(response, id);
      if (fresh === 0) toast.success('No further neighbours to add.');
      else if (response.truncated) toast.success(`Added ${fresh} concepts. Expand again for more.`);
    },
  });

  const select = useCallback((id: string | null) => update({ node: id }), [update]);

  function reset() {
    setExtra({ key: '', additions: [], anchor: null });
    setPath(null);
    setResetCount((n) => n + 1);
    update({ node: null, hideTypes: null, hideRelations: null, depth: null });
  }

  const centre = (id: string) => update({ root: id, specialty: null, node: id });

  const dropped = data?.dropped ?? 0;
  const truncation = describeTruncation(graph.data, dropped);

  const filters = (
    <div className="flex flex-col gap-4 p-4">
      <SearchPicker label="Search concepts" queryKey={`graph-${preview}`} search={searchGraph(preview)} onPick={(c) => { centre(c.id); setFiltersOpen(false); }} />
      <Select label="Specialty" value={specialtyId ?? ''} onChange={(e) => update({ specialty: e.target.value || null, root: null, node: null })}>
        <option value="">{rootId ? 'Any specialty' : 'Choose a specialty'}</option>
        {specialties.data?.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
      </Select>
      <CodeFilter title="Concept types" excluded={hiddenTypes} onChange={(h) => update({ hideTypes: h.join(',') || null })}
        options={(types.data ?? []).map((t) => ({ code: t.code, label: t.name, color: typeStyle(types.data!, t.code).color }))} />
      <CodeFilter title="Relationships" excluded={hiddenRelations} onChange={(h) => update({ hideRelations: h.join(',') || null })}
        options={(storedRelations ?? []).map((t) => ({ code: t.code, label: t.label }))} />
      {permissions.isAuthor && <Checkbox label="Preview unpublished content" checked={preview} onChange={(e) => update({ preview: e.target.checked ? '1' : null })} />}
      {data && data.nodes.length > 1 && (
        <PathFinder key={`${queryKey}-${resetCount}`} data={data} selectedId={selectedId} preview={preview} edgeTypes={edgeTypes} result={activePath}
          onResult={(result) => { setPath({ key: queryKey, result }); if (result.found) add(result, null); }} onClear={() => setPath(null)} />
      )}
    </div>
  );

  let centreContent;
  if (!hasQuery) {
    centreContent = <EmptyState title="Choose where to start">Search for a concept or pick a specialty. Its published relationships appear here.</EmptyState>;
  } else if (nothingSelected) {
    centreContent = <EmptyState title="Every type is filtered out" action={<Button small variant="secondary" onClick={reset}>Reset filters</Button>} />;
  } else if (graph.isError) {
    centreContent = <ErrorState error={graph.error} onRetry={() => void graph.refetch()} />;
  } else if (!data || !model) {
    centreContent = <div className="p-4"><Loading label="Loading graph" rows={4} /></div>;
  } else if (data.nodes.length === 0) {
    centreContent = <EmptyState title="No published concepts here">Try another specialty or remove a filter.</EmptyState>;
  } else if (view === 'list') {
    centreContent = <GraphListView data={data} types={types.data ?? []} selectedId={selectedId} onSelect={select} />;
  } else {
    centreContent = (
      <GraphCanvas key={resetCount} model={model} anchorId={extra.anchor} highlight={highlight}
        onSelect={select} onExpand={(id) => { select(id); if (!expand.isPending) expand.mutate(id); }} onReset={reset} />
    );
  }

  return (
    <>
      <PageHeader title="Knowledge graph" description="Follow the connections between concepts. Double-click a concept to expand it." />
      <div className="mb-3 flex flex-wrap items-center gap-3">
        <Button variant="secondary" className="lg:hidden" aria-expanded={filtersOpen} onClick={() => setFiltersOpen(!filtersOpen)}>
          <SlidersHorizontal aria-hidden className="size-4" />Search and filters
        </Button>
        <div role="group" aria-label="View" className="flex rounded-lg border border-line bg-white p-1">
          {(['graph', 'list'] as const).map((v) => (
            <button key={v} type="button" aria-pressed={view === v} onClick={() => setView(v)}
              className={cx('min-h-9 rounded-md px-3 text-sm font-medium capitalize', view === v ? 'bg-navy text-white' : 'text-muted')}>{v}</button>
          ))}
        </div>
        <div role="group" aria-label="Depth" className="flex items-center gap-1 rounded-lg border border-line bg-white p-1">
          <span className="px-2 text-sm text-muted">Depth</span>
          {[1, 2, 3].map((d) => (
            <button key={d} type="button" aria-pressed={depth === d} disabled={!rootId} onClick={() => update({ depth: d > 1 ? String(d) : null })}
              className={cx('size-9 rounded-md text-sm font-medium disabled:opacity-40', depth === d ? 'bg-navy text-white' : 'text-muted')}>{d}</button>
          ))}
        </div>
        {data && <p aria-live="polite" className="text-sm text-muted">{data.nodes.length} concepts · {data.edges.length} relationships</p>}
      </div>
      {truncation && <p role="status" className="mb-3 rounded-lg border border-warning/30 bg-warning/5 px-3 py-2 text-sm text-warning">{truncation}</p>}

      <div className="grid items-stretch gap-3 lg:grid-cols-[17rem_minmax(0,1fr)] 2xl:grid-cols-[17.5rem_minmax(0,1fr)_22.5rem]">
        <aside aria-label="Search and filters" className={cx('rounded-xl border border-line bg-white lg:block lg:max-h-[75dvh] lg:overflow-y-auto', !filtersOpen && 'hidden')}>{filters}</aside>
        <section aria-label="Graph" className="h-[75dvh] min-h-96 overflow-hidden rounded-xl border border-line bg-canvas">{centreContent}</section>
        <aside aria-label="Concept details" className={cx(
          'rounded-xl border border-line bg-white 2xl:static 2xl:block 2xl:max-h-[75dvh] 2xl:overflow-y-auto 2xl:shadow-none',
          // Below the three-pane width the details slide over the graph.
          selectedId ? 'max-2xl:fixed max-2xl:inset-x-0 max-2xl:bottom-0 max-2xl:z-20 max-2xl:max-h-[65dvh] max-2xl:overflow-y-auto max-2xl:shadow-overlay md:max-2xl:inset-y-16 md:max-2xl:left-auto md:max-2xl:max-h-none md:max-2xl:w-96' : 'max-2xl:hidden')}>
          {selectedId ? (
            <NodePanel nodeId={selectedId} preview={preview} types={types.data ?? []} expanding={expand.isPending}
              onSelect={select} onCentre={centre} onClose={() => select(null)}
              onExpand={(id) => (data ? expand.mutate(id) : centre(id))} />
          ) : <p className="p-5 text-sm text-muted">Select a concept to see its summary, relationships and references.</p>}
        </aside>
      </div>
      <p className="mt-3 text-sm text-muted">Lines: solid = established · dashed = depends on context · dotted = uncertain. Arrows show direction.</p>
      <EducationalNotice />
    </>
  );
}

function PathFinder({ data, selectedId, preview, edgeTypes, result, onResult, onClear }: {
  data: GraphData; selectedId: string | null; preview: boolean; edgeTypes: string[] | undefined;
  result: GraphPath | null; onResult: (path: GraphPath) => void; onClear: () => void;
}) {
  const [target, setTarget] = useState<Picked | null>(null);
  const [directed, setDirected] = useState(false);
  const from = data.nodes.find((n) => n.id === selectedId);
  const find = useMutation({
    meta: { keepCache: true },
    mutationFn: () => unwrap(api.GET('/api/v1/graph/path', {
      params: { query: { from: from!.id, to: target!.id, maxLength: 6, directed, includeUnpublished: preview, relationTypes: edgeTypes } },
    })),
    onSuccess: onResult,
  });

  return (
    <fieldset className="flex flex-col gap-2 border-t border-line pt-3">
      <legend className="text-sm font-semibold text-navy">Find a path</legend>
      <p className="text-sm">From: {from ? <strong>{from.label}</strong> : <span className="text-muted">select a concept first</span>}</p>
      {target ? (
        <p className="text-sm">To: <strong>{target.label}</strong>{' '}
          <button type="button" className="text-blue underline" onClick={() => { setTarget(null); onClear(); }}>Change</button></p>
      ) : <SearchPicker label="To concept" queryKey={`path-${preview}`} search={searchGraph(preview)} onPick={setTarget} />}
      <Checkbox label="Follow arrow direction only" checked={directed} onChange={(e) => setDirected(e.target.checked)} />
      <Button small busy={find.isPending} disabled={!from || !target || from.id === target.id} onClick={() => find.mutate()}>Find path</Button>
      {result && (
        <p role="status" className="text-sm">
          {result.found ? `Path found: ${result.nodes.map((n) => n.label).join(' → ')}`
            : result.truncated ? 'No path found within the search limit.' : 'No path of up to 6 steps connects these concepts.'}
          {' '}<button type="button" className="text-blue underline" onClick={onClear}>Clear</button>
        </p>
      )}
    </fieldset>
  );
}

