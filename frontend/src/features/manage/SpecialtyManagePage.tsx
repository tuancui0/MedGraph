import { useMutation, useQuery } from '@tanstack/react-query';
import { ArrowDown, ArrowUp, Pencil, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { api, ifMatch, tagged, unwrap } from '../../api/client';
import { Button, Card, ConfirmDialog, Dialog, FormError, Input, PageHeader, QueryView, SectionTitle, Textarea } from '../../components/ui';
import { usePermissions } from '../../lib/auth';
import { cx, emptyToNull } from '../../lib/utils';
import { SearchPicker, searchManagedKnowledge } from '../shared/lookups';

type Level = 'specialty' | 'subject' | 'chapter' | 'topic';
type Node = { id: string; name: string; description: string | null };
const plural: Record<Level, string> = { specialty: 'Specialties', subject: 'Subjects', chapter: 'Chapters', topic: 'Topics' };

/** One call per level, so that every request stays type-checked against the contract. */
const levels = {
  specialty: {
    list: async () => (await unwrap(api.GET('/api/v1/specialties', { params: { query: { pageSize: 100 } } }))).items,
    etag: async (id: string) => (await tagged(api.GET('/api/v1/specialties/{idOrSlug}', { params: { path: { idOrSlug: id } } }))).etag,
    create: (_: string, name: string, description: string | null) => unwrap(api.POST('/api/v1/specialties', { body: { name, description, slug: null, colorToken: null, icon: null } })),
    update: (_: string, id: string, etag: string, name: string, description: string | null) => unwrap(api.PUT('/api/v1/specialties/{id}', { params: { path: { id } }, headers: ifMatch(etag), body: { name, description, slug: null, colorToken: null, icon: null } })),
    archive: (id: string) => unwrap(api.DELETE('/api/v1/specialties/{id}', { params: { path: { id } } })),
    order: (_: string, orderedIds: string[]) => unwrap(api.PUT('/api/v1/specialties/order', { body: { parentId: null, orderedIds } })),
  },
  subject: {
    list: async (parentId: string) => (await unwrap(api.GET('/api/v1/subjects', { params: { query: { parentId, pageSize: 100 } } }))).items,
    etag: async (id: string) => (await tagged(api.GET('/api/v1/subjects/{id}', { params: { path: { id } } }))).etag,
    create: (specialtyId: string, name: string, description: string | null) => unwrap(api.POST('/api/v1/subjects', { body: { specialtyId, name, description, slug: null } })),
    update: (specialtyId: string, id: string, etag: string, name: string, description: string | null) => unwrap(api.PUT('/api/v1/subjects/{id}', { params: { path: { id } }, headers: ifMatch(etag), body: { specialtyId, name, description, slug: null } })),
    archive: (id: string) => unwrap(api.DELETE('/api/v1/subjects/{id}', { params: { path: { id } } })),
    order: (parentId: string, orderedIds: string[]) => unwrap(api.PUT('/api/v1/subjects/order', { body: { parentId, orderedIds } })),
  },
  chapter: {
    list: async (parentId: string) => (await unwrap(api.GET('/api/v1/chapters', { params: { query: { parentId, pageSize: 100 } } }))).items,
    etag: async (id: string) => (await tagged(api.GET('/api/v1/chapters/{id}', { params: { path: { id } } }))).etag,
    create: (subjectId: string, name: string, description: string | null) => unwrap(api.POST('/api/v1/chapters', { body: { subjectId, name, description, slug: null } })),
    update: (subjectId: string, id: string, etag: string, name: string, description: string | null) => unwrap(api.PUT('/api/v1/chapters/{id}', { params: { path: { id } }, headers: ifMatch(etag), body: { subjectId, name, description, slug: null } })),
    archive: (id: string) => unwrap(api.DELETE('/api/v1/chapters/{id}', { params: { path: { id } } })),
    order: (parentId: string, orderedIds: string[]) => unwrap(api.PUT('/api/v1/chapters/order', { body: { parentId, orderedIds } })),
  },
  topic: {
    list: async (parentId: string) => (await unwrap(api.GET('/api/v1/topics', { params: { query: { parentId, pageSize: 100 } } }))).items,
    etag: async (id: string) => (await tagged(api.GET('/api/v1/topics/{id}', { params: { path: { id } } }))).etag,
    create: (chapterId: string, name: string, description: string | null) => unwrap(api.POST('/api/v1/topics', { body: { chapterId, name, description, slug: null } })),
    update: (chapterId: string, id: string, etag: string, name: string, description: string | null) => unwrap(api.PUT('/api/v1/topics/{id}', { params: { path: { id } }, headers: ifMatch(etag), body: { chapterId, name, description, slug: null } })),
    archive: (id: string) => unwrap(api.DELETE('/api/v1/topics/{id}', { params: { path: { id } } })),
    order: (parentId: string, orderedIds: string[]) => unwrap(api.PUT('/api/v1/topics/order', { body: { parentId, orderedIds } })),
  },
};

function NodeDialog({ level, parentId, node, onClose }: { level: Level; parentId: string; node: Node | null; onClose: () => void }) {
  const [name, setName] = useState(node?.name ?? '');
  const [description, setDescription] = useState(node?.description ?? '');
  const save = useMutation({
    meta: { silent: true },
    mutationFn: async () => {
      const actions = levels[level];
      if (!node) return actions.create(parentId, name.trim(), emptyToNull(description));
      return actions.update(parentId, node.id, await actions.etag(node.id), name.trim(), emptyToNull(description));
    },
    onSuccess: onClose,
  });
  return (
    <Dialog open title={`${node ? 'Edit' : 'New'} ${level}`} onClose={onClose}>
      <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
        <Input label="Name" required maxLength={150} value={name} onChange={(e) => setName(e.target.value)} />
        <Textarea label="Description" maxLength={2000} value={description} onChange={(e) => setDescription(e.target.value)} />
        <FormError error={save.error} />
        <Button type="submit" busy={save.isPending} disabled={!name.trim()}>Save</Button>
      </form>
    </Dialog>
  );
}

function Column({ level, parentId, selected, onSelect, editable }: {
  level: Level; parentId: string; selected?: string; onSelect: (id: string) => void; editable: boolean;
}) {
  const [editing, setEditing] = useState<Node | 'new' | null>(null);
  const [removing, setRemoving] = useState<Node | null>(null);
  const query = useQuery({ queryKey: ['structure', level, parentId], queryFn: (): Promise<Node[]> => levels[level].list(parentId) });
  const reorder = useMutation({ mutationFn: (ids: string[]) => levels[level].order(parentId, ids) });
  const archive = useMutation({
    mutationFn: (id: string) => levels[level].archive(id),
    onSuccess: () => setRemoving(null),
    onError: () => setRemoving(null),
  });

  return (
    <Card>
      <SectionTitle action={editable && <Button small variant="secondary" onClick={() => setEditing('new')}><Plus className="size-4" />Add</Button>}>{plural[level]}</SectionTitle>
      <QueryView query={query} rows={2}>
        {(nodes) => nodes.length === 0 ? <p className="text-sm text-muted">None yet.</p> : (
          <ul className="flex flex-col gap-1">
            {nodes.map((node, i) => {
              const move = (by: number) => {
                const ids = nodes.map((n) => n.id);
                [ids[i], ids[i + by]] = [ids[i + by], ids[i]];
                reorder.mutate(ids);
              };
              return (
                <li key={node.id} className={cx('flex items-center gap-1 rounded-lg', selected === node.id && 'bg-blue/10')}>
                  <button type="button" aria-pressed={selected === node.id} onClick={() => onSelect(node.id)}
                    className="min-h-10 flex-1 px-2 text-left text-sm font-medium">{node.name}</button>
                  {editable && (
                    <span className="flex text-muted">
                      <button type="button" className="p-1.5 disabled:opacity-30" aria-label={`Move ${node.name} up`} disabled={i === 0 || reorder.isPending} onClick={() => move(-1)}><ArrowUp className="size-4" /></button>
                      <button type="button" className="p-1.5 disabled:opacity-30" aria-label={`Move ${node.name} down`} disabled={i === nodes.length - 1 || reorder.isPending} onClick={() => move(1)}><ArrowDown className="size-4" /></button>
                      <button type="button" className="p-1.5" aria-label={`Edit ${node.name}`} onClick={() => setEditing(node)}><Pencil className="size-4" /></button>
                      <button type="button" className="p-1.5 hover:text-danger" aria-label={`Archive ${node.name}`} onClick={() => setRemoving(node)}><Trash2 className="size-4" /></button>
                    </span>
                  )}
                </li>
              );
            })}
          </ul>
        )}
      </QueryView>
      {editing && <NodeDialog level={level} parentId={parentId} node={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
      <ConfirmDialog open={!!removing} title={`Archive ${level}`} confirmLabel="Archive" busy={archive.isPending}
        message={`"${removing?.name}" will be hidden. It must not contain other items.`}
        onClose={() => setRemoving(null)} onConfirm={() => removing && archive.mutate(removing.id)} />
    </Card>
  );
}

function TopicLessons({ topicId }: { topicId: string }) {
  const query = useQuery({ queryKey: ['structure', 'lessons', topicId], queryFn: () => tagged(api.GET('/api/v1/topics/{id}', { params: { path: { id: topicId } } })) });
  const save = useMutation({
    mutationFn: ({ ids, etag }: { ids: string[]; etag: string }) =>
      unwrap(api.PUT('/api/v1/topics/{id}/knowledge', { params: { path: { id: topicId } }, headers: ifMatch(etag), body: { knowledgeItemIds: ids } })),
  });
  return (
    <Card>
      <SectionTitle>Lessons in this topic</SectionTitle>
      <QueryView query={query} rows={2}>
        {({ data, etag }) => {
          const entries = data.entries ?? [];
          const ids = entries.map((e) => e.id);
          const move = (i: number, by: number) => {
            const next = [...ids];
            [next[i], next[i + by]] = [next[i + by], next[i]];
            save.mutate({ ids: next, etag });
          };
          return (
            <div className="flex flex-col gap-3">
              <ol className="flex flex-col gap-1">
                {entries.map((entry, i) => (
                  <li key={entry.id} className="flex items-center gap-1 text-sm">
                    <span className="flex-1">{i + 1}. {entry.name}{!entry.isPublished && <span className="text-warning"> (not published)</span>}</span>
                    <button type="button" className="p-1.5 disabled:opacity-30" aria-label={`Move ${entry.name} up`} disabled={i === 0 || save.isPending} onClick={() => move(i, -1)}><ArrowUp className="size-4" /></button>
                    <button type="button" className="p-1.5 disabled:opacity-30" aria-label={`Move ${entry.name} down`} disabled={i === entries.length - 1 || save.isPending} onClick={() => move(i, 1)}><ArrowDown className="size-4" /></button>
                    <button type="button" className="p-1.5 hover:text-danger" aria-label={`Remove ${entry.name}`} disabled={save.isPending} onClick={() => save.mutate({ ids: ids.filter((x) => x !== entry.id), etag })}><Trash2 className="size-4" /></button>
                  </li>
                ))}
              </ol>
              <SearchPicker label="Add a concept" queryKey="concept" search={searchManagedKnowledge}
                onPick={(p) => { if (!ids.includes(p.id)) save.mutate({ ids: [...ids, p.id], etag }); }} />
            </div>
          );
        }}
      </QueryView>
    </Card>
  );
}

export function SpecialtyManagePage() {
  const { isAdmin } = usePermissions();
  const [path, setPath] = useState<string[]>([]);
  const [specialty, subject, chapter, topic] = path;
  return (
    <>
      <PageHeader title="Curriculum structure" description="Specialties, subjects, chapters and topics. Select an item to see what it contains." />
      <div className="grid gap-4 md:grid-cols-2 2xl:grid-cols-4">
        <Column level="specialty" parentId="" selected={specialty} editable={isAdmin} onSelect={(id) => setPath([id])} />
        {specialty && <Column key={specialty} level="subject" parentId={specialty} selected={subject} editable={isAdmin} onSelect={(id) => setPath([specialty, id])} />}
        {subject && <Column key={subject} level="chapter" parentId={subject} selected={chapter} editable onSelect={(id) => setPath([specialty, subject, id])} />}
        {chapter && <Column key={chapter} level="topic" parentId={chapter} selected={topic} editable onSelect={(id) => setPath([specialty, subject, chapter, id])} />}
        {topic && <TopicLessons key={topic} topicId={topic} />}
      </div>
    </>
  );
}
