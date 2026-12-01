import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Badge, ButtonLink, Card, EducationalNotice, EmptyState, PageHeader, ProgressBar, QueryView, SectionTitle } from '../../components/ui';
import { useUser } from '../../lib/auth';
import { formatDateTime, percent } from '../../lib/utils';

export function Stat({ label, value, children }: { label: string; value: string | number; children?: React.ReactNode }) {
  return (
    <Card>
      <p className="text-sm text-muted">{label}</p>
      <p className="mt-1 text-3xl font-bold text-navy">{value}</p>
      {children}
    </Card>
  );
}

export function DashboardPage() {
  const user = useUser();
  const query = useQuery({
    queryKey: ['learning', 'dashboard'],
    queryFn: () => unwrap(api.GET('/api/v1/learning/dashboard')),
  });

  return (
    <>
      <PageHeader title={`Welcome, ${user?.displayName ?? ''}`} description="Pick up where you left off." />
      <QueryView query={query}>
        {(d) => (
          <div className="flex flex-col gap-6">
            <div className="grid gap-4 sm:grid-cols-3">
              <Stat label="Lessons completed" value={`${d.completedLessons} / ${d.publishedLessons}`}>
                <div className="mt-3">
                  <ProgressBar value={d.completedLessons} max={d.publishedLessons} label="Lessons completed" />
                  <p className="mt-1 text-sm text-muted">{percent(d.completedLessons, d.publishedLessons)}% of published lessons</p>
                </div>
              </Stat>
              <Stat label="Lessons in progress" value={d.inProgressLessons} />
              <Stat label="Bookmarks" value={d.bookmarks}>
                <Link className="mt-2 inline-block text-sm text-blue underline" to="/progress?tab=bookmarks">View bookmarks</Link>
              </Stat>
            </div>

            <div className="grid gap-5 lg:grid-cols-2">
              <Card>
                <SectionTitle>Continue learning</SectionTitle>
                {d.continueLearning.length === 0 ? (
                  <EmptyState title="Nothing in progress" action={<ButtonLink to="/specialties" small>Explore specialties</ButtonLink>}>
                    Lessons you open will appear here until you mark them complete.
                  </EmptyState>
                ) : (
                  <ul className="divide-y divide-line">
                    {d.continueLearning.map((item) => (
                      <li key={item.lesson.id} className="flex flex-wrap items-center justify-between gap-2 py-3">
                        <div className="min-w-0">
                          <Link className="font-medium text-blue hover:underline" to={`/knowledge/${item.lesson.slug}`}>{item.lesson.title}</Link>
                          <p className="text-sm text-muted">Last opened {formatDateTime(item.lastViewedAt)}</p>
                        </div>
                        {item.updatedSinceCompletion && <Badge tone="warning">Updated since you completed it</Badge>}
                      </li>
                    ))}
                  </ul>
                )}
              </Card>

              <Card>
                <SectionTitle>Needs review</SectionTitle>
                <p className="mb-2 text-sm text-muted">Concepts where your latest quiz answers scored below {d.reviewThresholdPercent}%.</p>
                {d.needsReview.length === 0 ? (
                  <p className="py-4 text-sm text-muted">No concepts are flagged. Only quiz answers can flag a concept.</p>
                ) : (
                  <ul className="divide-y divide-line">
                    {d.needsReview.map((item) => (
                      <li key={item.lesson.id} className="flex items-center justify-between gap-3 py-3">
                        <Link className="font-medium text-blue hover:underline" to={`/knowledge/${item.lesson.slug}`}>{item.lesson.title}</Link>
                        <Badge tone="warning">{item.percent}% on {item.questions} question{item.questions === 1 ? '' : 's'}</Badge>
                      </li>
                    ))}
                  </ul>
                )}
              </Card>
            </div>

            <Card>
              <SectionTitle action={<Link className="text-sm text-blue underline" to="/quizzes">All quizzes</Link>}>Recent quiz attempts</SectionTitle>
              {d.recentAttempts.length === 0 ? (
                <p className="text-sm text-muted">You have not taken a quiz yet.</p>
              ) : (
                <ul className="divide-y divide-line">
                  {d.recentAttempts.map((a) => (
                    <li key={a.attemptId} className="flex flex-wrap items-center justify-between gap-2 py-3">
                      <div>
                        <Link className="font-medium text-blue hover:underline" to={`/quizzes/attempts/${a.attemptId}`}>{a.quizTitle}</Link>
                        <p className="text-sm text-muted">{formatDateTime(a.startedAt)}</p>
                      </div>
                      {a.score === null ? <Badge tone="info">In progress</Badge> : (
                        <Badge tone={a.passed ? 'success' : 'warning'}>{a.score} / {a.maxScore} · {a.passed ? 'Passed' : 'Not passed'}</Badge>
                      )}
                    </li>
                  ))}
                </ul>
              )}
            </Card>
          </div>
        )}
      </QueryView>
      <EducationalNotice />
    </>
  );
}
