/** Lessons still waiting for medical review: read-only, always labelled, and apart from the reviewed library. */
import { useQuery } from '@tanstack/react-query';
import { Network } from 'lucide-react';
import { Link, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { CitationList } from '../../components/CitationList';
import { RichText } from '../../components/content/richText';
import {
  Badge, ButtonLink, Card, EducationalNotice, EmptyState, PageHeader, Pagination, QueryView, SectionTitle,
} from '../../components/ui';
import { formatDate, useListParams } from '../../lib/utils';
import { fresh } from './unreviewedAccess';
import { Warning, WhenEnabled } from './UnreviewedShared';

export function UnreviewedListPage() {
  return (
    <>
      <PageHeader title="Unreviewed material" description="Lessons waiting for a medical reviewer."
        actions={<ButtonLink to="/unreviewed/graph"><Network aria-hidden className="size-4" />View as graph</ButtonLink>} />
      <Warning />
      <WhenEnabled><List /></WhenEnabled>
      <EducationalNotice />
    </>
  );
}

function List() {
  const params = useListParams();
  const query = useQuery({
    ...fresh,
    queryKey: ['unreviewed', 'lessons', params.page],
    queryFn: () => unwrap(api.GET('/api/v1/unreviewed/lessons', { params: { query: { page: params.page, pageSize: 20 } } })),
  });
  return (
    <QueryView query={query}>
      {(page) => page.items.length === 0 ? (
        <EmptyState title="Nothing is waiting for review">Reviewed lessons are in the library.</EmptyState>
      ) : (
        <>
          <p className="mb-3 text-sm text-muted">{page.totalCount} lesson{page.totalCount === 1 ? '' : 's'}</p>
          <ul className="flex flex-col gap-3">
            {page.items.map((item) => (
              <li key={item.id} className="rounded-xl border border-line bg-white p-5 shadow-card">
                <div className="flex flex-wrap items-center gap-2">
                  <Link to={`/unreviewed/${item.id}`} className="text-lg font-semibold text-blue hover:underline">{item.title}</Link>
                  <Badge>{item.typeName}</Badge>
                  <Badge tone="warning">Unreviewed</Badge>
                </div>
                <p className="mt-1 line-clamp-2 max-w-3xl text-muted">{item.summary}</p>
              </li>
            ))}
          </ul>
          <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
        </>
      )}
    </QueryView>
  );
}

export function UnreviewedLessonPage() {
  return (
    <>
      <Warning />
      <WhenEnabled><Lesson /></WhenEnabled>
      <EducationalNotice />
    </>
  );
}

function Lesson() {
  const { id = '' } = useParams();
  const query = useQuery({
    ...fresh,
    queryKey: ['unreviewed', 'lesson', id],
    queryFn: () => unwrap(api.GET('/api/v1/unreviewed/lessons/{id}', { params: { path: { id } } })),
  });
  return (
    <QueryView query={query}>
      {(lesson) => {
        const objectives = lesson.content.learningObjectives ?? [];
        const concepts = lesson.content.keyConcepts ?? [];
        return (
          <article className="flex max-w-4xl flex-col gap-5">
            <PageHeader title={lesson.title}
              breadcrumbs={[{ label: 'Unreviewed material', to: '/unreviewed' }, { label: lesson.title }]}
              description={<span className="flex flex-wrap gap-2">
                <Badge>{lesson.typeName}</Badge>
                <Badge tone="warning">Unreviewed</Badge>
                <span className="text-sm text-muted">Submitted {formatDate(lesson.submittedAt)}</span>
              </span>} />
            <p className="max-w-[70ch] text-lg text-muted">{lesson.summary}</p>
            {objectives.length > 0 && (
              <Card>
                <SectionTitle>Learning objectives</SectionTitle>
                <ul className="list-disc space-y-1 pl-5">{objectives.map((o) => <li key={o.id}>{o.text}</li>)}</ul>
              </Card>
            )}
            {!!lesson.content.introduction && (
              <Card>
                <SectionTitle>Introduction</SectionTitle>
                <RichText document={lesson.content.introduction} field="introduction" highlights={[]} />
              </Card>
            )}
            <Card>
              <SectionTitle>Main theory</SectionTitle>
              <RichText document={lesson.content.mainTheory} field="mainTheory" highlights={[]} />
            </Card>
            {concepts.length > 0 && (
              <Card>
                <SectionTitle>Key concepts</SectionTitle>
                <dl className="grid gap-4 sm:grid-cols-2">
                  {concepts.map((c) => (
                    <div key={c.id}><dt className="font-semibold text-navy">{c.term}</dt><dd className="text-muted">{c.explanation}</dd></div>
                  ))}
                </dl>
              </Card>
            )}
            <Card>
              <SectionTitle>References</SectionTitle>
              <CitationList citations={lesson.references} />
            </Card>
          </article>
        );
      }}
    </QueryView>
  );
}
