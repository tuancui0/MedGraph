import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { AdminUser } from '../../api/types';
import {
  Badge, Button, Card, Checkbox, ConfirmDialog, DataTable, Dialog, EmptyState, Input, PageHeader, Pagination, QueryView,
  SectionTitle, Select,
} from '../../components/ui';
import { toast } from '../../components/ui/toast';
import { useUser } from '../../lib/auth';
import { formatDateTime, humanize, useDebounced, useListParams } from '../../lib/utils';
import { useUnreviewedAccess } from '../knowledge/unreviewedAccess';

const groups: Record<string, { title: string; to?: string }> = {
  users: { title: 'Users', to: '/admin/users' },
  roles: { title: 'Roles', to: '/admin/users' },
  lessons: { title: 'Lesson versions', to: '/manage/knowledge' },
  relationships: { title: 'Relationships', to: '/manage/relations' },
  quizzes: { title: 'Quizzes', to: '/manage/quizzes' },
};

export function AdminDashboardPage() {
  const query = useQuery({ queryKey: ['admin', 'dashboard'], queryFn: () => unwrap(api.GET('/api/v1/admin/dashboard')) });
  return (
    <>
      <PageHeader title="Administration" description="Current counts from the database." />
      <UnreviewedAccessCard />
      <QueryView query={query}>
        {({ metrics }) => (
          <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
            {Object.entries(groups).map(([key, group]) => {
              const rows = metrics.filter((m) => m.group === key);
              return (
                <Card key={key}>
                  <SectionTitle action={group.to && <Link className="text-sm text-blue underline" to={group.to}>Open</Link>}>{group.title}</SectionTitle>
                  {rows.length === 0 ? <p className="text-sm text-muted">None yet.</p> : (
                    <dl className="flex flex-col gap-1.5">
                      {rows.map((m) => (
                        <div key={m.key} className="flex justify-between gap-3">
                          <dt className="text-muted">{humanize(m.key)}</dt>
                          <dd className="font-semibold text-navy">{m.value}</dd>
                        </div>
                      ))}
                    </dl>
                  )}
                </Card>
              );
            })}
          </div>
        )}
      </QueryView>
    </>
  );
}

function UnreviewedAccessCard() {
  const access = useUnreviewedAccess();
  const [confirm, setConfirm] = useState(false);
  const change = useMutation({
    mutationFn: (enabled: boolean) => unwrap(api.PUT('/api/v1/unreviewed/access', { body: { enabled } })),
    onSuccess: (result) => {
      setConfirm(false);
      toast.success(result.enabled ? 'Unreviewed material is now visible.' : 'Unreviewed material is now hidden.');
    },
  });
  return (
    <Card className="mb-4">
      <SectionTitle>Unreviewed material</SectionTitle>
      <QueryView query={access} rows={1}>
        {({ enabled }) => (
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="max-w-2xl text-sm text-muted">
              {enabled
                ? 'Every signed-in user can read lessons that are waiting for medical review, marked as unreviewed.'
                : 'Lessons waiting for medical review are hidden from learners.'}
            </p>
            <Button variant="secondary" busy={change.isPending}
              onClick={() => enabled ? change.mutate(false) : setConfirm(true)}>
              {enabled ? 'Hide unreviewed material' : 'Show to learners'}
            </Button>
          </div>
        )}
      </QueryView>
      <ConfirmDialog open={confirm} title="Show unreviewed lessons?" confirmLabel="Yes, show them"
        message="Nobody has checked these lessons. They may contain medical errors. Each page says so, and nothing is marked as approved or published."
        busy={change.isPending} onClose={() => setConfirm(false)} onConfirm={() => change.mutate(true)} />
    </Card>
  );
}

const roleNames = ['Student', 'Teacher', 'Admin'];

function UserDialog({ user, onClose }: { user: AdminUser; onClose: () => void }) {
  const me = useUser();
  const [roles, setRoles] = useState<string[]>(user.roles);
  const [reviewer, setReviewer] = useState(user.isMedicalReviewer);
  const [confirmStatus, setConfirmStatus] = useState(false);
  const path = { params: { path: { id: user.id } } };
  const canReview = roles.includes('Teacher') || roles.includes('Admin');

  const save = useMutation({
    mutationFn: async () => {
      const changed = [...roles].sort().join() !== [...user.roles].sort().join();
      if (changed) await unwrap(api.PUT('/api/v1/admin/users/{id}/roles', { ...path, body: { roles } }));
      const wanted = reviewer && canReview;
      // Changing roles may already have cleared the permission.
      if (wanted !== user.isMedicalReviewer || changed) {
        await unwrap(api.PUT('/api/v1/admin/users/{id}/reviewer', { ...path, body: { isMedicalReviewer: wanted } }));
      }
    },
    onSuccess: () => { toast.success('User updated. They will need to sign in again.'); onClose(); },
  });
  const status = useMutation({
    mutationFn: () => unwrap(api.PUT('/api/v1/admin/users/{id}/status', { ...path, body: { isActive: !user.isActive } })),
    onSuccess: () => { toast.success(user.isActive ? 'Account deactivated.' : 'Account activated.'); onClose(); },
  });

  return (
    <Dialog open title={user.displayName} onClose={onClose}>
      <p className="text-sm text-muted">{user.email}</p>
      <fieldset className="mt-4">
        <legend className="text-sm font-medium text-navy">Roles</legend>
        {roleNames.map((role) => (
          <Checkbox key={role} label={role} checked={roles.includes(role)}
            onChange={(e) => setRoles(e.target.checked ? [...roles, role] : roles.filter((r) => r !== role))} />
        ))}
      </fieldset>
      <div className="mt-3">
        <Checkbox label="Medical reviewer (may approve medical content)" checked={reviewer && canReview} disabled={!canReview}
          onChange={(e) => setReviewer(e.target.checked)} />
        <p className="text-sm text-muted">Grant this only to people qualified to review medical content.</p>
      </div>
      <div className="mt-5 flex flex-wrap justify-between gap-2">
        <Button variant="danger" disabled={me?.id === user.id} onClick={() => setConfirmStatus(true)}>
          {user.isActive ? 'Deactivate' : 'Activate'}
        </Button>
        <Button busy={save.isPending} disabled={roles.length === 0} onClick={() => save.mutate()}>Save changes</Button>
      </div>
      <ConfirmDialog open={confirmStatus} title={user.isActive ? 'Deactivate account' : 'Activate account'}
        message={user.isActive ? `${user.displayName} will be signed out and cannot sign in.` : `${user.displayName} will be able to sign in again.`}
        confirmLabel={user.isActive ? 'Deactivate' : 'Activate'} busy={status.isPending}
        onClose={() => setConfirmStatus(false)} onConfirm={() => status.mutate()} />
    </Dialog>
  );
}

export function UserManagementPage() {
  const params = useListParams();
  const term = params.get('q') ?? '';
  const q = useDebounced(term.trim());
  const role = params.get('role');
  const [selected, setSelected] = useState<AdminUser | null>(null);
  const query = useQuery({
    queryKey: ['admin', 'users', q, role, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/admin/users', { params: { query: { q: q || undefined, role, page: params.page } } })),
  });

  return (
    <>
      <PageHeader title="Users" description="Manage roles, reviewer permission and account status." />
      <div className="mb-4 grid max-w-2xl gap-3 sm:grid-cols-[2fr_1fr]">
        <Input label="Search by name or email" type="search" value={term} onChange={(e) => params.set({ q: e.target.value || null })} />
        <Select label="Role" value={role ?? ''} onChange={(e) => params.set({ role: e.target.value || null })}>
          <option value="">All roles</option>
          {roleNames.map((r) => <option key={r}>{r}</option>)}
        </Select>
      </div>
      <QueryView query={query}>
        {(page) => page.items.length === 0 ? <EmptyState title="No users match" /> : (
          <>
            <DataTable caption="Users" rows={page.items} rowKey={(u) => u.id} columns={[
              { header: 'Name', cell: (u) => <><p className="font-medium">{u.displayName}</p><p className="break-all text-muted">{u.email}</p></> },
              { header: 'Roles', cell: (u) => <span className="flex flex-wrap gap-1">{u.roles.map((r) => <Badge key={r}>{r}</Badge>)}{u.isMedicalReviewer && <Badge tone="success">Reviewer</Badge>}</span> },
              { header: 'Status', cell: (u) => <Badge tone={u.isActive ? 'success' : 'danger'}>{u.isActive ? 'Active' : 'Inactive'}</Badge> },
              { header: 'Last sign-in', cell: (u) => formatDateTime(u.lastLoginAt) },
              { header: 'Actions', cell: (u) => <Button small variant="secondary" onClick={() => setSelected(u)}>Manage</Button> },
            ]} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
      {selected && <UserDialog key={selected.id} user={selected} onClose={() => setSelected(null)} />}
    </>
  );
}

export function AuditLogPage() {
  const params = useListParams();
  const action = params.get('action') ?? '';
  const entityType = params.get('entityType');
  const debounced = useDebounced(action.trim());
  const query = useQuery({
    queryKey: ['admin', 'audit', debounced, entityType, params.page],
    queryFn: () => unwrap(api.GET('/api/v1/admin/audit-logs', {
      params: { query: { action: debounced || undefined, entityType, page: params.page, pageSize: 30 } },
    })),
  });

  return (
    <>
      <PageHeader title="Audit log" description="Privileged actions, newest first. Entries cannot be edited." />
      <div className="mb-4 grid max-w-2xl gap-3 sm:grid-cols-2">
        <Input label="Action contains" type="search" value={action} onChange={(e) => params.set({ action: e.target.value || null })} />
        <Select label="Record type" value={entityType ?? ''} onChange={(e) => params.set({ entityType: e.target.value || null })}>
          <option value="">All records</option>
          {['user', 'knowledge', 'reference', 'relation', 'quiz', 'specialty', 'subject', 'chapter', 'topic'].map((t) => <option key={t} value={t}>{humanize(t)}</option>)}
        </Select>
      </div>
      <QueryView query={query}>
        {(page) => page.items.length === 0 ? <EmptyState title="No matching entries" /> : (
          <>
            <DataTable caption="Audit entries" rows={page.items} rowKey={(e) => e.id} columns={[
              { header: 'When', cell: (e) => formatDateTime(e.occurredAt) },
              { header: 'Who', cell: (e) => e.actorName ?? 'System' },
              { header: 'Action', cell: (e) => <code className="break-all">{e.action}</code> },
              { header: 'Record', cell: (e) => <span className="break-all">{e.entityType} {e.entityId?.slice(-8)}</span> },
              { header: 'Details', cell: (e) => e.summary === '{}' ? '—' : <code className="line-clamp-3 break-all text-muted">{e.summary}</code> },
            ]} />
            <Pagination page={page.page} totalPages={page.totalPages} total={page.totalCount} onPage={params.setPage} />
          </>
        )}
      </QueryView>
    </>
  );
}
