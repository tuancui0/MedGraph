import type { ManageQuiz, QuestionInput, QuestionType } from '../../api/types';

export type DraftOption = { key: string; text: string; matchText: string; isCorrect: boolean };

export type DraftQuestion = {
  key: string; type: QuestionType; prompt: string; explanation: string; points: number;
  knowledgeItemId: string | null; knowledgeName: string | null; options: DraftOption[];
};

const option = (text = '', isCorrect = false): DraftOption => ({ key: crypto.randomUUID(), text, matchText: '', isCorrect });

function defaultOptions(type: QuestionType): DraftOption[] {
  switch (type) {
    case 'TrueFalse': return [option('True', true), option('False')];
    case 'FillBlank': return [option('', true)];
    case 'Matching': return [option('', true), option('', true)];
    case 'SingleChoice': return [option('', true), option()];
    default: return [option('', true), option()];
  }
}

export const newQuestion = (): DraftQuestion => ({
  key: crypto.randomUUID(), type: 'SingleChoice', prompt: '', explanation: '', points: 1,
  knowledgeItemId: null, knowledgeName: null, options: defaultOptions('SingleChoice'),
});

export function changeType(question: DraftQuestion, type: QuestionType): DraftQuestion {
  const bothChoice = [question.type, type].every((t) => t === 'SingleChoice' || t === 'MultipleChoice');
  if (!bothChoice) return { ...question, type, options: defaultOptions(type) };
  const first = question.options.findIndex((o) => o.isCorrect);
  return {
    ...question, type,
    options: type === 'SingleChoice' ? question.options.map((o, i) => ({ ...o, isCorrect: i === first })) : question.options,
  };
}

export const toDrafts = (questions: ManageQuiz['questions']): DraftQuestion[] =>
  questions.map((q) => ({
    key: q.id, type: q.type, prompt: q.prompt, explanation: q.explanation, points: q.points,
    knowledgeItemId: q.knowledgeItemId, knowledgeName: q.knowledgeName,
    options: q.options.map((o) => ({ key: crypto.randomUUID(), text: o.text, matchText: o.matchText ?? '', isCorrect: o.isCorrect })),
  }));

export const toQuestionInput = (q: DraftQuestion): QuestionInput => ({
  type: q.type, prompt: q.prompt.trim(), explanation: q.explanation.trim(), points: q.points, knowledgeItemId: q.knowledgeItemId,
  options: q.options.map((o) => ({
    text: o.text.trim(), isCorrect: q.type === 'Matching' || q.type === 'FillBlank' ? true : o.isCorrect,
    matchText: q.type === 'Matching' ? o.matchText.trim() : null,
  })),
});

/** Mirrors the server's rules so problems show before saving. Returns the first problem, or null. */
export function questionProblem(q: DraftQuestion): string | null {
  if (!q.prompt.trim()) return 'Write the question.';
  if (!q.explanation.trim()) return 'Write an explanation.';
  if (!Number.isInteger(q.points) || q.points < 1 || q.points > 100) return 'Points must be between 1 and 100.';
  if (q.options.length === 0 || q.options.some((o) => !o.text.trim())) return 'Fill in every option.';
  const different = (values: string[]) => new Set(values.map((v) => v.trim().replace(/\s+/g, ' ').toLowerCase())).size === values.length;
  if (!different(q.options.map((o) => o.text))) return 'Options must be different.';
  const correct = q.options.filter((o) => o.isCorrect).length;
  if (q.type === 'FillBlank') return null;
  if (q.options.length < 2) return 'Give at least two options.';
  if (q.type === 'Matching') {
    if (q.options.some((o) => !o.matchText.trim())) return 'Complete every pair.';
    return different(q.options.map((o) => o.matchText)) ? null : 'Each match must be different.';
  }
  if (q.type === 'MultipleChoice') return correct >= 1 ? null : 'Mark at least one correct option.';
  return correct === 1 ? null : 'Mark exactly one correct option.';
}
