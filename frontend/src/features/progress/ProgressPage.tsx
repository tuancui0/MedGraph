import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Card, EmptyState, PageHeader, Pagination, ProgressBar, QueryView, Tabs } from '../../components/ui';
import { formatDateTime, humanize, percent, useListParams } from '../../lib/utils';

type Tab = 'specialties' | 'bookmarks' | 'history';

export function ProgressPage() {
  const params = useListParams();
  const tab = (params.get('tab') as Tab | undefined) ?? 'specialties';
  return (
    <>
      <PageHeader title="Learning progress" description="Completion is what you mark as done. Quiz results show which concepts need review." />
      <Tabs<Tab> label="Progress views" value={tab} onChange={(id) => params.set({ tab: id })}
        tabs={[{ id: 'specialties', label: 'By specialty' }, { id: 'bookmarks', label: 'Bookmarks' }, { id: 'history', label: 'History' }]} />
      {tab === 'specialties' && <BySpecialty />}
      {tab === 'bookmarks' && <Bookmarks page={params.page} onPage={params.setPage} />}
      {tab === 'history' && <History page={params.page} onPage={params.setPage} />}
    </>
  );
}

function BySpecialty() {
  const query = useQuery({ queryKey: ['learning', 'progress'], queryFn: () => unwrap(api.GET('/api/v1/learning/progress')) });
  return (
    <QueryView query={query}>
      {(specialties) => specialties.length === 0 ? (
        <EmptyState title="No progress to show yet">Progress appears once published lessons are organised into topics.</EmptyState>
      ) : (
        <div className="grid gap-4 lg:grid-cols-2">
          {specialties.map((s) => (
            <Card key={s.id}>
              <div className="flex items-baseline justify-between gap-3">
                <h2 className="font-semibold">{s.name}</h2>
                <span className="text-sm text-muted">{s.completed} of {s.total} · {percent(s.completed, s.total)}%</span>
              </div>
              <div className="mt-2"><ProgressBar value={s.completed} max={s.total} label={`${s.name} progress`} /></div>
              <ul className="mt-4 flex flex-col gap-3">
                {s.topics.map((t) => (
                  <li key={t.id}>
                    <div className="flex justify-between gap-3 text-sm">
                      <Link className="text-blue hover:underline" to={`/topics/${t.id}`}>{t.name} <span className="text-muted">· {t.chapterName}</span></Link>
                      <span className="shrink-0 text-muted">{t.completed}/{t.total}</span>
                    </div>
                    <div className="mt-1"><ProgressBar value={t.completed} max={t.total} label={`${t.name} progress`} /></div>
                  </li>
                ))}
              </ul>
            </Card>
          ))}
        </div>
      )}
    </QueryView>
  );
}

type PageProps = { page: number; onPage: (page: number) => void };

function Bookmarks({ page, onPage }: PageProps) {
  const query = useQuery({
    queryKey: ['bookmarks', page],
    queryFn: () => unwrap(api.GET('/api/v1/bookmarks', { params: { query: { page } } })),
  });
  return (
    <QueryView query={query}>
      {(data) => data.items.length === 0 ? (
        <EmptyState title="No bookmarks yet">Use the Bookmark button on a lesson to keep it here.</EmptyState>
      ) : (
        <>
          <ul className="divide-y divide-line rounded-xl border border-line bg-white">
            {data.items.map((b) => (
              <li key={b.lesson.id} className="flex flex-wrap justify-between gap-2 px-5 py-3">
                <Link className="font-medium text-blue hover:underline" to={`/knowledge/${b.lesson.slug}`}>{b.lesson.title}</Link>
                <span className="text-sm text-muted">Saved {formatDateTime(b.createdAt)}</span>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} totalPages={data.totalPages} total={data.totalCount} onPage={onPage} />
        </>
      )}
    </QueryView>
  );
}

function History({ page, onPage }: PageProps) {
  const query = useQuery({
    queryKey: ['learning', 'history', page],
    queryFn: () => unwrap(api.GET('/api/v1/learning/history', { params: { query: { page } } })),
  });
  return (
    <QueryView query={query}>
      {(data) => data.items.length === 0 ? <EmptyState title="No activity yet" /> : (
        <>
          <ul className="divide-y divide-line rounded-xl border border-line bg-white">
            {data.items.map((e) => (
              <li key={e.id} className="flex flex-wrap justify-between gap-2 px-5 py-3">
                <span>
                  {humanize(e.type)}{' '}
                  {e.lesson && <Link className="text-blue hover:underline" to={`/knowledge/${e.lesson.slug}`}>{e.lesson.title}</Link>}
                  {e.quizAttemptId && <Link className="text-blue hover:underline" to={`/quizzes/attempts/${e.quizAttemptId}`}>View result</Link>}
                </span>
                <span className="text-sm text-muted">{formatDateTime(e.occurredAt)}</span>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} totalPages={data.totalPages} total={data.totalCount} onPage={onPage} />
        </>
      )}
    </QueryView>
  );
}
