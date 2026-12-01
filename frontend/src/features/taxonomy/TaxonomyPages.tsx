import { useQuery } from '@tanstack/react-query';
import { ArrowRight, Network } from 'lucide-react';
import { Link, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import {
  ButtonLink, Card, EducationalNotice, EmptyState, Input, PageHeader, Pagination, QueryView, SectionTitle,
} from '../../components/ui';
import { useDebounced, useListParams } from '../../lib/utils';

function NodeCards({ items, empty }: {
  items: { id: string; to: string; name: string; description: string | null; meta?: string }[]; empty: string;
}) {
  if (items.length === 0) return <EmptyState title={empty}>Content appears here once an editor adds it.</EmptyState>;
  return (
    <ul className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
      {items.map((item) => (
        <li key={item.id}>
          <Link to={item.to} className="group flex h-full flex-col rounded-xl border border-line bg-white p-5 shadow-card hover:border-blue">
            <span className="flex items-start justify-between gap-3">
              <span className="font-semibold text-navy">{item.name}</span>
              <ArrowRight aria-hidden className="size-4 shrink-0 text-muted group-hover:text-blue" />
            </span>
            {item.description && <span className="mt-1 line-clamp-3 text-sm text-muted">{item.description}</span>}
            {item.meta && <span className="mt-auto pt-3 text-sm font-medium text-teal">{item.meta}</span>}
          </Link>
        </li>
      ))}
    </ul>
  );
}

const count = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;

export function SpecialtyExplorerPage() {
  const params = useListParams();
  const term = params.get('q') ?? '';
  const q = useDebounced(term);
  const query = useQuery({
    queryKey: ['specialties', q, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/specialties', { params: { query: { q: q || undefined, page: params.page, pageSize: 24 } } })),
  });

  return (
    <>
      <PageHeader title="Specialties" description="Browse subjects, chapters and topics." />
      <Input label="Search specialties" className="mb-5 max-w-md" type="search" value={term}
        onChange={(e) => params.set({ q: e.target.value || null })} />
      <QueryView query={query}>
        {(page) => (
          <>
            <NodeCards empty={q ? 'No specialty matches your search' : 'No specialties yet'}
              items={page.items.map((s) => ({ id: s.id, to: `/specialties/${s.slug}`, name: s.name, description: s.description, meta: count(s.subjectCount, 'subject') }))} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
    </>
  );
}

export function SpecialtyPage() {
  const { idOrSlug = '' } = useParams();
  const query = useQuery({
    queryKey: ['specialty', idOrSlug],
    queryFn: () => unwrap(api.GET('/api/v1/specialties/{idOrSlug}', { params: { path: { idOrSlug } } })),
  });

  return (
    <QueryView query={query}>
      {({ specialty, subjects }) => (
        <>
          <PageHeader title={specialty.name} description={specialty.description}
            breadcrumbs={[{ label: 'Specialties', to: '/specialties' }, { label: specialty.name }]}
            actions={<>
              <ButtonLink variant="secondary" to={`/knowledge?specialtyId=${specialty.id}`}>Lessons</ButtonLink>
              <ButtonLink to={`/graph?specialty=${specialty.id}`}><Network aria-hidden className="size-4" />Knowledge graph</ButtonLink>
            </>} />
          <SectionTitle>Subjects</SectionTitle>
          <NodeCards empty="No subjects yet"
            items={subjects.map((s) => ({ id: s.id, to: `/subjects/${s.id}`, name: s.name, description: s.description, meta: count(s.chapterCount, 'chapter') }))} />
        </>
      )}
    </QueryView>
  );
}

/** The ancestors of a node, for breadcrumbs. */
function useSubject(id: string | undefined) {
  return useQuery({
    queryKey: ['subject', id],
    enabled: !!id,
    queryFn: () => unwrap(api.GET('/api/v1/subjects/{id}', { params: { path: { id: id! } } })),
  });
}

function useSpecialtyCrumb(id: string | undefined) {
  const query = useQuery({
    queryKey: ['specialty', id],
    enabled: !!id,
    queryFn: () => unwrap(api.GET('/api/v1/specialties/{idOrSlug}', { params: { path: { idOrSlug: id! } } })),
  });
  return query.data
    ? { label: query.data.specialty.name, to: `/specialties/${query.data.specialty.slug}` }
    : { label: 'Specialty', to: '/specialties' };
}

export function SubjectPage() {
  const { id = '' } = useParams();
  const query = useSubject(id);
  const specialty = useSpecialtyCrumb(query.data?.subject.specialtyId);

  return (
    <QueryView query={query}>
      {({ subject, chapters }) => (
        <>
          <PageHeader title={subject.name} description={subject.description}
            breadcrumbs={[{ label: 'Specialties', to: '/specialties' }, specialty, { label: subject.name }]} />
          <SectionTitle>Chapters</SectionTitle>
          <NodeCards empty="No chapters yet"
            items={chapters.map((c) => ({ id: c.id, to: `/chapters/${c.id}`, name: c.name, description: c.description, meta: count(c.topicCount, 'topic') }))} />
        </>
      )}
    </QueryView>
  );
}

function useChapter(id: string | undefined) {
  return useQuery({
    queryKey: ['chapter', id],
    enabled: !!id,
    queryFn: () => unwrap(api.GET('/api/v1/chapters/{id}', { params: { path: { id: id! } } })),
  });
}

export function ChapterPage() {
  const { id = '' } = useParams();
  const query = useChapter(id);
  const subject = useSubject(query.data?.chapter.subjectId);
  const progress = useQuery({ queryKey: ['learning', 'progress'], queryFn: () => unwrap(api.GET('/api/v1/learning/progress')) });
  const byTopic = new Map(progress.data?.flatMap((s) => s.topics.map((t) => [t.id, t] as const)));

  return (
    <QueryView query={query}>
      {({ chapter, topics }) => (
        <>
          <PageHeader title={chapter.name} description={chapter.description}
            breadcrumbs={[
              { label: 'Specialties', to: '/specialties' },
              { label: subject.data?.subject.name ?? 'Subject', to: `/subjects/${chapter.subjectId}` },
              { label: chapter.name },
            ]} />
          <SectionTitle>Topics</SectionTitle>
          <NodeCards empty="No topics yet"
            items={topics.map((t) => {
              const done = byTopic.get(t.id);
              return { id: t.id, to: `/topics/${t.id}`, name: t.name, description: t.description,
                meta: done ? `${done.completed} of ${done.total} lessons completed` : undefined };
            })} />
        </>
      )}
    </QueryView>
  );
}

export function TopicPage() {
  const { id = '' } = useParams();
  const query = useQuery({
    queryKey: ['topic', id],
    queryFn: () => unwrap(api.GET('/api/v1/topics/{id}', { params: { path: { id } } })),
  });
  const chapter = useChapter(query.data?.topic.chapterId);
  const quizzes = useQuery({
    queryKey: ['quizzes', 'topic', id],
    queryFn: () => unwrap(api.GET('/api/v1/quizzes', { params: { query: { topicId: id } } })),
  });

  return (
    <QueryView query={query}>
      {({ topic, lessons }) => (
        <>
          <PageHeader title={topic.name} description={topic.description}
            breadcrumbs={[
              { label: 'Specialties', to: '/specialties' },
              { label: chapter.data?.chapter.name ?? 'Chapter', to: `/chapters/${topic.chapterId}` },
              { label: topic.name },
            ]} />
          <div className="grid gap-5 lg:grid-cols-[2fr_1fr]">
            <Card>
              <SectionTitle>Lessons</SectionTitle>
              {lessons.length === 0 ? <p className="text-sm text-muted">No published lessons in this topic yet.</p> : (
                <ol className="divide-y divide-line">
                  {lessons.map((lesson, i) => (
                    <li key={lesson.id} className="flex gap-3 py-3">
                      <span aria-hidden className="flex size-7 shrink-0 items-center justify-center rounded-full bg-navy/8 text-sm font-semibold text-navy">{i + 1}</span>
                      <div className="min-w-0">
                        <Link className="font-medium text-blue hover:underline" to={`/knowledge/${lesson.slug}`}>{lesson.title}</Link>
                        <p className="line-clamp-2 text-sm text-muted">{lesson.summary}</p>
                      </div>
                    </li>
                  ))}
                </ol>
              )}
            </Card>
            <Card>
              <SectionTitle>Quizzes</SectionTitle>
              {quizzes.data?.items.length ? (
                <ul className="flex flex-col gap-2">
                  {quizzes.data.items.map((quiz) => (
                    <li key={quiz.id}><Link className="text-blue hover:underline" to={`/quizzes?topic=${id}`}>{quiz.title}</Link></li>
                  ))}
                </ul>
              ) : <p className="text-sm text-muted">{quizzes.isError ? 'Quizzes could not be loaded.' : 'No quizzes for this topic.'}</p>}
            </Card>
          </div>
          <EducationalNotice />
        </>
      )}
    </QueryView>
  );
}
