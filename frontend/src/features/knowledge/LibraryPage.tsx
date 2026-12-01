import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Badge, Button, EducationalNotice, EmptyState, Input, PageHeader, Pagination, QueryView, Select } from '../../components/ui';
import { formatDate, useDebounced, useListParams } from '../../lib/utils';
import { useKnowledgeTypes, useSpecialtyOptions } from '../shared/lookups';

export function LibraryPage() {
  const params = useListParams();
  const term = params.get('q') ?? '';
  const q = useDebounced(term.trim());
  const typeId = params.get('typeId');
  const specialtyId = params.get('specialtyId');
  const sort = params.get('sort') ?? 'title';
  const types = useKnowledgeTypes();
  const specialties = useSpecialtyOptions();

  const query = useQuery({
    queryKey: ['knowledge', q, typeId, specialtyId, sort, params.page],
    placeholderData: (previous) => previous,
    queryFn: () => unwrap(api.GET('/api/v1/knowledge', {
      params: { query: { q: q || undefined, typeId, specialtyId, sort, page: params.page, pageSize: 20 } },
    })),
  });
  const filtered = !!(q || typeId || specialtyId);

  return (
    <>
      <PageHeader title="Knowledge library" description="Published, reviewed lessons." />
      <div role="search" className="mb-5 grid gap-3 md:grid-cols-[2fr_1fr_1fr_1fr]">
        <Input label="Search" type="search" value={term} onChange={(e) => params.set({ q: e.target.value || null })} />
        <Select label="Type" value={typeId ?? ''} onChange={(e) => params.set({ typeId: e.target.value || null })}>
          <option value="">All types</option>
          {types.data?.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
        </Select>
        <Select label="Specialty" value={specialtyId ?? ''} onChange={(e) => params.set({ specialtyId: e.target.value || null })}>
          <option value="">All specialties</option>
          {specialties.data?.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
        </Select>
        <Select label="Sort by" value={sort} onChange={(e) => params.set({ sort: e.target.value })}>
          <option value="title">Title</option>
          <option value="-publishedAt">Newest</option>
        </Select>
      </div>

      <QueryView query={query}>
        {(page) => page.items.length === 0 ? (
          <EmptyState title={filtered ? 'No lessons match these filters' : 'No lessons published yet'}
            action={filtered && <Button variant="secondary" small onClick={() => params.set({ q: null, typeId: null, specialtyId: null })}>Clear filters</Button>}>
            {filtered ? 'Try fewer words or remove a filter.' : 'Lessons appear after a medical reviewer approves and publishes them.'}
          </EmptyState>
        ) : (
          <>
            <p aria-live="polite" className="mb-3 text-sm text-muted">{page.totalCount} lesson{page.totalCount === 1 ? '' : 's'}</p>
            <ul className="flex flex-col gap-3">
              {page.items.map((item) => (
                <li key={item.id} className="rounded-xl border border-line bg-white p-5 shadow-card">
                  <div className="flex flex-wrap items-center gap-2">
                    <Link to={`/knowledge/${item.slug}`} className="text-lg font-semibold text-blue hover:underline">{item.title}</Link>
                    <Badge>{item.type.name}</Badge>
                    {item.specialties.map((s) => <Badge key={s.id} tone="info">{s.name}</Badge>)}
                  </div>
                  <p className="mt-1 line-clamp-2 max-w-3xl text-muted">{item.summary}</p>
                  <p className="mt-2 text-sm text-muted">Published {formatDate(item.publishedAt)}</p>
                </li>
              ))}
            </ul>
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
      <EducationalNotice />
    </>
  );
}
