/** Several lessons or relationships on one page, each shown in full, to be approved and published together. */
import { useMutation, useQueries, useQuery } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { Link } from 'react-router';
import { api, tagged, unwrap } from '../../api/client';
import { CitationList } from '../../components/CitationList';
import { RichText } from '../../components/content/richText';
import {
  Badge, Button, Card, Checkbox, Dialog, EmptyState, ErrorState, Loading, PageHeader, Pagination, QueryView, StatusBadge,
  Tabs,
} from '../../components/ui';
import { humanize, useListParams } from '../../lib/utils';
import { lessonItem, publishAll, relationItem, type ReviewItem, type ReviewOutcome } from './bulkReview';

const PAGE_SIZE = 50;

export function BulkReviewPage() {
  const params = useListParams();
  const tab = params.get('tab') === 'relations' ? 'relations' : 'lessons';
  const [outcome, setOutcome] = useState<ReviewOutcome | null>(null);

  return (
    <>
      <PageHeader title="Review in bulk"
        description="Read each item and its sources, select the correct ones, then publish them together. You cannot review your own work."
        breadcrumbs={[{ label: 'Review queue', to: '/review' }, { label: 'Review in bulk' }]} />
      <Tabs label="Content" value={tab} onChange={(next) => { setOutcome(null); params.set({ tab: next, page: null }); }}
        tabs={[{ id: 'lessons', label: 'Lessons' }, { id: 'relations', label: 'Relationships' }]} />
      {outcome && (
        <div role="status" className="mb-4 rounded-lg border border-line bg-white p-4">
          <p className="font-semibold">{outcome.published} published{outcome.failed.length > 0 && `, ${outcome.failed.length} not published`}.</p>
          <ul className="mt-1 text-sm text-danger">
            {outcome.failed.map((f) => <li key={f.key}>{f.label}: {f.message}</li>)}
          </ul>
        </div>
      )}
      {tab === 'lessons' ? <Lessons onDone={setOutcome} /> : <Relations onDone={setOutcome} />}
    </>
  );
}

type Row = { key: string; title: ReactNode; label: string; body: ReactNode; item: ReviewItem | null; blocked?: string };

function Lessons({ onDone }: { onDone: (outcome: ReviewOutcome) => void }) {
  const params = useListParams();
  const queue = useQuery({
    queryKey: ['reviews', 'bulk', 'lessons', params.page],
    queryFn: () => unwrap(api.GET('/api/v1/reviews/queue', { params: { query: { page: params.page, pageSize: PAGE_SIZE } } })),
  });
  const versions = useQueries({
    queries: (queue.data?.items ?? []).map((row) => ({
      queryKey: ['reviews', 'bulk', 'lesson', row.versionId],
      queryFn: () => tagged(api.GET('/api/v1/knowledge/{id}/versions/{versionId}', {
        params: { path: { id: row.knowledgeItemId, versionId: row.versionId } },
      })),
    })),
  });

  return (
    <QueryView query={queue}>
      {(page) => {
        const rows = page.items.map((entry, i): Row => {
          const detail = versions[i];
          const version = detail?.data?.data;
          return {
            key: entry.versionId, label: entry.title,
            title: <Link className="text-blue hover:underline" to={`/manage/knowledge/${entry.knowledgeItemId}?version=${entry.versionId}`}>{entry.title}</Link>,
            item: version ? lessonItem(entry.knowledgeItemId, entry.versionId, entry.title, version.status, detail.data!.etag) : null,
            body: detail?.isError ? <ErrorState error={detail.error} onRetry={() => void detail.refetch()} />
              : !version ? <Loading rows={1} /> : (
                <div className="flex flex-col gap-3">
                  {version.changeNote && <p className="text-sm text-muted">Author's note: {version.changeNote}</p>}
                  <p>{version.summary}</p>
                  {(version.content.learningObjectives?.length ?? 0) > 0 && (
                    <ul className="list-disc pl-5 text-sm">{version.content.learningObjectives!.map((o) => <li key={o.id}>{o.text}</li>)}</ul>
                  )}
                  {!!version.content.introduction && <RichText document={version.content.introduction} field="introduction" highlights={[]} />}
                  <RichText document={version.content.mainTheory} field="mainTheory" highlights={[]} />
                  {version.content.keyConcepts?.map((c) => <p key={c.id} className="text-sm"><strong>{c.term}:</strong> {c.explanation}</p>)}
                  <CitationList citations={version.references} />
                </div>
              ),
          };
        });
        return (
          <>
            <Selection key={page.page} noun="lessons" rows={rows} onDone={onDone} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        );
      }}
    </QueryView>
  );
}

function Relations({ onDone }: { onDone: (outcome: ReviewOutcome) => void }) {
  const params = useListParams();
  const list = (status: 'Submitted' | 'UnderReview') => ({
    queryKey: ['reviews', 'bulk', 'relations', status, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/graph/relations', { params: { query: { status, page: params.page, pageSize: PAGE_SIZE } } })),
  });
  const submitted = useQuery(list('Submitted'));
  const claimed = useQuery(list('UnderReview'));
  const entries = [...(claimed.data?.items ?? []), ...(submitted.data?.items ?? [])];
  const details = useQueries({
    queries: entries.map((row) => ({
      queryKey: ['reviews', 'bulk', 'relation', row.id],
      queryFn: () => tagged(api.GET('/api/v1/graph/relations/{id}', { params: { path: { id: row.id } } })),
    })),
  });
  // A relationship can only be published between published concepts; the library answers that for each end.
  const ends = [...new Set(entries.flatMap((r) => [r.source.id, r.target.id]))];
  const published = useQueries({
    queries: ends.map((id) => ({
      queryKey: ['reviews', 'bulk', 'published', id],
      queryFn: () => unwrap(api.GET('/api/v1/knowledge/{idOrSlug}', { params: { path: { idOrSlug: id } } })),
    })),
  });
  const isPublished = new Map(ends.map((id, i) => [id, published[i]?.isSuccess]));
  const checking = published.some((p) => p.isPending);

  if (submitted.isError || claimed.isError) {
    return <ErrorState error={submitted.error ?? claimed.error} onRetry={() => { void submitted.refetch(); void claimed.refetch(); }} />;
  }
  if (!submitted.data || !claimed.data) return <Loading rows={3} />;

  const rows = entries.map((entry, i): Row => {
    const label = `${entry.source.label} — ${entry.typeLabel} — ${entry.target.label}`;
    const detail = details[i];
    const relation = detail?.data?.data;
    const ready = isPublished.get(entry.source.id) && isPublished.get(entry.target.id);
    const blocked = relation && !relation.canReview ? 'You wrote or edited this, so someone else must review it.'
      : !checking && !ready ? 'Publish both concepts first.' : undefined;
    return {
      key: entry.id, label, blocked,
      title: <Link className="text-blue hover:underline" to={`/manage/relations?open=${entry.id}`}>{label}</Link>,
      item: relation && ready && !blocked ? relationItem(entry.id, label, entry.status, detail.data!.etag) : null,
      body: detail?.isError ? <ErrorState error={detail.error} onRetry={() => void detail.refetch()} />
        : !relation ? <Loading rows={1} /> : (
          <div className="flex flex-col gap-2 text-sm">
            <p>Certainty: {humanize(relation.relation.certainty)}{relation.relation.context && ` · ${relation.relation.context}`}</p>
            {relation.evidenceNote && <p className="text-muted">Evidence note: {relation.evidenceNote}</p>}
            {relation.replaces && <p className="text-warning">Publishing this retires: {relation.replaces.source.label} — {relation.replaces.typeLabel} — {relation.replaces.target.label}</p>}
            <CitationList citations={relation.references} />
          </div>
        ),
    };
  });
  const totalPages = Math.max(submitted.data.totalPages, claimed.data.totalPages);
  return (
    <>
      <Selection key={params.page} noun="relationships" rows={rows} onDone={onDone} />
      <Pagination page={params.page} totalPages={totalPages} total={submitted.data.totalCount + claimed.data.totalCount} onPage={params.setPage} />
    </>
  );
}

function Selection({ noun, rows, onDone }: { noun: string; rows: Row[]; onDone: (outcome: ReviewOutcome) => void }) {
  // The item is captured when ticked, so what gets published is the version that was on screen.
  const [selected, setSelected] = useState<Map<string, ReviewItem>>(new Map());
  const [confirming, setConfirming] = useState(false);
  const [attested, setAttested] = useState(false);
  const [progress, setProgress] = useState(0);
  const ready = rows.filter((r) => r.item);
  const chosen = rows.flatMap((r) => selected.get(r.key) ?? []);

  const publish = useMutation({
    mutationFn: () => publishAll(chosen, setProgress),
    onSuccess: (outcome) => {
      setSelected(new Map());
      setConfirming(false);
      setAttested(false);
      onDone(outcome);
    },
  });

  const toggle = (items: ReviewItem[], on: boolean) => setSelected((current) => {
    const next = new Map(current);
    for (const item of items) {
      if (on) next.set(item.key, item);
      else next.delete(item.key);
    }
    return next;
  });

  if (rows.length === 0) return <EmptyState title={`No ${noun} are waiting on this page`} />;
  return (
    <>
      <div className="sticky top-16 z-10 mb-3 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-line bg-white p-3 shadow-card">
        <Checkbox label={`Select all ${ready.length} on this page`} disabled={ready.length === 0}
          checked={ready.length > 0 && ready.every((r) => selected.has(r.key))}
          onChange={(e) => toggle(ready.map((r) => r.item!), e.target.checked)} />
        <Button disabled={chosen.length === 0} onClick={() => setConfirming(true)}>Approve and publish {chosen.length}</Button>
      </div>
      <ul className="flex flex-col gap-3">
        {rows.map((row) => (
          <li key={row.key}>
            <Card>
              <div className="mb-3 flex flex-wrap items-center gap-3">
                <Checkbox label={<span className="sr-only">Select {row.label}</span>} disabled={!row.item}
                  checked={selected.has(row.key)} onChange={(e) => row.item && toggle([row.item], e.target.checked)} />
                <h2 className="text-lg font-semibold">{row.title}</h2>
                {row.item && <StatusBadge status={row.item.status} />}
                {row.blocked && <Badge tone="warning">{row.blocked}</Badge>}
              </div>
              {row.body}
            </Card>
          </li>
        ))}
      </ul>
      <Dialog open={confirming} title={`Publish ${chosen.length} ${noun}?`}
        onClose={() => { if (!publish.isPending) { setConfirming(false); setAttested(false); } }}>
        <p className="mb-3 text-muted">Learners will see them as approved by you, and each one is recorded in your name.</p>
        <Checkbox label="I have read every selected item and checked it against its sources." checked={attested}
          disabled={publish.isPending} onChange={(e) => setAttested(e.target.checked)} />
        {publish.isPending && <p aria-live="polite" className="mt-3 text-sm">Publishing {progress + 1} of {chosen.length}. Keep this page open.</p>}
        <div className="mt-5 flex justify-end gap-2">
          <Button variant="secondary" disabled={publish.isPending} onClick={() => { setConfirming(false); setAttested(false); }}>Cancel</Button>
          <Button disabled={!attested} busy={publish.isPending} onClick={() => publish.mutate()}>Publish {chosen.length}</Button>
        </div>
      </Dialog>
    </>
  );
}
