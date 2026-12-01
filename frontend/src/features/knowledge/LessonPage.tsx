import { useMutation, useQuery } from '@tanstack/react-query';
import { Bookmark, BookmarkCheck, CheckCircle2, Highlighter, Network, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { Highlight, KnowledgeDetail } from '../../api/types';
import { CitationList } from '../../components/CitationList';
import { readSelection, RichText, type TextSelection } from '../../components/content/richText';
import { Badge, Button, ButtonLink, Card, EducationalNotice, PageHeader, QueryView, SectionTitle } from '../../components/ui';
import { queryClient } from '../../lib/query';
import { formatDate } from '../../lib/utils';
import { NotesPanel } from './NotesPanel';

const colors = ['yellow', 'green', 'blue', 'pink'] as const;

export function LessonPage() {
  const { slug = '' } = useParams();
  const query = useQuery({
    queryKey: ['lesson', slug],
    queryFn: () => unwrap(api.GET('/api/v1/knowledge/{idOrSlug}', { params: { path: { idOrSlug: slug } } })),
  });
  return <QueryView query={query}>{(lesson) => <Lesson key={lesson.version.id} lesson={lesson} />}</QueryView>;
}

function Lesson({ lesson }: { lesson: KnowledgeDetail }) {
  const id = lesson.id;
  const [selection, setSelection] = useState<TextSelection | null>(null);

  const state = useQuery({
    queryKey: ['learning', 'state', id],
    queryFn: () => unwrap(api.GET('/api/v1/learning/knowledge/{id}', { params: { path: { id } } })),
  });
  const highlights = useQuery({
    queryKey: ['highlights', id],
    queryFn: () => unwrap(api.GET('/api/v1/highlights', { params: { query: { knowledgeItemId: id } } })),
  });
  const related = useQuery({
    queryKey: ['graph', 'node', id],
    queryFn: () => unwrap(api.GET('/api/v1/graph/nodes/{id}', { params: { path: { id } } })),
  });
  const quizzes = useQuery({
    queryKey: ['quizzes', 'concept', id],
    queryFn: () => unwrap(api.GET('/api/v1/quizzes', { params: { query: { knowledgeItemId: id } } })),
  });

  // Opening a lesson counts as a visit, never as completion.
  const { mutate: recordView } = useMutation({
    meta: { silent: true, keepCache: true },
    mutationFn: () => unwrap(api.PUT('/api/v1/learning/knowledge/{id}/view', { params: { path: { id } } })),
    // Only study data changes; the lesson itself does not need to be fetched again.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['learning'] }),
  });
  useEffect(() => recordView(), [recordView]);

  const completion = useMutation({
    mutationFn: (done: boolean) => {
      const options = { params: { path: { id } } };
      return unwrap(done
        ? api.PUT('/api/v1/learning/knowledge/{id}/completion', options)
        : api.DELETE('/api/v1/learning/knowledge/{id}/completion', options));
    },
  });
  const bookmark = useMutation({
    mutationFn: (save: boolean) => {
      const options = { params: { path: { knowledgeItemId: id } } };
      return unwrap(save
        ? api.PUT('/api/v1/bookmarks/{knowledgeItemId}', options)
        : api.DELETE('/api/v1/bookmarks/{knowledgeItemId}', options));
    },
  });
  const addHighlight = useMutation({
    mutationFn: ({ color, ...range }: TextSelection & { color: string }) =>
      unwrap(api.POST('/api/v1/highlights', {
        body: { knowledgeItemId: id, knowledgeVersionId: lesson.version.id, comment: null, color, ...range },
      })),
    onSuccess: () => {
      setSelection(null);
      window.getSelection()?.removeAllRanges();
    },
  });
  const removeHighlight = useMutation({
    mutationFn: (highlightId: string) =>
      unwrap(api.DELETE('/api/v1/highlights/{id}', { params: { path: { id: highlightId } } })),
  });

  useEffect(() => {
    const track = () => {
      const next = readSelection(window.getSelection());
      // Keep the last passage while focus moves to the colour buttons.
      if (next) setSelection(next);
    };
    document.addEventListener('selectionchange', track);
    return () => document.removeEventListener('selectionchange', track);
  }, []);

  const done = state.data?.progress === 'Completed';
  const saved = state.data?.isBookmarked ?? false;
  const content = lesson.content;
  const objectives = content.learningObjectives ?? [];
  const concepts = content.keyConcepts ?? [];
  const mine = highlights.data ?? [];

  const sections = [
    objectives.length > 0 && ['objectives', 'Learning objectives'],
    content.introduction && ['introduction', 'Introduction'],
    ['theory', 'Main theory'],
    concepts.length > 0 && ['concepts', 'Key concepts'],
    ['related', 'Related knowledge'],
    ['references', 'References'],
  ].filter(Boolean) as [string, string][];

  const completeButton = (
    <Button variant={done ? 'secondary' : 'primary'} busy={completion.isPending} disabled={!state.data}
      onClick={() => completion.mutate(!done || !!state.data?.updatedSinceCompletion)}>
      <CheckCircle2 aria-hidden className="size-4" />
      {state.data?.updatedSinceCompletion ? 'Mark updated lesson as completed' : done ? 'Completed — mark as not done' : 'Mark as completed'}
    </Button>
  );

  return (
    <>
      <PageHeader title={lesson.title}
        breadcrumbs={[{ label: 'Library', to: '/knowledge' }, { label: lesson.title }]}
        description={<span className="flex flex-wrap gap-2">
          <Badge>{lesson.type.name}</Badge>
          {lesson.specialties.map((s) => <Badge key={s.id} tone="info">{s.name}</Badge>)}
          {state.data?.updatedSinceCompletion && <Badge tone="warning">Updated since you completed it</Badge>}
        </span>}
        actions={<>
          <Button variant="secondary" disabled={!state.data} busy={bookmark.isPending} aria-pressed={saved} onClick={() => bookmark.mutate(!saved)}>
            {saved ? <BookmarkCheck aria-hidden className="size-4 text-teal" /> : <Bookmark aria-hidden className="size-4" />}
            {saved ? 'Bookmarked' : 'Bookmark'}
          </Button>
          <ButtonLink to={`/graph?root=${id}`}><Network aria-hidden className="size-4" />Open in graph</ButtonLink>
        </>} />

      <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_20rem] 2xl:grid-cols-[13rem_minmax(0,1fr)_20rem]">
        <nav aria-label="In this lesson" className="hidden 2xl:block">
          <ul className="sticky top-24 flex flex-col gap-1 text-sm">
            {sections.map(([anchor, label]) => <li key={anchor}><a className="block rounded px-2 py-1.5 text-muted hover:bg-white hover:text-navy" href={`#${anchor}`}>{label}</a></li>)}
          </ul>
        </nav>

        <article className="flex min-w-0 flex-col gap-5">
          <p className="max-w-[70ch] text-lg text-muted">{lesson.summary}</p>
          {objectives.length > 0 && (
            <Card id="objectives">
              <SectionTitle>Learning objectives</SectionTitle>
              <ul className="list-disc space-y-1 pl-5">{objectives.map((o) => <li key={o.id}>{o.text}</li>)}</ul>
            </Card>
          )}
          {!!content.introduction && (
            <Card id="introduction">
              <SectionTitle>Introduction</SectionTitle>
              <RichText document={content.introduction} field="introduction" highlights={mine} />
            </Card>
          )}
          <Card id="theory">
            <SectionTitle>Main theory</SectionTitle>
            <RichText document={content.mainTheory} field="mainTheory" highlights={mine} />
          </Card>
          {concepts.length > 0 && (
            <Card id="concepts">
              <SectionTitle>Key concepts</SectionTitle>
              <dl className="grid gap-4 sm:grid-cols-2">
                {concepts.map((c) => (
                  <div key={c.id}>
                    <dt className="font-semibold text-navy">
                      {c.knowledgeItemId ? <Link className="text-blue underline" to={`/graph?root=${c.knowledgeItemId}`}>{c.term}</Link> : c.term}
                    </dt>
                    <dd className="text-muted">{c.explanation}</dd>
                  </div>
                ))}
              </dl>
            </Card>
          )}
          <Card id="related">
            <SectionTitle>Related knowledge</SectionTitle>
            <QueryView query={related} rows={1}>
              {(detail) => detail.related.length === 0 ? <p className="text-sm text-muted">No published relationships yet.</p> : (
                <ul className="divide-y divide-line">
                  {detail.related.map((r) => (
                    <li key={r.relationId} className="flex flex-wrap items-baseline gap-2 py-2">
                      <span className="text-sm text-muted">{r.label}</span>
                      <Link className="font-medium text-blue hover:underline" to={`/knowledge/${r.node.slug}`}>{r.node.label}</Link>
                      {r.certainty !== 'Established' && <Badge tone="warning">{r.certainty === 'Uncertain' ? 'Uncertain' : 'Depends on context'}</Badge>}
                      {r.context && <span className="text-sm text-muted">({r.context})</span>}
                    </li>
                  ))}
                </ul>
              )}
            </QueryView>
          </Card>
          <Card id="references">
            <SectionTitle>References</SectionTitle>
            <CitationList citations={lesson.references} />
            <p className="mt-4 text-sm text-muted">
              Version {lesson.version.number} · published {formatDate(lesson.version.publishedAt)} · approved by {lesson.version.approvedBy}
              {lesson.version.reviewDueAt && <> · next review {formatDate(lesson.version.reviewDueAt)}</>}
            </p>
          </Card>
          <div className="flex justify-end">{completeButton}</div>
        </article>

        <aside aria-label="Study tools" className="flex flex-col gap-4 lg:sticky lg:top-20 lg:max-h-[calc(100dvh-6rem)] lg:self-start lg:overflow-y-auto">
          {completeButton}
          <Card>
            <SectionTitle><span className="flex items-center gap-2"><Highlighter aria-hidden className="size-4" />Highlights</span></SectionTitle>
            {selection ? (
              <div className="mb-3 rounded-lg border border-line p-3">
                <p className="line-clamp-3 text-sm">“{selection.quotedText}”</p>
                <div className="mt-2 flex flex-wrap gap-2">
                  {colors.map((color) => (
                    <button key={color} type="button" disabled={addHighlight.isPending}
                      onClick={() => addHighlight.mutate({ ...selection, color })}
                      className={`mark-${color} min-h-9 rounded-md px-3 text-sm capitalize`}>{color}</button>
                  ))}
                  <Button variant="ghost" small onClick={() => setSelection(null)}>Cancel</Button>
                </div>
              </div>
            ) : <p className="mb-2 text-sm text-muted">Select text in one paragraph of the lesson to highlight it.</p>}
            {highlights.isError && <p className="text-sm text-danger">Highlights could not be loaded.</p>}
            <ul className="flex flex-col gap-2">
              {mine.map((h: Highlight) => (
                <li key={h.id} className="flex items-start gap-2">
                  <span className={`mark-${h.color} flex-1 rounded px-1 text-sm`}>{h.quotedText}
                    {!h.isCurrentVersion && <span className="block text-muted">From an earlier version</span>}
                  </span>
                  <button type="button" aria-label="Remove highlight" className="p-1 text-muted hover:text-danger" onClick={() => removeHighlight.mutate(h.id)}>
                    <Trash2 className="size-4" />
                  </button>
                </li>
              ))}
            </ul>
          </Card>
          <NotesPanel knowledgeItemId={id} />
          {!!quizzes.data?.items.length && (
            <Card>
              <SectionTitle>Check your understanding</SectionTitle>
              <ul className="flex flex-col gap-2">
                {quizzes.data.items.map((q) => <li key={q.id}><Link className="text-blue underline" to={`/quizzes?concept=${id}`}>{q.title}</Link></li>)}
              </ul>
            </Card>
          )}
        </aside>
      </div>
      <EducationalNotice />
    </>
  );
}
