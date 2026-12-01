import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api, ifMatch, tagged, unwrap, type Tagged } from '../../api/client';
import type { components } from '../../api/schema';
import { CitationList } from '../../components/CitationList';
import {
  Button, ConfirmDialog, DataTable, Dialog, EmptyState, FormError, Input, PageHeader, Pagination, QueryView,
  SectionTitle, Select, StatusBadge, Textarea,
} from '../../components/ui';
import { toast } from '../../components/ui/toast';
import { usePermissions, useUser } from '../../lib/auth';
import { emptyToNull, humanize, useListParams } from '../../lib/utils';
import { SearchPicker, searchManagedKnowledge, useRelationTypes, type Picked } from '../shared/lookups';
import { CitationEditor, ReviewHistory, reviewActions, WorkflowButtons, type DraftCitation } from './shared';

type Relation = components['schemas']['RelationDto'];
type Certainty = components['schemas']['Certainty'];

/** Creates a relationship, edits a draft, or proposes a replacement for a published one. */
function RelationForm({ existing, replaces, onDone }: { existing?: Tagged<Relation>; replaces?: Relation; onDone: () => void }) {
  const types = useRelationTypes();
  const base = existing?.data ?? replaces;
  const [source, setSource] = useState<Picked | null>(base ? { id: base.relation.source.id, label: base.relation.source.label } : null);
  const [target, setTarget] = useState<Picked | null>(base ? { id: base.relation.target.id, label: base.relation.target.label } : null);
  const [typeId, setTypeId] = useState(base?.relation.relationTypeId ?? '');
  const [certainty, setCertainty] = useState<Certainty>(base?.relation.certainty ?? 'Established');
  const [context, setContext] = useState(base?.relation.context ?? '');
  const [note, setNote] = useState(base?.evidenceNote ?? '');
  const [citations, setCitations] = useState<DraftCitation[]>(
    () => base?.references.map((r) => ({ referenceId: r.referenceId, title: r.title, locator: r.locator, note: r.note })) ?? []);

  const save = useMutation({
    meta: { silent: true },
    mutationFn: () => {
      const body = {
        sourceItemId: source!.id, targetItemId: target!.id, relationTypeId: typeId, certainty,
        context: emptyToNull(context), evidenceNote: emptyToNull(note),
        references: citations.map(({ referenceId, locator, note }) => ({ referenceId, locator, note })),
        replacesRelationId: replaces?.relation.id ?? existing?.data.replacesRelationId ?? null,
      };
      return unwrap(existing
        ? api.PUT('/api/v1/graph/relations/{id}', { params: { path: { id: existing.data.relation.id } }, headers: ifMatch(existing.etag), body })
        : api.POST('/api/v1/graph/relations', { body }));
    },
    onSuccess: () => { toast.success('Draft saved.'); onDone(); },
  });

  const concept = (label: string, value: Picked | null, set: (v: Picked | null) => void) => value ? (
    <div>
      <p className="text-sm font-medium text-navy">{label}</p>
      <p className="flex items-center justify-between gap-2 rounded-lg border border-line px-3 py-2">
        <span>{value.label}</span><button type="button" className="text-sm text-blue underline" onClick={() => set(null)}>Change</button>
      </p>
    </div>
  ) : <SearchPicker label={label} queryKey="concept" search={searchManagedKnowledge} onPick={set} />;

  return (
    <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
      {concept('From concept', source, setSource)}
      <Select label="Relationship" required value={typeId} onChange={(e) => setTypeId(e.target.value)}>
        <option value="">Choose a relationship</option>
        {types.data?.filter((t) => t.isActive).map((t) => <option key={t.id} value={t.id}>{t.label}</option>)}
      </Select>
      {concept('To concept', target, setTarget)}
      <Select label="Certainty" value={certainty} onChange={(e) => setCertainty(e.target.value as Certainty)}>
        <option value="Established">Established</option><option value="ContextDependent">Depends on context</option><option value="Uncertain">Uncertain</option>
      </Select>
      <Input label="Context (when does this hold?)" maxLength={500} value={context} onChange={(e) => setContext(e.target.value)} />
      <Textarea label="Evidence note" maxLength={2000} value={note} onChange={(e) => setNote(e.target.value)} />
      <div><SectionTitle>Evidence</SectionTitle><CitationEditor value={citations} onChange={setCitations} /></div>
      <FormError error={save.error} />
      <Button type="submit" busy={save.isPending} disabled={!source || !target || !typeId} className="self-start">Save draft</Button>
    </form>
  );
}

function RelationDialog({ id, onClose }: { id: string; onClose: () => void }) {
  const user = useUser()!;
  const permissions = usePermissions();
  const [mode, setMode] = useState<'view' | 'edit' | 'replace'>('view');
  const [deleting, setDeleting] = useState(false);
  const query = useQuery({
    queryKey: ['relation', id],
    queryFn: () => tagged(api.GET('/api/v1/graph/relations/{id}', { params: { path: { id } } })),
  });

  const act = useMutation({
    mutationFn: ({ action, comment, etag }: { action: string; comment: string | null; etag: string }) => {
      const params = { path: { id } };
      const headers = ifMatch(etag);
      switch (action) {
        case 'submit': return unwrap(api.POST('/api/v1/graph/relations/{id}/submit', { params, headers }));
        case 'withdraw': return unwrap(api.POST('/api/v1/graph/relations/{id}/withdraw', { params, headers }));
        case 'claim': return unwrap(api.POST('/api/v1/graph/relations/{id}/claim', { params, headers }));
        case 'approve': return unwrap(api.POST('/api/v1/graph/relations/{id}/approve', { params, headers, body: { comment } }));
        case 'request-changes': return unwrap(api.POST('/api/v1/graph/relations/{id}/request-changes', { params, headers, body: { comment } }));
        case 'reject': return unwrap(api.POST('/api/v1/graph/relations/{id}/reject', { params, headers, body: { comment } }));
        case 'reopen': return unwrap(api.POST('/api/v1/graph/relations/{id}/reopen', { params, headers }));
        default: return unwrap(api.POST('/api/v1/graph/relations/{id}/publish', { params, headers }));
      }
    },
  });
  const remove = useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/v1/graph/relations/{id}', { params: { path: { id } } })),
    onSuccess: onClose,
    onError: () => setDeleting(false),
  });

  return (
    <Dialog open wide title="Relationship" onClose={onClose}>
      <QueryView query={query} rows={2}>
        {({ data, etag }) => {
          const r = data.relation;
          const owns = permissions.isAdmin || r.createdBy === user.id;
          if (mode === 'edit') return <RelationForm key={etag} existing={{ data, etag }} onDone={() => setMode('view')} />;
          if (mode === 'replace') return <RelationForm replaces={data} onDone={onClose} />;
          return (
            <div className="flex flex-col gap-4">
              <p className="text-lg"><strong>{r.source.label}</strong> {r.typeLabel} <strong>{r.target.label}</strong></p>
              {data.replaces && data.replaces.status === 'Published' && (
                <p className="rounded-lg border border-warning/30 bg-warning/5 px-3 py-2 text-sm text-warning">
                  Publishing this retires: <strong>{data.replaces.source.label}</strong> {data.replaces.typeLabel}{' '}
                  <strong>{data.replaces.target.label}</strong>
                </p>
              )}
              <div className="flex flex-wrap items-center gap-2"><StatusBadge status={r.status} /><span className="text-sm text-muted">{humanize(r.certainty)}{r.context && ` · ${r.context}`}</span></div>
              {data.evidenceNote && <p className="text-sm whitespace-pre-wrap">{data.evidenceNote}</p>}
              <div><SectionTitle>Evidence</SectionTitle><CitationList citations={data.references} /></div>
              <div><SectionTitle>Review history</SectionTitle><ReviewHistory reviews={data.reviews} /></div>
              <WorkflowButtons busy={act.isPending} onAct={(action, comment) => act.mutate({ action, comment, etag })}
                actions={reviewActions(r.status, { owns, canReview: data.canReview, canPublish: permissions.isAdmin || permissions.isReviewer })} />
              <div className="flex flex-wrap gap-2 border-t border-line pt-3">
                {r.status === 'Draft' && owns && <Button variant="secondary" onClick={() => setMode('edit')}>Edit draft</Button>}
                {r.status === 'Published' && <Button variant="secondary" onClick={() => setMode('replace')}>Propose a correction</Button>}
                {((r.status === 'Draft' && owns) || (r.status === 'Published' && permissions.isAdmin)) && (
                  <Button variant="danger" onClick={() => setDeleting(true)}>{r.status === 'Published' ? 'Retire' : 'Delete draft'}</Button>
                )}
              </div>
              <ConfirmDialog open={deleting} title={r.status === 'Published' ? 'Retire relationship' : 'Delete draft'}
                message={r.status === 'Published' ? 'Students will no longer see this relationship. Its history is kept.' : 'This draft will be deleted.'}
                confirmLabel={r.status === 'Published' ? 'Retire' : 'Delete'} busy={remove.isPending}
                onClose={() => setDeleting(false)} onConfirm={() => remove.mutate()} />
            </div>
          );
        }}
      </QueryView>
    </Dialog>
  );
}

export function RelationManagePage() {
  const params = useListParams();
  const status = params.get('status') as components['schemas']['RelationStatus'] | undefined;
  const openId = params.get('open');
  const [creating, setCreating] = useState(false);
  const [concept, setConcept] = useState<Picked | null>(null);
  const query = useQuery({
    queryKey: ['relations', status, concept?.id, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/graph/relations', { params: { query: { status, itemId: concept?.id, page: params.page } } })),
  });

  return (
    <>
      <PageHeader title="Relationships" description="Statements connecting two concepts. Each needs evidence and review."
        actions={<Button onClick={() => setCreating(true)}>New relationship</Button>} />
      <div className="mb-4 grid max-w-2xl items-start gap-3 sm:grid-cols-2">
        <Select label="Status" value={status ?? ''} onChange={(e) => params.set({ status: e.target.value || null })}>
          <option value="">Any status</option>
          {['Draft', 'Submitted', 'UnderReview', 'Approved', 'Published', 'Rejected', 'Retired'].map((s) => <option key={s} value={s}>{humanize(s)}</option>)}
        </Select>
        {concept ? (
          <div><p className="text-sm font-medium text-navy">Concept</p><Button variant="secondary" onClick={() => setConcept(null)}>{concept.label} ✕</Button></div>
        ) : <SearchPicker label="Filter by concept" queryKey="concept" search={searchManagedKnowledge} onPick={(c) => { setConcept(c); params.setPage(1); }} />}
      </div>
      <QueryView query={query}>
        {(page) => page.items.length === 0 ? <EmptyState title="No relationships found" /> : (
          <>
            <DataTable caption="Relationships" rows={page.items} rowKey={(r) => r.id} columns={[
              { header: 'Statement', cell: (r) => <span><strong>{r.source.label}</strong> {r.typeLabel} <strong>{r.target.label}</strong></span> },
              { header: 'Certainty', cell: (r) => humanize(r.certainty) },
              { header: 'Status', cell: (r) => <StatusBadge status={r.status} /> },
              { header: 'Actions', cell: (r) => <Button small variant="secondary" onClick={() => params.set({ open: r.id, page: String(params.page) })}>Open</Button> },
            ]} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
      {creating && <Dialog open wide title="New relationship" onClose={() => setCreating(false)}><RelationForm onDone={() => setCreating(false)} /></Dialog>}
      {openId && <RelationDialog key={openId} id={openId} onClose={() => params.set({ open: null, page: String(params.page) })} />}
    </>
  );
}
