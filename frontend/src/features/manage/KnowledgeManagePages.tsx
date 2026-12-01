import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { VersionStatus } from '../../api/types';
import {
  Badge, Button, ButtonLink, Card, DataTable, Dialog, EmptyState, FormError, Input, PageHeader, Pagination, QueryView, SectionTitle,
  Select, StatusBadge,
} from '../../components/ui';
import { formatDateTime, humanize, useDebounced, useListParams } from '../../lib/utils';
import { useKnowledgeTypes } from '../shared/lookups';

const statuses: VersionStatus[] = ['Draft', 'Submitted', 'UnderReview', 'Approved', 'Published', 'Rejected'];

function CreateConceptDialog({ onClose }: { onClose: () => void }) {
  const navigate = useNavigate();
  const types = useKnowledgeTypes();
  const [name, setName] = useState('');
  const [typeId, setTypeId] = useState('');
  const q = useDebounced(name.trim());
  const similar = useQuery({
    queryKey: ['duplicates', q],
    enabled: q.length >= 2,
    queryFn: () => unwrap(api.GET('/api/v1/knowledge/duplicates', { params: { query: { name: q } } })),
  });
  const create = useMutation({
    meta: { silent: true },
    mutationFn: () => unwrap(api.POST('/api/v1/knowledge', {
      body: { typeId, name: name.trim(), slug: null, aliases: [], specialtyIds: [], primarySpecialtyId: null },
    })),
    onSuccess: (item) => navigate(`/manage/knowledge/${item.id}`),
  });

  return (
    <Dialog open title="New concept" onClose={onClose}>
      <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); create.mutate(); }}>
        <Input label="Name" required maxLength={200} value={name} onChange={(e) => setName(e.target.value)} />
        {!!similar.data?.length && (
          <div className="rounded-lg border border-warning/30 bg-warning/5 p-3 text-sm">
            <p className="font-medium text-warning">Similar concepts already exist</p>
            <ul className="mt-1 list-disc pl-5">
              {similar.data.map((c) => <li key={c.id}><Link className="text-blue underline" to={`/manage/knowledge/${c.id}`}>{c.name}</Link> ({c.typeCode})</li>)}
            </ul>
          </div>
        )}
        <Select label="Type" required value={typeId} onChange={(e) => setTypeId(e.target.value)}>
          <option value="">Choose a type</option>
          {types.data?.filter((t) => t.isActive).map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
        </Select>
        <FormError error={create.error} />
        <Button type="submit" busy={create.isPending} disabled={!name.trim() || !typeId}>Create draft</Button>
      </form>
    </Dialog>
  );
}

export function KnowledgeManagePage() {
  const params = useListParams();
  const term = params.get('q') ?? '';
  const q = useDebounced(term.trim());
  const status = params.get('status') as VersionStatus | undefined;
  const [creating, setCreating] = useState(false);
  const query = useQuery({
    queryKey: ['manage', 'knowledge', q, status, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/knowledge/manage', { params: { query: { q: q || undefined, status, page: params.page } } })),
  });

  return (
    <>
      <PageHeader title="Knowledge management" description="Create concepts, write lessons and follow them through review."
        actions={<Button onClick={() => setCreating(true)}>New concept</Button>} />
      <div className="mb-4 grid max-w-2xl gap-3 sm:grid-cols-[2fr_1fr]">
        <Input label="Search by name" type="search" value={term} onChange={(e) => params.set({ q: e.target.value || null })} />
        <Select label="Latest status" value={status ?? ''} onChange={(e) => params.set({ status: e.target.value || null })}>
          <option value="">Any status</option>
          {statuses.map((s) => <option key={s} value={s}>{humanize(s)}</option>)}
        </Select>
      </div>
      <QueryView query={query}>
        {(page) => page.items.length === 0 ? <EmptyState title="No concepts found">Create a concept to start writing.</EmptyState> : (
          <>
            <DataTable caption="Concepts" rows={page.items} rowKey={(r) => r.id} columns={[
              { header: 'Name', cell: (r) => <Link className="font-medium text-blue hover:underline" to={`/manage/knowledge/${r.id}`}>{r.name}</Link> },
              { header: 'Type', cell: (r) => r.typeCode },
              { header: 'Latest version', cell: (r) => <span className="flex flex-wrap items-center gap-2">v{r.latestVersionNumber} <StatusBadge status={r.latestStatus} /></span> },
              { header: 'Visibility', cell: (r) => r.archivedAt ? <Badge tone="danger">Archived</Badge> : r.isPublished ? <Badge tone="success">Live</Badge> : <Badge>Not published</Badge> },
              { header: 'Updated', cell: (r) => formatDateTime(r.updatedAt) },
            ]} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
      {creating && <CreateConceptDialog onClose={() => setCreating(false)} />}
    </>
  );
}

export function ReviewQueuePage() {
  const params = useListParams();
  const lessons = useQuery({
    queryKey: ['reviews', 'lessons', params.page],
    queryFn: () => unwrap(api.GET('/api/v1/reviews/queue', { params: { query: { page: params.page } } })),
  });
  const submitted = useQuery({
    queryKey: ['reviews', 'relations', 'Submitted'],
    queryFn: () => unwrap(api.GET('/api/v1/graph/relations', { params: { query: { status: 'Submitted', pageSize: 100 } } })),
  });
  const claimed = useQuery({
    queryKey: ['reviews', 'relations', 'UnderReview'],
    queryFn: () => unwrap(api.GET('/api/v1/graph/relations', { params: { query: { status: 'UnderReview', pageSize: 100 } } })),
  });
  const quizzes = useQuery({
    queryKey: ['reviews', 'quizzes'],
    queryFn: () => unwrap(api.GET('/api/v1/quizzes/manage', { params: { query: { status: 'Submitted', pageSize: 100 } } })),
  });
  const relations = [...(submitted.data?.items ?? []), ...(claimed.data?.items ?? [])];

  return (
    <>
      <PageHeader title="Review queue" description="Content waiting for a medical reviewer. You cannot review your own work."
        actions={<ButtonLink to="/review/bulk">Review in bulk</ButtonLink>} />
      <div className="flex flex-col gap-5">
        <Card>
          <SectionTitle>Lessons</SectionTitle>
          <QueryView query={lessons} rows={2}>
            {(page) => page.items.length === 0 ? <p className="text-sm text-muted">No lessons are waiting.</p> : (
              <>
                <ul className="divide-y divide-line">
                  {page.items.map((i) => (
                    <li key={i.versionId} className="flex flex-wrap items-center justify-between gap-2 py-3">
                      <Link className="font-medium text-blue hover:underline" to={`/manage/knowledge/${i.knowledgeItemId}?version=${i.versionId}`}>{i.title} (v{i.versionNumber})</Link>
                      <span className="flex items-center gap-3 text-sm text-muted">{formatDateTime(i.submittedAt)} <StatusBadge status={i.status} /></span>
                    </li>
                  ))}
                </ul>
                <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
              </>
            )}
          </QueryView>
        </Card>
        <Card>
          <SectionTitle>Relationships</SectionTitle>
          {relations.length === 0 ? <p className="text-sm text-muted">{submitted.isError || claimed.isError ? 'Relationships could not be loaded.' : 'No relationships are waiting.'}</p> : (
            <ul className="divide-y divide-line">
              {relations.map((r) => (
                <li key={r.id} className="flex flex-wrap items-center justify-between gap-2 py-3">
                  <Link className="font-medium text-blue hover:underline" to={`/manage/relations?open=${r.id}`}>{r.source.label} — {r.typeLabel} — {r.target.label}</Link>
                  <StatusBadge status={r.status} />
                </li>
              ))}
            </ul>
          )}
        </Card>
        <Card>
          <SectionTitle>Quizzes</SectionTitle>
          <QueryView query={quizzes} rows={1}>
            {(page) => page.items.length === 0 ? <p className="text-sm text-muted">No quizzes are waiting.</p> : (
              <ul className="divide-y divide-line">
                {page.items.map((quiz) => (
                  <li key={quiz.id} className="py-3"><Link className="font-medium text-blue hover:underline" to={`/manage/quizzes/${quiz.id}`}>{quiz.title}</Link></li>
                ))}
              </ul>
            )}
          </QueryView>
        </Card>
      </div>
    </>
  );
}
