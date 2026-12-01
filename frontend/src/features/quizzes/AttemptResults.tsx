import { CheckCircle2, XCircle } from 'lucide-react';
import { Link } from 'react-router';
import type { AnswerResponse, AttemptView, ResultQuestion } from '../../api/types';
import { Badge, Card, ProgressBar } from '../../components/ui';
import { percent } from '../../lib/utils';

/** The answer in words. */
function describe(question: ResultQuestion, answer: AnswerResponse | null): string[] {
  if (question.type === 'FillBlank') return answer?.texts?.filter(Boolean) ?? [];
  const options = new Map(question.options?.map((o) => [o.id, o.text]));
  if (question.type === 'Matching') {
    const matches = new Map(question.matchChoices?.map((o) => [o.id, o.text]));
    return answer?.pairs?.map((p) => `${options.get(p.optionId)} → ${matches.get(p.matchId)}`) ?? [];
  }
  return answer?.optionIds?.map((id) => options.get(id) ?? '') ?? [];
}

const list = (values: string[]) =>
  values.length === 0 ? <p className="text-muted">No answer</p>
    : <ul className="list-disc pl-5">{values.map((v) => <li key={v}>{v}</li>)}</ul>;

export function AttemptResults({ result }: { result: NonNullable<AttemptView['result']> }) {
  return (
    <div className="flex flex-col gap-4">
      <Card>
        <div className="flex flex-wrap items-center justify-between gap-3">
          <p className="text-3xl font-bold text-navy">{result.score} / {result.maxScore}
            <span className="ml-3 text-lg font-medium text-muted">{percent(result.score, result.maxScore)}%</span></p>
          <div className="flex gap-2">
            {result.timedOut && <Badge tone="warning">Time ran out</Badge>}
            <Badge tone={result.passed ? 'success' : 'warning'}>{result.passed ? 'Passed' : 'Not passed'}</Badge>
          </div>
        </div>
        <div className="mt-3"><ProgressBar value={result.score} max={result.maxScore} label="Score" /></div>
      </Card>
      <ol className="flex flex-col gap-4">
        {result.questions.map((q, i) => (
          <li key={q.id}>
            <Card>
              <div className="flex items-start gap-3">
                {q.isCorrect ? <CheckCircle2 aria-hidden className="mt-0.5 size-5 shrink-0 text-success" /> : <XCircle aria-hidden className="mt-0.5 size-5 shrink-0 text-danger" />}
                <div className="min-w-0 flex-1">
                  <p className="text-sm text-muted">Question {i + 1} · {q.isCorrect ? 'Correct' : q.pointsAwarded > 0 ? 'Partly correct' : 'Incorrect'} · {q.pointsAwarded} / {q.points}</p>
                  <h2 className="font-semibold whitespace-pre-wrap">{q.prompt}</h2>
                  <div className="mt-3 grid gap-3 text-sm sm:grid-cols-2">
                    <div><p className="font-medium text-navy">Your answer</p>{list(describe(q, q.response))}</div>
                    <div>
                      <p className="font-medium text-navy">{q.type === 'FillBlank' ? 'Accepted answers' : 'Correct answer'}</p>
                      {list(q.acceptedTexts ?? describe(q, q.correct))}
                    </div>
                  </div>
                  <p className="mt-3 rounded-lg bg-canvas p-3 text-sm whitespace-pre-wrap">{q.explanation}</p>
                  {q.concept && <p className="mt-2 text-sm">Review: <Link className="text-blue underline" to={`/knowledge/${q.concept.slug}`}>{q.concept.name}</Link></p>}
                </div>
              </div>
            </Card>
          </li>
        ))}
      </ol>
    </div>
  );
}
