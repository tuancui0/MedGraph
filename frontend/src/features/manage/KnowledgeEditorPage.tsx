import { useMutation, useQuery } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { lazy, Suspense, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router';
import { api, ifMatch, tagged, unwrap, type Tagged } from '../../api/client';
import type { ManageKnowledge, VersionDto } from '../../api/types';
import { CitationList } from '../../components/CitationList';
import { RichText } from '../../components/content/richText';
import {
  Badge, Button, ButtonLink, Card, Checkbox, ConfirmDialog, FormError, Input, Loading, PageHeader, QueryView,
  SectionTitle, Select, StatusBadge, Tabs, Textarea,
} from '../../components/ui';
import { toast } from '../../components/ui/toast';
import { usePermissions, useUser } from '../../lib/auth';
import { emptyToNull, formatDateTime, useUnloadWarning } from '../../lib/utils';
import { SearchPicker, searchManagedKnowledge, useKnowledgeTypes, useSpecialtyOptions } from '../shared/lookups';
import { CitationEditor, ReviewHistory, reviewActions, WorkflowButtons, type DraftCitation } from './shared';

const RichTextEditor = lazy(() => import('../../components/content/RichTextEditor'));

type Tab = 'content' | 'references' | 'details' | 'history';

export function KnowledgeEditorPage() {
  const { id = '' } = useParams();
  const item = useQuery({
    queryKey: ['manage', 'item', id],
    queryFn: () => tagged(api.GET('/api/v1/knowledge/{id}/manage', { params: { path: { id } } })),
  });
  return <QueryView query={item}>{(data) => <Editor item={data} />}</QueryView>;
}

function Editor({ item }: { item: Tagged<ManageKnowledge> }) {
  const concept = item.data;
  const [search, setSearch] = useSearchParams();
  const navigate = useNavigate();
  const tab = (search.get('tab') as Tab | null) ?? 'content';
  const versionId = search.get('version') ?? concept.latestVersion.id;
  const permissions = usePermissions();
  const [archiving, setArchiving] = useState(false);

  const versions = useQuery({
    queryKey: ['manage', 'versions', concept.id],
    queryFn: () => unwrap(api.GET('/api/v1/knowledge/{id}/versions', { params: { path: { id: concept.id } } })),
  });
  const version = useQuery({
    queryKey: ['manage', 'version', versionId],
    queryFn: () => tagged(api.GET('/api/v1/knowledge/{id}/versions/{versionId}', { params: { path: { id: concept.id, versionId } } })),
  });
  const setParam = (key: string, value: string) =>
    setSearch((current) => { current.set(key, value); return current; }, { replace: true });

  const createDraft = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/knowledge/{id}/versions', { params: { path: { id: concept.id } } })),
    onSuccess: (draft) => setParam('version', draft.id),
  });
  const archive = useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/v1/knowledge/{id}', { params: { path: { id: concept.id } } })),
    onSuccess: () => { toast.success('Concept archived.'); navigate('/manage/knowledge'); },
  });
  const open = versions.data?.some((v) => ['Draft', 'Submitted', 'UnderReview', 'Approved'].includes(v.status));

  return (
    <>
      <PageHeader title={concept.name}
        breadcrumbs={[{ label: 'Knowledge', to: '/manage/knowledge' }, { label: concept.name }]}
        description={<span className="flex flex-wrap gap-2"><Badge>{concept.type.name}</Badge>
          {concept.archivedAt ? <Badge tone="danger">Archived</Badge> : concept.publishedVersionId ? <Badge tone="success">Live</Badge> : <Badge>Not published</Badge>}</span>}
        actions={<>
          {concept.publishedVersionId && !concept.archivedAt && <ButtonLink variant="secondary" to={`/knowledge/${concept.slug}`}>View lesson</ButtonLink>}
          <ButtonLink variant="secondary" to={`/graph?root=${concept.id}&preview=1`}>Preview graph</ButtonLink>
          {permissions.isAdmin && !concept.archivedAt && <Button variant="danger" onClick={() => setArchiving(true)}>Archive</Button>}
        </>} />

      <div className="mb-4 flex flex-wrap items-end gap-3">
        <Select label="Version" className="min-w-56" value={versionId} onChange={(e) => setParam('version', e.target.value)}>
          {versions.data?.map((v) => <option key={v.id} value={v.id}>Version {v.number} · {v.status} · {v.createdByName}</option>)}
        </Select>
        {versions.data && !open && !concept.archivedAt && <Button variant="secondary" busy={createDraft.isPending} onClick={() => createDraft.mutate()}>Start new version</Button>}
      </div>

      <QueryView query={version}>
        {(data) => <VersionPanel key={`${data.data.id}-${data.etag}`} concept={item} version={data} tab={tab} onTab={(t) => setParam('tab', t)} />}
      </QueryView>

      <ConfirmDialog open={archiving} title="Archive concept" confirmLabel="Archive" busy={archive.isPending}
        message="Students will no longer see this concept or its relationships. History is kept."
        onClose={() => setArchiving(false)} onConfirm={() => archive.mutate()} />
    </>
  );
}

function VersionPanel({ concept, version, tab, onTab }: {
  concept: Tagged<ManageKnowledge>; version: Tagged<VersionDto>; tab: Tab; onTab: (tab: Tab) => void;
}) {
  const v = version.data;
  const user = useUser()!;
  const permissions = usePermissions();
  const owns = permissions.isAdmin || v.createdBy === user.id;
  const editable = v.status === 'Draft' && owns && !concept.data.archivedAt;
  const path = { id: v.knowledgeItemId, versionId: v.id };

  const act = useMutation({
    mutationFn: ({ action, comment }: { action: string; comment: string | null }) => {
      const params = { path, header: undefined };
      const headers = ifMatch(version.etag);
      switch (action) {
        case 'submit': return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/submit', { params, headers }));
        case 'withdraw': return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/withdraw', { params, headers }));
        case 'claim': return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/claim', { params, headers }));
        case 'approve': return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/approve', { params, headers, body: { comment } }));
        case 'request-changes': return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/request-changes', { params, headers, body: { comment } }));
        case 'reject': return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/reject', { params, headers, body: { comment } }));
        case 'reopen': return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/reopen', { params, headers, body: { comment } }));
        default: return unwrap(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/publish', { params, headers, body: { reviewDueAt: null } }));
      }
    },
    onSuccess: (updated) => toast.success(`Version is now: ${updated.status}.`),
  });

  const [dirty, setDirty] = useState(false);
  const actions = concept.data.archivedAt ? [] : reviewActions(v.status, {
    owns,
    canReview: permissions.isReviewer,
    canPublish: permissions.isReviewer || permissions.isAdmin,
  });

  return (
    <>
      <Card className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-2">
          <StatusBadge status={v.status} />
          {v.approvedByName && <span className="text-sm text-muted">Approved by {v.approvedByName} on {formatDateTime(v.approvedAt)}</span>}
        </div>
        <WorkflowButtons actions={actions} busy={act.isPending} disabledReason={dirty ? 'Save your changes first.' : undefined}
          onAct={(action, comment) => act.mutate({ action, comment })} />
      </Card>
      <Tabs<Tab> label="Editor sections" value={tab} onChange={onTab}
        tabs={[{ id: 'content', label: 'Content' }, { id: 'references', label: `References (${v.references.length})` },
          { id: 'details', label: 'Name and specialties' }, { id: 'history', label: 'Review history' }]} />
      {/* Panels stay mounted so that unsaved text survives switching tabs. */}
      <div hidden={tab !== 'content'}><ContentForm version={version} editable={editable} onDirty={setDirty} /></div>
      <div hidden={tab !== 'references'}><ReferencesForm version={version} editable={editable} blocked={dirty} /></div>
      <div hidden={tab !== 'details'}><IdentityForm concept={concept} blocked={dirty} /></div>
      {tab === 'history' && <Card><ReviewHistory reviews={v.reviews} /></Card>}
    </>
  );
}

type Objective = { id: string | null; text: string };
type Concept = { id: string | null; term: string; explanation: string; knowledgeItemId: string | null };

function ContentForm({ version, editable, onDirty }: { version: Tagged<VersionDto>; editable: boolean; onDirty: (dirty: boolean) => void }) {
  const v = version.data;
  const [title, setTitle] = useState(v.title);
  const [summary, setSummary] = useState(v.summary);
  const [changeNote, setChangeNote] = useState(v.changeNote ?? '');
  const [objectives, setObjectives] = useState<Objective[]>(v.content.learningObjectives ?? []);
  const [introduction, setIntroduction] = useState<unknown>(v.content.introduction);
  const [theory, setTheory] = useState<unknown>(v.content.mainTheory);
  const [concepts, setConcepts] = useState<Concept[]>(v.content.keyConcepts ?? []);
  const [dirty, setDirty] = useState(false);
  useUnloadWarning(dirty);

  function changed<T>(set: (value: T) => void) {
    return (value: T) => { set(value); setDirty(true); onDirty(true); };
  }

  const save = useMutation({
    meta: { silent: true },
    mutationFn: () => unwrap(api.PUT('/api/v1/knowledge/{id}/versions/{versionId}', {
      params: { path: { id: v.knowledgeItemId, versionId: v.id } },
      headers: ifMatch(version.etag),
      body: {
        title: title.trim(), summary: emptyToNull(summary), changeNote: emptyToNull(changeNote),
        content: {
          learningObjectives: objectives.filter((o) => o.text.trim()),
          introduction: introduction ?? null,
          mainTheory: theory ?? null,
          keyConcepts: concepts.filter((c) => c.term.trim() || c.explanation.trim()),
        },
      },
    })),
    onSuccess: () => { setDirty(false); onDirty(false); toast.success('Draft saved.'); },
  });

  if (!editable) {
    return (
      <Card className="flex flex-col gap-4">
        <div><h2 className="text-xl font-semibold">{v.title}</h2><p className="text-muted">{v.summary || 'No summary.'}</p></div>
        {!!v.content.learningObjectives?.length && <ul className="list-disc pl-5">{v.content.learningObjectives.map((o) => <li key={o.id}>{o.text}</li>)}</ul>}
        <RichText document={v.content.introduction} />
        <RichText document={v.content.mainTheory} />
        {!!v.content.keyConcepts?.length && <dl>{v.content.keyConcepts.map((c) => <div key={c.id} className="mb-2"><dt className="font-semibold">{c.term}</dt><dd className="text-muted">{c.explanation}</dd></div>)}</dl>}
        <div><SectionTitle>References</SectionTitle><CitationList citations={v.references} /></div>
      </Card>
    );
  }

  return (
    <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
      <Card className="flex flex-col gap-4">
        <Input label="Title" required maxLength={200} value={title} onChange={(e) => changed(setTitle)(e.target.value)} />
        <Textarea label="Summary" maxLength={2000} value={summary} onChange={(e) => changed(setSummary)(e.target.value)} />
        <fieldset className="flex flex-col gap-2">
          <legend className="mb-1 text-sm font-medium text-navy">Learning objectives</legend>
          {objectives.map((o, i) => (
            <div key={o.id ?? `new-${i}`} className="flex items-end gap-2">
              <Input className="flex-1" label={`Objective ${i + 1}`} hideLabel maxLength={500} value={o.text}
                onChange={(e) => changed(setObjectives)(objectives.map((x, j) => (j === i ? { ...x, text: e.target.value } : x)))} />
              <Button variant="ghost" aria-label={`Remove objective ${i + 1}`} onClick={() => changed(setObjectives)(objectives.filter((_, j) => j !== i))}><Trash2 className="size-4" /></Button>
            </div>
          ))}
          <Button small variant="secondary" className="self-start" onClick={() => changed(setObjectives)([...objectives, { id: crypto.randomUUID(), text: '' }])}>
            <Plus className="size-4" />Add objective
          </Button>
        </fieldset>
        <Suspense fallback={<Loading rows={2} />}>
          <RichTextEditor label="Introduction" value={v.content.introduction} onChange={changed(setIntroduction)} />
          <RichTextEditor label="Main theory (required)" value={v.content.mainTheory} onChange={changed(setTheory)} />
        </Suspense>
        <fieldset className="flex flex-col gap-3">
          <legend className="mb-1 text-sm font-medium text-navy">Key concepts</legend>
          {concepts.map((c, i) => {
            const patch = (change: Partial<Concept>) => changed(setConcepts)(concepts.map((x, j) => (j === i ? { ...x, ...change } : x)));
            return (
              <div key={c.id ?? `new-${i}`} className="grid gap-2 rounded-lg border border-line p-3 sm:grid-cols-[1fr_2fr]">
                <Input label="Term" maxLength={200} value={c.term} onChange={(e) => patch({ term: e.target.value })} />
                <Input label="Explanation" maxLength={2000} value={c.explanation} onChange={(e) => patch({ explanation: e.target.value })} />
                <div className="sm:col-span-2">
                  {c.knowledgeItemId
                    ? <p className="text-sm">Linked to a concept. <button type="button" className="text-blue underline" onClick={() => patch({ knowledgeItemId: null })}>Unlink</button></p>
                    : <SearchPicker label="Link to a concept (optional)" queryKey="concept" search={searchManagedKnowledge} onPick={(p) => patch({ knowledgeItemId: p.id })} />}
                  <Button small variant="ghost" onClick={() => changed(setConcepts)(concepts.filter((_, j) => j !== i))}>Remove key concept</Button>
                </div>
              </div>
            );
          })}
          <Button small variant="secondary" className="self-start" onClick={() => changed(setConcepts)([...concepts, { id: crypto.randomUUID(), term: '', explanation: '', knowledgeItemId: null }])}>
            <Plus className="size-4" />Add key concept
          </Button>
        </fieldset>
        <Input label="Change note for reviewers" maxLength={500} value={changeNote} onChange={(e) => changed(setChangeNote)(e.target.value)} />
        <FormError error={save.error} />
        <div className="flex items-center gap-3">
          <Button type="submit" busy={save.isPending} disabled={!title.trim()}>Save draft</Button>
          {dirty && <span className="text-sm text-warning">Unsaved changes</span>}
        </div>
      </Card>
    </form>
  );
}

function ReferencesForm({ version, editable, blocked }: { version: Tagged<VersionDto>; editable: boolean; blocked: boolean }) {
  const v = version.data;
  const [citations, setCitations] = useState<DraftCitation[]>(() =>
    v.references.map((r) => ({ referenceId: r.referenceId, title: r.title, locator: r.locator, note: r.note })));
  const save = useMutation({
    meta: { silent: true },
    mutationFn: () => unwrap(api.PUT('/api/v1/knowledge/{id}/versions/{versionId}/references', {
      params: { path: { id: v.knowledgeItemId, versionId: v.id } },
      headers: ifMatch(version.etag),
      body: { references: citations.map(({ referenceId, locator, note }) => ({ referenceId, locator, note })) },
    })),
    onSuccess: () => toast.success('References saved.'),
  });

  if (!editable) return <Card><CitationList citations={v.references} /></Card>;
  return (
    <Card className="flex flex-col gap-4">
      <CitationEditor value={citations} onChange={setCitations} />
      <FormError error={save.error} />
      <div className="flex flex-wrap gap-2">
        <Button busy={save.isPending} disabled={blocked} onClick={() => save.mutate()}>Save references</Button>
        {blocked && <span className="self-center text-sm text-warning">Save your content changes first.</span>}
        <ButtonLink variant="ghost" to="/manage/references">Create a new source</ButtonLink>
      </div>
    </Card>
  );
}

function IdentityForm({ concept, blocked }: { concept: Tagged<ManageKnowledge>; blocked: boolean }) {
  const c = concept.data;
  const types = useKnowledgeTypes();
  const specialties = useSpecialtyOptions();
  const [name, setName] = useState(c.name);
  const [typeId, setTypeId] = useState(c.type.id);
  const [aliases, setAliases] = useState(c.aliases.join('\n'));
  const [selected, setSelected] = useState(() => c.specialties.map((s) => s.id));
  const [primary, setPrimary] = useState(() => c.specialties.find((s) => s.isPrimary)?.id ?? '');
  const save = useMutation({
    meta: { silent: true },
    mutationFn: () => unwrap(api.PUT('/api/v1/knowledge/{id}', {
      params: { path: { id: c.id } },
      headers: ifMatch(concept.etag),
      body: {
        typeId, name: name.trim(), slug: null,
        aliases: aliases.split('\n').map((a) => a.trim()).filter(Boolean),
        specialtyIds: selected,
        primarySpecialtyId: selected.includes(primary) ? primary : null,
      },
    })),
    onSuccess: () => toast.success('Details saved.'),
  });

  return (
    <Card>
      <form className="flex max-w-xl flex-col gap-4" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
        <p className="text-sm text-muted">After publication, only a medical reviewer or administrator can change these.</p>
        <Input label="Canonical name" required maxLength={200} value={name} onChange={(e) => setName(e.target.value)} />
        <Select label="Type" value={typeId} onChange={(e) => setTypeId(e.target.value)}>
          {types.data?.filter((t) => t.isActive || t.id === c.type.id).map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
        </Select>
        <Textarea label="Aliases, one per line" value={aliases} onChange={(e) => setAliases(e.target.value)} />
        <fieldset>
          <legend className="text-sm font-medium text-navy">Specialties</legend>
          {specialties.data?.length === 0 && <p className="text-sm text-muted">No specialties exist yet.</p>}
          {specialties.data?.map((s) => (
            <Checkbox key={s.id} label={s.name} checked={selected.includes(s.id)}
              onChange={(e) => setSelected(e.target.checked ? [...selected, s.id] : selected.filter((x) => x !== s.id))} />
          ))}
        </fieldset>
        <Select label="Primary specialty" value={selected.includes(primary) ? primary : ''} onChange={(e) => setPrimary(e.target.value)}>
          <option value="">None</option>
          {specialties.data?.filter((s) => selected.includes(s.id)).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
        </Select>
        <FormError error={save.error} />
        {blocked && <p className="text-sm text-warning">Save your content changes first.</p>}
        <Button type="submit" busy={save.isPending} disabled={blocked || !name.trim()} className="self-start">Save details</Button>
      </form>
    </Card>
  );
}
