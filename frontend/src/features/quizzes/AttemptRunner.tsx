import { Clock } from 'lucide-react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { api, ApiError, unwrap } from '../../api/client';
import type { AnswerResponse, AttemptView } from '../../api/types';
import { Button, Card, ConfirmDialog, FormError } from '../../components/ui';
import { queryClient } from '../../lib/query';
import { cx, useUnloadWarning } from '../../lib/utils';
import { emptyAnswer, isAnswered, QuestionInputView } from './QuestionInputView';

type SaveState = 'saved' | 'saving' | 'error';

export function AttemptRunner({ attempt, onFinished }: { attempt: AttemptView; onFinished: () => void }) {
  const questions = attempt.questions ?? [];
  const [index, setIndex] = useState(0);
  const [answers, setAnswers] = useState<Record<string, AnswerResponse>>(() =>
    Object.fromEntries(questions.map((q) => [q.id, q.response ?? emptyAnswer])));
  const [saveState, setSaveState] = useState<SaveState>('saved');
  const [confirming, setConfirming] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<unknown>(null);

  // Answers are saved one at a time, in order, so a late request cannot overwrite a newer one.
  const queue = useRef<Promise<void>>(Promise.resolve());
  const pending = useRef(new Map<string, AnswerResponse>());
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const finished = useRef(onFinished);
  useEffect(() => { finished.current = onFinished; });

  const flush = useCallback(() => {
    clearTimeout(timer.current);
    queue.current = queue.current.then(async () => {
      for (const [questionId, body] of [...pending.current]) {
        try {
          await unwrap(api.PUT('/api/v1/quizzes/attempts/{attemptId}/answers/{questionId}', {
            params: { path: { attemptId: attempt.attemptId, questionId } }, body,
          }));
          if (pending.current.get(questionId) === body) pending.current.delete(questionId);
        } catch (failure) {
          // Submitted in another tab, or time ran out: nothing more can be saved, so show the result.
          if (failure instanceof ApiError && failure.code === 'attempt_closed') {
            pending.current.clear();
            finished.current();
            return;
          }
          setSaveState('error');
          setError(failure);
          return;
        }
      }
      if (pending.current.size === 0) {
        setSaveState('saved');
        setError(null);
      }
    });
    return queue.current;
  }, [attempt.attemptId]);

  function change(questionId: string, answer: AnswerResponse) {
    setAnswers((current) => ({ ...current, [questionId]: answer }));
    pending.current.set(questionId, answer);
    setSaveState('saving');
    clearTimeout(timer.current);
    timer.current = setTimeout(() => void flush(), 600);
  }

  const submit = useCallback(async (timedOut = false) => {
    setSubmitting(true);
    await flush();
    // Unsaved answers would be lost, unless time has run out and the server no longer accepts them.
    if (pending.current.size > 0 && !timedOut) {
      setSubmitting(false);
      setConfirming(false);
      return;
    }
    try {
      await unwrap(api.POST('/api/v1/quizzes/attempts/{attemptId}/submit', { params: { path: { attemptId: attempt.attemptId } } }));
      await queryClient.invalidateQueries();
      onFinished();
    } catch (failure) {
      setError(failure);
      setSubmitting(false);
      setConfirming(false);
    }
  }, [attempt.attemptId, flush, onFinished]);

  useEffect(() => () => void flush(), [flush]);
  useUnloadWarning(saveState !== 'saved');

  // The countdown follows the server's clock, whatever the device clock says.
  const [offset] = useState(() => Date.parse(attempt.serverTime) - Date.now());
  const deadline = attempt.deadlineAt ? Date.parse(attempt.deadlineAt) : null;
  const [remaining, setRemaining] = useState(() => (deadline === null ? null : deadline - Date.now() - offset));
  const expired = useRef(false);
  useEffect(() => {
    if (deadline === null) return;
    const tick = setInterval(() => {
      const left = deadline - Date.now() - offset;
      setRemaining(left);
      if (left <= 0 && !expired.current) {
        expired.current = true;
        void submit(true);
      }
    }, 500);
    return () => clearInterval(tick);
  }, [deadline, offset, submit]);

  const question = questions[index];
  if (!question) return <p>This quiz has no questions.</p>;
  const answered = questions.filter((q) => isAnswered(answers[q.id])).length;
  const seconds = remaining === null ? null : Math.max(0, Math.ceil(remaining / 1000));

  return (
    <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_16rem]">
      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2 text-sm text-muted">
          <span>Question {index + 1} of {questions.length} · {question.points} point{question.points === 1 ? '' : 's'}</span>
          <span aria-live="polite" className={saveState === 'error' ? 'text-danger' : undefined}>
            {saveState === 'saved' ? 'Answers saved' : saveState === 'saving' ? 'Saving…' : 'Not saved'}
          </span>
        </div>
        <h2 className="mb-4 text-lg font-semibold whitespace-pre-wrap">{question.prompt}</h2>
        <QuestionInputView key={question.id} question={question} answer={answers[question.id] ?? emptyAnswer}
          onChange={(a) => change(question.id, a)} />
        {error ? (
          <div className="mt-3 flex flex-col items-start gap-2">
            <FormError error={error} />
            <Button small variant="secondary" onClick={() => { setSaveState('saving'); void flush(); }}>Try saving again</Button>
          </div>
        ) : null}
        <div className="mt-6 flex justify-between gap-2">
          <Button variant="secondary" disabled={index === 0} onClick={() => { void flush(); setIndex(index - 1); }}>Previous</Button>
          {index < questions.length - 1
            ? <Button onClick={() => { void flush(); setIndex(index + 1); }}>Next</Button>
            : <Button onClick={() => setConfirming(true)}>Finish quiz</Button>}
        </div>
      </Card>

      <aside className="flex flex-col gap-4">
        {seconds !== null && (
          <Card>
            <p className="flex items-center gap-2 text-sm text-muted"><Clock aria-hidden className="size-4" />Time left</p>
            <p role="timer" className={cx('text-3xl font-bold tabular-nums', seconds < 60 ? 'text-danger' : 'text-navy')}>
              {Math.floor(seconds / 60)}:{String(seconds % 60).padStart(2, '0')}
            </p>
          </Card>
        )}
        <Card>
          <p className="mb-2 text-sm text-muted">{answered} of {questions.length} answered</p>
          <ol className="grid grid-cols-5 gap-2">
            {questions.map((q, i) => (
              <li key={q.id}>
                <button type="button" onClick={() => { void flush(); setIndex(i); }} aria-current={i === index ? 'step' : undefined}
                  aria-label={`Question ${i + 1}, ${isAnswered(answers[q.id]) ? 'answered' : 'not answered'}`}
                  className={cx('size-10 rounded-lg border text-sm font-medium', i === index ? 'border-navy ring-2 ring-navy' : 'border-line',
                    isAnswered(answers[q.id]) ? 'bg-teal text-white' : 'bg-white text-ink')}>{i + 1}</button>
              </li>
            ))}
          </ol>
          <Button className="mt-4 w-full" variant="secondary" onClick={() => setConfirming(true)}>Submit</Button>
        </Card>
      </aside>

      <ConfirmDialog open={confirming} title="Submit your answers?" confirmLabel="Submit quiz" busy={submitting}
        message={answered < questions.length
          ? `${questions.length - answered} question(s) are unanswered and will score zero. You cannot change answers after submitting.`
          : 'You cannot change answers after submitting.'}
        onClose={() => setConfirming(false)} onConfirm={() => void submit()} />
    </div>
  );
}
