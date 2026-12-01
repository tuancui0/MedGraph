import type { AnswerResponse, AttemptQuestion } from '../../api/types';
import { Input, Select } from '../../components/ui';

export const emptyAnswer: AnswerResponse = { optionIds: null, pairs: null, texts: null };

export function isAnswered(answer: AnswerResponse | null | undefined): boolean {
  return !!(answer?.optionIds?.length || answer?.pairs?.length || answer?.texts?.some((t) => t.trim()));
}

/** The control for one question. It knows only what the server sends before submission. */
export function QuestionInputView({ question, answer, onChange }: {
  question: AttemptQuestion; answer: AnswerResponse; onChange: (answer: AnswerResponse) => void;
}) {
  if (question.type === 'FillBlank') {
    return (
      <Input label="Your answer" autoComplete="off" maxLength={500} value={answer.texts?.[0] ?? ''}
        onChange={(e) => onChange({ ...emptyAnswer, texts: [e.target.value] })} />
    );
  }

  if (question.type === 'Matching') {
    const chosen = new Map(answer.pairs?.map((p) => [p.optionId, p.matchId]));
    return (
      <div className="flex flex-col gap-3">
        {question.options?.map((option) => (
          <Select key={option.id} label={option.text} value={chosen.get(option.id) ?? ''}
            onChange={(e) => {
              const next = new Map(chosen);
              if (e.target.value) next.set(option.id, e.target.value);
              else next.delete(option.id);
              onChange({ ...emptyAnswer, pairs: [...next].map(([optionId, matchId]) => ({ optionId, matchId })) });
            }}>
            <option value="">Choose a match</option>
            {question.matchChoices?.map((c) => <option key={c.id} value={c.id}>{c.text}</option>)}
          </Select>
        ))}
      </div>
    );
  }

  const multiple = question.type === 'MultipleChoice';
  const selected = new Set(answer.optionIds);
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="mb-2 text-sm text-muted">{multiple ? 'Select all that apply.' : 'Select one.'}</legend>
      {question.options?.map((option) => (
        <label key={option.id} className="flex min-h-11 cursor-pointer items-center gap-3 rounded-lg border border-line px-3 py-2 has-checked:border-blue has-checked:bg-blue/5">
          <input type={multiple ? 'checkbox' : 'radio'} name={question.id} className="size-4.5 accent-navy" checked={selected.has(option.id)}
            onChange={(e) => {
              const next = multiple ? new Set(selected) : new Set<string>();
              if (e.target.checked) next.add(option.id);
              else next.delete(option.id);
              onChange({ ...emptyAnswer, optionIds: [...next] });
            }} />
          <span>{option.text}</span>
        </label>
      ))}
    </fieldset>
  );
}
