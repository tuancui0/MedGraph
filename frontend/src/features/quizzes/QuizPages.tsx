import { useMutation, useQuery } from '@tanstack/react-query';
import { useNavigate, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Badge, Button, ButtonLink, Card, EmptyState, Input, PageHeader, Pagination, QueryView } from '../../components/ui';
import { useDebounced, useListParams } from '../../lib/utils';
import { AttemptRunner } from './AttemptRunner';
import { AttemptResults } from './AttemptResults';

export function QuizListPage() {
  const params = useListParams();
  const navigate = useNavigate();
  const term = params.get('q') ?? '';
  const q = useDebounced(term.trim());
  const topicId = params.get('topic');
  const knowledgeItemId = params.get('concept');
  const query = useQuery({
    queryKey: ['quizzes', q, topicId, knowledgeItemId, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/quizzes', { params: { query: { q: q || undefined, topicId, knowledgeItemId, page: params.page } } })),
  });
  const start = useMutation({
    mutationFn: (id: string) => unwrap(api.POST('/api/v1/quizzes/{id}/attempts', { params: { path: { id } } })),
    onSuccess: (attempt) => navigate(`/quizzes/attempts/${attempt.attemptId}`),
  });

  return (
    <>
      <PageHeader title="Quizzes" description="Test your understanding. Results feed your review list."
        actions={(topicId || knowledgeItemId) && <Button variant="secondary" onClick={() => params.set({ topic: null, concept: null })}>Show all quizzes</Button>} />
      <Input label="Search quizzes" type="search" className="mb-5 max-w-md" value={term} onChange={(e) => params.set({ q: e.target.value || null })} />
      <QueryView query={query}>
        {(page) => page.items.length === 0 ? (
          <EmptyState title="No quizzes available">Quizzes appear after a medical reviewer publishes them.</EmptyState>
        ) : (
          <>
            <ul className="grid gap-4 lg:grid-cols-2">
              {page.items.map((quiz) => {
                const exhausted = quiz.maxAttempts !== null && quiz.attemptsUsed >= quiz.maxAttempts && !quiz.openAttemptId;
                return (
                  <li key={quiz.id}>
                    <Card className="flex h-full flex-col gap-3">
                      <h2 className="font-semibold">{quiz.title}</h2>
                      {quiz.description && <p className="text-sm text-muted">{quiz.description}</p>}
                      <div className="flex flex-wrap gap-2">
                        <Badge>{quiz.questionCount} question{quiz.questionCount === 1 ? '' : 's'}</Badge>
                        <Badge>Pass at {quiz.passScorePercent}%</Badge>
                        {quiz.timeLimitSeconds !== null && <Badge tone="warning">{Math.round(quiz.timeLimitSeconds / 60)} min limit</Badge>}
                        {quiz.maxAttempts !== null && <Badge>{quiz.attemptsUsed} of {quiz.maxAttempts} attempts used</Badge>}
                        {quiz.bestScore !== null && <Badge tone="success">Best {quiz.bestScore} / {quiz.totalPoints}</Badge>}
                      </div>
                      <Button className="mt-auto self-start" disabled={exhausted} busy={start.isPending && start.variables === quiz.id}
                        onClick={() => start.mutate(quiz.id)}>
                        {quiz.openAttemptId ? 'Resume attempt' : exhausted ? 'No attempts left' : 'Start quiz'}
                      </Button>
                    </Card>
                  </li>
                );
              })}
            </ul>
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
    </>
  );
}

/** One address for an attempt: the questions while it is open, the review once it is finished. */
export function AttemptPage() {
  const { id = '' } = useParams();
  const query = useQuery({
    queryKey: ['attempt', id],
    // Reloading mid-attempt must not overwrite answers being typed.
    staleTime: Infinity,
    gcTime: 0,
    queryFn: () => unwrap(api.GET('/api/v1/quizzes/attempts/{attemptId}', { params: { path: { attemptId: id } } })),
  });

  return (
    <QueryView query={query}>
      {(attempt) => (
        <>
          <PageHeader title={attempt.quizTitle} breadcrumbs={[{ label: 'Quizzes', to: '/quizzes' }, { label: attempt.result ? 'Results' : 'Attempt' }]}
            actions={attempt.result && <ButtonLink variant="secondary" to="/quizzes">Back to quizzes</ButtonLink>} />
          {attempt.result
            ? <AttemptResults result={attempt.result} />
            : <AttemptRunner key={attempt.attemptId} attempt={attempt} onFinished={() => void query.refetch()} />}
        </>
      )}
    </QueryView>
  );
}
