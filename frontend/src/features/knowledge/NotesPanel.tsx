import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api, unwrap } from '../../api/client';
import type { Note } from '../../api/types';
import { Button, Card, ConfirmDialog, QueryView, SectionTitle, Textarea } from '../../components/ui';
import { formatDateTime, useUnloadWarning } from '../../lib/utils';

export function NotesPanel({ knowledgeItemId }: { knowledgeItemId: string }) {
  const [draft, setDraft] = useState('');
  const [editing, setEditing] = useState<{ id: string; body: string } | null>(null);
  const [removing, setRemoving] = useState<Note | null>(null);
  useUnloadWarning(!!draft.trim() || !!editing);

  const notes = useQuery({
    queryKey: ['notes', knowledgeItemId],
    queryFn: () => unwrap(api.GET('/api/v1/notes', { params: { query: { knowledgeItemId, pageSize: 100 } } })),
  });
  const create = useMutation({
    mutationFn: (body: string) => unwrap(api.POST('/api/v1/notes', { body: { knowledgeItemId, body } })),
    onSuccess: () => setDraft(''),
  });
  const update = useMutation({
    mutationFn: (note: { id: string; body: string }) =>
      unwrap(api.PUT('/api/v1/notes/{id}', { params: { path: { id: note.id } }, body: { body: note.body } })),
    onSuccess: () => setEditing(null),
  });
  const remove = useMutation({
    mutationFn: (id: string) => unwrap(api.DELETE('/api/v1/notes/{id}', { params: { path: { id } } })),
    onSuccess: () => setRemoving(null),
  });

  return (
    <Card>
      <SectionTitle>My notes</SectionTitle>
      <form className="flex flex-col gap-2" onSubmit={(e) => { e.preventDefault(); if (draft.trim()) create.mutate(draft.trim()); }}>
        <Textarea label="New note" hideLabel placeholder="Write a private note" maxLength={10000} value={draft} onChange={(e) => setDraft(e.target.value)} />
        <Button type="submit" small busy={create.isPending} disabled={!draft.trim()}>Save note</Button>
      </form>
      <div className="mt-3">
        <QueryView query={notes} rows={1}>
          {(page) => (
            <ul className="flex flex-col gap-3">
              {page.items.map((note) => (
                <li key={note.id} className="rounded-lg border border-line p-3">
                  {editing?.id === note.id ? (
                    <div className="flex flex-col gap-2">
                      <Textarea label="Edit note" hideLabel maxLength={10000} value={editing.body}
                        onChange={(e) => setEditing({ id: note.id, body: e.target.value })} />
                      <div className="flex gap-2">
                        <Button small busy={update.isPending} disabled={!editing.body.trim()} onClick={() => update.mutate(editing)}>Save</Button>
                        <Button small variant="secondary" onClick={() => setEditing(null)}>Cancel</Button>
                      </div>
                    </div>
                  ) : (
                    <>
                      <p className="text-sm break-words whitespace-pre-wrap">{note.body}</p>
                      <div className="mt-2 flex items-center justify-between gap-2">
                        <span className="text-sm text-muted">{formatDateTime(note.updatedAt)}</span>
                        <span className="flex">
                          <Button small variant="ghost" onClick={() => setEditing({ id: note.id, body: note.body })}>Edit</Button>
                          <Button small variant="ghost" onClick={() => setRemoving(note)}>Delete</Button>
                        </span>
                      </div>
                    </>
                  )}
                </li>
              ))}
            </ul>
          )}
        </QueryView>
      </div>
      <ConfirmDialog open={!!removing} title="Delete note" message="This note will be removed." confirmLabel="Delete"
        busy={remove.isPending} onClose={() => setRemoving(null)} onConfirm={() => removing && remove.mutate(removing.id)} />
    </Card>
  );
}
