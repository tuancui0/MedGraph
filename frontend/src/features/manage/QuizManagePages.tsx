import { useMutation, useQuery } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { api, ifMatch, tagged, unwrap, type Tagged } from '../../api/client';
import type { ManageQuiz, QuestionType } from '../../api/types';
import {
  Button, Card, Checkbox, DataTable, Dialog, EmptyState, FormError, Input, PageHeader, Pagination, QueryView, SectionTitle,
  Select, StatusBadge, Textarea,
} from '../../components/ui';
import { toast } from '../../components/ui/toast';
import { usePermissions, useUser } from '../../lib/auth';
import { emptyToNull, formatDateTime, humanize, useListParams, useUnloadWarning } from '../../lib/utils';
import { SearchPicker, searchManagedKnowledge } from '../shared/lookups';
import { changeType, newQuestion, questionProblem, toDrafts, toQuestionInput, type DraftQuestion } from './quizDraft';
import { ReviewHistory, WorkflowButtons, type WorkflowAction } from './shared';

const types: QuestionType[] = ['SingleChoice', 'MultipleChoice', 'TrueFalse', 'Matching', 'FillBlank'];

type Settings = {
  title: string; description: string; topicId: string; pass: string; minutes: string; attempts: string;
  shuffleQuestions: boolean; shuffleOptions: boolean;
};

const settingsOf = (q?: ManageQuiz): Settings => ({
  title: q?.title ?? '', description: q?.description ?? '', topicId: q?.topicId ?? '', pass: String(q?.passScorePercent ?? 70),
  minutes: q?.timeLimitSeconds ? String(q.timeLimitSeconds / 60) : '', attempts: q?.maxAttempts ? String(q.maxAttempts) : '',
  shuffleQuestions: q?.shuffleQuestions ?? false, shuffleOptions: q?.shuffleOptions ?? true,
});

const settingsBody = (s: Settings) => ({
  title: s.title.trim(), description: emptyToNull(s.description), topicId: s.topicId || null,
  passScorePercent: Number(s.pass), timeLimitSeconds: s.minutes.trim() ? Math.round(Number(s.minutes) * 60) : null,
  maxAttempts: s.attempts.trim() ? Number(s.attempts) : null,
  shuffleQuestions: s.shuffleQuestions, shuffleOptions: s.shuffleOptions,
});

/** Topics with their place in the hierarchy. */
function TopicSelect({ value, onChange, disabled }: { value: string; onChange: (id: string) => void; disabled?: boolean }) {
  const topics = useQuery({
    queryKey: ['topics', 'options'],
    queryFn: async () => (await unwrap(api.GET('/api/v1/topics', { params: { query: { pageSize: 100, sort: 'name' } } }))).items,
  });
  return (
    <Select label="Topic (optional)" value={value} disabled={disabled} onChange={(e) => onChange(e.target.value)}>
      <option value="">No topic</option>
      {topics.data?.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
    </Select>
  );
}

function SettingsFields({ value, onChange, disabled }: { value: Settings; onChange: (s: Settings) => void; disabled?: boolean }) {
  const set = (change: Partial<Settings>) => onChange({ ...value, ...change });
  return (
    <div className="grid gap-3 sm:grid-cols-3">
      <Input className="sm:col-span-3" label="Title" required maxLength={200} disabled={disabled} value={value.title} onChange={(e) => set({ title: e.target.value })} />
      <Textarea className="sm:col-span-3" label="Description" maxLength={2000} disabled={disabled} value={value.description} onChange={(e) => set({ description: e.target.value })} />
      <div className="sm:col-span-3"><TopicSelect value={value.topicId} disabled={disabled} onChange={(topicId) => set({ topicId })} /></div>
      <Input label="Pass mark (%)" type="number" min={1} max={100} required disabled={disabled} value={value.pass} onChange={(e) => set({ pass: e.target.value })} />
      <Input label="Time limit (minutes)" type="number" min={1} max={240} disabled={disabled} value={value.minutes} onChange={(e) => set({ minutes: e.target.value })} />
      <Input label="Attempt limit" type="number" min={1} max={100} disabled={disabled} value={value.attempts} onChange={(e) => set({ attempts: e.target.value })} />
      <Checkbox label="Shuffle questions" disabled={disabled} checked={value.shuffleQuestions} onChange={(e) => set({ shuffleQuestions: e.target.checked })} />
      <Checkbox label="Shuffle options" disabled={disabled} checked={value.shuffleOptions} onChange={(e) => set({ shuffleOptions: e.target.checked })} />
    </div>
  );
}

export function QuizManagePage() {
  const params = useListParams();
  const navigate = useNavigate();
  const [creating, setCreating] = useState(false);
  const [settings, setSettings] = useState(() => settingsOf());
  const query = useQuery({
    queryKey: ['manage', 'quizzes', params.page],
    queryFn: () => unwrap(api.GET('/api/v1/quizzes/manage', { params: { query: { page: params.page } } })),
  });
  const create = useMutation({
    meta: { silent: true },
    mutationFn: () => unwrap(api.POST('/api/v1/quizzes', { body: settingsBody(settings) })),
    onSuccess: (quiz) => navigate(`/manage/quizzes/${quiz.id}`),
  });

  return (
    <>
      <PageHeader title="Quiz management" actions={<Button onClick={() => setCreating(true)}>New quiz</Button>} />
      <QueryView query={query}>
        {(page) => page.items.length === 0 ? <EmptyState title="No quizzes yet" /> : (
          <>
            <DataTable caption="Quizzes" rows={page.items} rowKey={(r) => r.id} columns={[
              { header: 'Title', cell: (r) => <Link className="font-medium text-blue hover:underline" to={`/manage/quizzes/${r.id}`}>{r.title}</Link> },
              { header: 'Status', cell: (r) => <StatusBadge status={r.status} /> },
              { header: 'Questions', cell: (r) => r.questionCount },
              { header: 'Updated', cell: (r) => formatDateTime(r.updatedAt) },
            ]} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
      {creating && (
        <Dialog open wide title="New quiz" onClose={() => setCreating(false)}>
          <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); create.mutate(); }}>
            <SettingsFields value={settings} onChange={setSettings} />
            <FormError error={create.error} />
            <Button type="submit" busy={create.isPending} disabled={!settings.title.trim()} className="self-start">Create draft</Button>
          </form>
        </Dialog>
      )}
    </>
  );
}

function QuestionEditor({ question, index, disabled, onChange, onRemove }: {
  question: DraftQuestion; index: number; disabled: boolean; onChange: (q: DraftQuestion) => void; onRemove: () => void;
}) {
  const set = (change: Partial<DraftQuestion>) => onChange({ ...question, ...change });
  const option = (i: number, change: Partial<DraftQuestion['options'][number]>) =>
    set({ options: question.options.map((o, j) => (j === i ? { ...o, ...change } : o)) });
  const single = question.type === 'SingleChoice' || question.type === 'TrueFalse';
  const choice = single || question.type === 'MultipleChoice';
  const problem = questionProblem(question);

  return (
    <Card>
      <SectionTitle action={!disabled && <Button small variant="ghost" onClick={onRemove}><Trash2 className="size-4" />Remove</Button>}>Question {index + 1}</SectionTitle>
      <div className="grid gap-3 sm:grid-cols-[1fr_8rem]">
        <Select label="Type" disabled={disabled} value={question.type} onChange={(e) => onChange(changeType(question, e.target.value as QuestionType))}>
          {types.map((t) => <option key={t} value={t}>{humanize(t)}</option>)}
        </Select>
        <Input label="Points" type="number" min={1} max={100} disabled={disabled} value={question.points} onChange={(e) => set({ points: Number(e.target.value) })} />
        <Textarea className="sm:col-span-2" label="Question" maxLength={2000} disabled={disabled} value={question.prompt} onChange={(e) => set({ prompt: e.target.value })} />
      </div>
      <fieldset className="mt-3 flex flex-col gap-2">
        <legend className="mb-1 text-sm font-medium text-navy">
          {question.type === 'Matching' ? 'Pairs' : question.type === 'FillBlank' ? 'Accepted answers' : 'Options (mark the correct ones)'}
        </legend>
        {question.options.map((o, i) => (
          <div key={o.key} className="flex items-end gap-2">
            {choice && (
              <input type={single ? 'radio' : 'checkbox'} name={`correct-${question.key}`} className="mb-3 size-5 accent-navy" disabled={disabled}
                aria-label={`Option ${i + 1} is correct`} checked={o.isCorrect}
                onChange={(e) => single
                  ? set({ options: question.options.map((x, j) => ({ ...x, isCorrect: j === i })) })
                  : option(i, { isCorrect: e.target.checked })} />
            )}
            <Input className="flex-1" label={`Option ${i + 1}`} hideLabel placeholder={question.type === 'Matching' ? 'Item' : 'Answer text'} maxLength={500}
              disabled={disabled} value={o.text} onChange={(e) => option(i, { text: e.target.value })} />
            {question.type === 'Matching' && (
              <Input className="flex-1" label={`Match for ${i + 1}`} hideLabel placeholder="Match" maxLength={500} disabled={disabled}
                value={o.matchText} onChange={(e) => option(i, { matchText: e.target.value })} />
            )}
            {!disabled && question.type !== 'TrueFalse' && (
              <Button variant="ghost" aria-label={`Remove option ${i + 1}`} onClick={() => set({ options: question.options.filter((_, j) => j !== i) })}><Trash2 className="size-4" /></Button>
            )}
          </div>
        ))}
        {!disabled && question.type !== 'TrueFalse' && question.options.length < 10 && (
          <Button small variant="secondary" className="self-start"
            onClick={() => set({ options: [...question.options, { key: crypto.randomUUID(), text: '', matchText: '', isCorrect: question.type === 'FillBlank' || question.type === 'Matching' }] })}>
            <Plus className="size-4" />Add
          </Button>
        )}
      </fieldset>
      <Textarea className="mt-3" label="Explanation shown after submission" maxLength={4000} disabled={disabled} value={question.explanation} onChange={(e) => set({ explanation: e.target.value })} />
      <div className="mt-3">
        {question.knowledgeItemId ? (
          <p className="text-sm">Assesses: <strong>{question.knowledgeName}</strong>{' '}
            {!disabled && <button type="button" className="text-blue underline" onClick={() => set({ knowledgeItemId: null, knowledgeName: null })}>Unlink</button>}</p>
        ) : !disabled && (
          <SearchPicker label="Concept this question assesses (optional)" queryKey="concept" search={searchManagedKnowledge}
            onPick={(p) => set({ knowledgeItemId: p.id, knowledgeName: p.label })} />
        )}
      </div>
      {!disabled && problem && <p className="mt-2 text-sm text-warning">{problem}</p>}
    </Card>
  );
}

export function QuizEditorPage() {
  const { id = '' } = useParams();
  const query = useQuery({
    queryKey: ['manage', 'quiz', id],
    queryFn: () => tagged(api.GET('/api/v1/quizzes/{id}/manage', { params: { path: { id } } })),
  });
  return <QueryView query={query}>{(data) => <QuizEditor key={data.etag} quiz={data} />}</QueryView>;
}

function QuizEditor({ quiz }: { quiz: Tagged<ManageQuiz> }) {
  const q = quiz.data;
  const user = useUser()!;
  const permissions = usePermissions();
  const owns = permissions.isAdmin || q.createdBy === user.id;
  const editable = q.status === 'Draft' && owns;
  const [settings, setSettings] = useState(() => settingsOf(q));
  const [questions, setQuestions] = useState(() => toDrafts(q.questions));
  const [dirty, setDirty] = useState<{ settings: boolean; questions: boolean }>({ settings: false, questions: false });
  useUnloadWarning(dirty.settings || dirty.questions);

  const editQuestions = (next: DraftQuestion[]) => { setQuestions(next); setDirty((d) => ({ ...d, questions: true })); };
  const path = { params: { path: { id: q.id } } };

  const save = useMutation({
    meta: { silent: true },
    mutationFn: async () => {
      let etag = quiz.etag;
      if (dirty.settings) {
        etag = (await tagged(api.PUT('/api/v1/quizzes/{id}', { ...path, headers: ifMatch(etag), body: settingsBody(settings) }))).etag;
      }
      if (dirty.questions) {
        await unwrap(api.PUT('/api/v1/quizzes/{id}/questions', { ...path, headers: ifMatch(etag), body: { questions: questions.map(toQuestionInput) } }));
      }
    },
    onSuccess: () => toast.success('Quiz saved.'),
  });
  const act = useMutation({
    mutationFn: ({ action, comment }: { action: string; comment: string | null }) => {
      const headers = ifMatch(quiz.etag);
      switch (action) {
        case 'submit': return unwrap(api.POST('/api/v1/quizzes/{id}/submit', { ...path, headers }));
        case 'withdraw': return unwrap(api.POST('/api/v1/quizzes/{id}/withdraw', { ...path, headers }));
        case 'request-changes': return unwrap(api.POST('/api/v1/quizzes/{id}/request-changes', { ...path, headers, body: { comment } }));
        case 'unpublish': return unwrap(api.POST('/api/v1/quizzes/{id}/unpublish', { ...path, headers }));
        case 'archive': return unwrap(api.POST('/api/v1/quizzes/{id}/archive', { ...path, headers }));
        default: return unwrap(api.POST('/api/v1/quizzes/{id}/publish', { ...path, headers, body: { comment } }));
      }
    },
  });

  const actions: WorkflowAction[] = [];
  if (q.status === 'Draft' && owns) actions.push({ id: 'submit', label: 'Submit for review', variant: 'primary' });
  if (q.status === 'Submitted' && owns) actions.push({ id: 'withdraw', label: 'Withdraw' });
  if (q.status === 'Submitted' && q.canReview) {
    actions.push({ id: 'publish', label: 'Approve and publish', comment: 'optional', variant: 'primary' }, { id: 'request-changes', label: 'Request changes', comment: 'required' });
  }
  if (q.status === 'Published' && owns) actions.push({ id: 'unpublish', label: 'Unpublish to edit' });
  if (q.status !== 'Archived' && owns) actions.push({ id: 'archive', label: 'Archive', variant: 'danger' });
  const invalid = questions.some((x) => questionProblem(x));
  const unsaved = dirty.settings || dirty.questions;

  return (
    <>
      <PageHeader title={q.title} breadcrumbs={[{ label: 'Quizzes', to: '/manage/quizzes' }, { label: q.title }]} description={<StatusBadge status={q.status} />} />
      <div className="mb-4"><WorkflowButtons actions={actions} busy={act.isPending} disabledReason={unsaved ? 'Save your changes first.' : undefined}
        onAct={(action, comment) => act.mutate({ action, comment })} /></div>
      <div className="flex flex-col gap-4">
        <Card>
          <SectionTitle>Settings</SectionTitle>
          <SettingsFields value={settings} disabled={!editable} onChange={(s) => { setSettings(s); setDirty((d) => ({ ...d, settings: true })); }} />
        </Card>
        {questions.map((question, i) => (
          <QuestionEditor key={question.key} question={question} index={i} disabled={!editable}
            onChange={(next) => editQuestions(questions.map((x, j) => (j === i ? next : x)))}
            onRemove={() => editQuestions(questions.filter((_, j) => j !== i))} />
        ))}
        {questions.length === 0 && <EmptyState title="No questions yet" />}
        {editable && (
          <>
            <Button variant="secondary" className="self-start" onClick={() => editQuestions([...questions, newQuestion()])}><Plus className="size-4" />Add question</Button>
            <FormError error={save.error} />
            <div className="sticky bottom-0 flex items-center gap-3 border-t border-line bg-canvas py-3">
              <Button busy={save.isPending} disabled={!unsaved || (dirty.questions && invalid) || !settings.title.trim()} onClick={() => save.mutate()}>Save quiz</Button>
              {unsaved && <span className="text-sm text-warning">Unsaved changes</span>}
            </div>
          </>
        )}
        <Card><SectionTitle>Review history</SectionTitle><ReviewHistory reviews={q.reviews} /></Card>
      </div>
    </>
  );
}
