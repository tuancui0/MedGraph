import { zodResolver } from '@hookform/resolvers/zod';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { api, ifMatch, tagged, unwrap, type Tagged } from '../../api/client';
import type { Reference } from '../../api/types';
import {
  Badge, Button, ConfirmDialog, DataTable, Dialog, EmptyState, FormError, Input, PageHeader, Pagination, QueryView,
  Select, Textarea,
} from '../../components/ui';
import { toast } from '../../components/ui/toast';
import { usePermissions } from '../../lib/auth';
import { humanize, useDebounced, useListParams } from '../../lib/utils';
import { applyServerErrors } from '../auth/schemas';
import { referenceSchema, toReferenceBody, toReferenceForm, type ReferenceForm } from './referenceSchema';

const types = ['Book', 'JournalArticle', 'Guideline', 'Website', 'Other'] as const;

function ReferenceDialog({ existing, onClose }: { existing: Tagged<Reference> | null; onClose: () => void }) {
  const { register, handleSubmit, formState, setError } = useForm<ReferenceForm>({
    resolver: zodResolver(referenceSchema),
    defaultValues: toReferenceForm(existing?.data),
  });
  const save = useMutation({
    meta: { silent: true },
    mutationFn: (form: ReferenceForm) => {
      const body = toReferenceBody(form);
      return unwrap(existing
        ? api.PUT('/api/v1/references/{id}', { params: { path: { id: existing.data.id } }, headers: ifMatch(existing.etag), body })
        : api.POST('/api/v1/references', { body }));
    },
    onSuccess: () => { toast.success('Reference saved.'); onClose(); },
    onError: (e) => applyServerErrors(e, setError, ['title', 'doi', 'isbn', 'url', 'publicationYear', 'licenseUrl']),
  });
  const e = formState.errors;

  return (
    <Dialog open wide title={existing ? 'Edit reference' : 'New reference'} onClose={onClose}>
      <form noValidate className="grid gap-3 sm:grid-cols-2" onSubmit={handleSubmit((v) => save.mutate(v))}>
        <p className="text-sm text-muted sm:col-span-2">Copy details from the source itself. Leave unknown fields empty; never guess identifiers or dates.</p>
        <Select label="Type" {...register('type')}>{types.map((t) => <option key={t} value={t}>{humanize(t)}</option>)}</Select>
        <Input label="Publication year" inputMode="numeric" error={e.publicationYear?.message} {...register('publicationYear')} />
        <Input className="sm:col-span-2" label="Title" error={e.title?.message} {...register('title')} />
        <Textarea className="sm:col-span-2" label="Authors, one per line" error={e.authors?.message} {...register('authors')} />
        <Input label="Journal or book" {...register('containerTitle')} />
        <Input label="Publisher" error={e.publisher?.message} {...register('publisher')} />
        <Input label="Edition" {...register('edition')} />
        <Input label="Volume" {...register('volume')} />
        <Input label="Issue" {...register('issue')} />
        <Input label="Pages" {...register('pages')} />
        <Input label="DOI" error={e.doi?.message} {...register('doi')} />
        <Input label="ISBN" error={e.isbn?.message} {...register('isbn')} />
        <Input className="sm:col-span-2" label="Web address" type="url" error={e.url?.message} {...register('url')} />
        <Input label="Accessed on" type="date" {...register('accessedOn')} />
        <Select label="Use by AI features" {...register('aiUse')}>
          <option value="Unknown">Unknown</option><option value="Permitted">Permitted by licence</option><option value="Prohibited">Prohibited</option>
        </Select>
        <Input label="Licence" {...register('licenseName')} />
        <Input label="Licence address" type="url" error={e.licenseUrl?.message} {...register('licenseUrl')} />
        <Textarea className="sm:col-span-2" label="Usage notes" {...register('usageNotes')} />
        <div className="sm:col-span-2"><FormError error={save.error} /></div>
        <Button type="submit" busy={save.isPending} className="justify-self-start">Save reference</Button>
      </form>
    </Dialog>
  );
}

export function ReferenceManagePage() {
  const params = useListParams();
  const term = params.get('q') ?? '';
  const q = useDebounced(term.trim());
  const permissions = usePermissions();
  const [editing, setEditing] = useState<Tagged<Reference> | 'new' | null>(null);
  const [removing, setRemoving] = useState<Reference | null>(null);
  const query = useQuery({
    queryKey: ['references', q, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/references', { params: { query: { q: q || undefined, page: params.page } } })),
  });
  const load = (id: string) => tagged(api.GET('/api/v1/references/{id}', { params: { path: { id } } }));

  const edit = useMutation({ meta: { keepCache: true }, mutationFn: load, onSuccess: setEditing });
  const verify = useMutation({
    mutationFn: async (id: string) => {
      const current = await load(id);
      return unwrap(api.POST('/api/v1/references/{id}/verify', { params: { path: { id } }, headers: ifMatch(current.etag) }));
    },
    onSuccess: () => toast.success('Marked as verified.'),
  });
  const remove = useMutation({
    mutationFn: (id: string) => unwrap(api.DELETE('/api/v1/references/{id}', { params: { path: { id } } })),
    onSuccess: () => setRemoving(null),
    onError: () => setRemoving(null),
  });

  return (
    <>
      <PageHeader title="References" description="Sources that support lessons and relationships."
        actions={<Button onClick={() => setEditing('new')}>New reference</Button>} />
      <Input label="Search by title or DOI" type="search" className="mb-4 max-w-md" value={term} onChange={(e) => params.set({ q: e.target.value || null })} />
      <QueryView query={query}>
        {(page) => page.items.length === 0 ? <EmptyState title="No references found" /> : (
          <>
            <DataTable caption="References" rows={page.items} rowKey={(r) => r.id} columns={[
              { header: 'Title', cell: (r) => <><p className="font-medium break-words">{r.title}</p><p className="text-muted">{r.authors.join(', ')}</p></> },
              { header: 'Type', cell: (r) => humanize(r.type) },
              { header: 'Year', cell: (r) => r.publicationYear ?? '—' },
              { header: 'Licence', cell: (r) => r.licenseName ?? 'Not recorded' },
              { header: 'Status', cell: (r) => <Badge tone={r.isVerified ? 'success' : 'neutral'}>{r.isVerified ? 'Verified' : 'Not verified'}</Badge> },
              { header: 'Actions', cell: (r) => (
                <span className="flex flex-wrap gap-1">
                  <Button small variant="secondary" onClick={() => edit.mutate(r.id)}>Edit</Button>
                  {permissions.isReviewer && !r.isVerified && <Button small variant="ghost" onClick={() => verify.mutate(r.id)}>Verify</Button>}
                  {permissions.isAdmin && <Button small variant="ghost" onClick={() => setRemoving(r)}>Remove</Button>}
                </span>
              ) },
            ]} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
      {editing && <ReferenceDialog existing={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
      <ConfirmDialog open={!!removing} title="Remove reference" confirmLabel="Remove" busy={remove.isPending}
        message={`"${removing?.title}" will be removed. Sources that are cited cannot be removed.`}
        onClose={() => setRemoving(null)} onConfirm={() => removing && remove.mutate(removing.id)} />
    </>
  );
}
