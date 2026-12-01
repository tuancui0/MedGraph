import { zodResolver } from '@hookform/resolvers/zod';
import { useMutation } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { api, unwrap } from '../../api/client';
import { Badge, Button, Card, FormError, Input, PageHeader, SectionTitle } from '../../components/ui';
import { toast } from '../../components/ui/toast';
import { useAuth, useUser } from '../../lib/auth';
import { displayName, passwordChangeSchema, type PasswordChangeValues } from '../auth/schemas';

const profileSchema = z.object({ displayName });

export function ProfilePage() {
  const user = useUser()!;
  const profile = useForm({ resolver: zodResolver(profileSchema), defaultValues: { displayName: user.displayName } });
  const password = useForm<PasswordChangeValues>({
    resolver: zodResolver(passwordChangeSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirm: '' },
  });

  const saveProfile = useMutation({
    meta: { silent: true },
    mutationFn: (body: { displayName: string }) => unwrap(api.PUT('/api/v1/users/me', { body })),
    onSuccess: (updated) => {
      useAuth.getState().setUser(updated);
      toast.success('Profile saved.');
    },
  });
  const changePassword = useMutation({
    meta: { silent: true },
    mutationFn: ({ currentPassword, newPassword }: PasswordChangeValues) =>
      unwrap(api.POST('/api/v1/users/me/password', { body: { currentPassword, newPassword } })),
    onSuccess: (session) => {
      useAuth.getState().setSession(session);
      password.reset();
      toast.success('Password changed. Other devices were signed out.');
    },
  });

  return (
    <>
      <PageHeader title="Your profile" />
      <div className="grid max-w-4xl gap-5 lg:grid-cols-2">
        <Card>
          <SectionTitle>Account</SectionTitle>
          <p className="text-sm text-muted">{user.email}</p>
          <div className="mt-2 flex flex-wrap gap-2">
            {user.roles.map((role) => <Badge key={role}>{role}</Badge>)}
            {user.isMedicalReviewer && <Badge tone="success">Medical reviewer</Badge>}
          </div>
          <form noValidate className="mt-4 flex flex-col gap-4" onSubmit={profile.handleSubmit((v) => saveProfile.mutate(v))}>
            <Input label="Name" error={profile.formState.errors.displayName?.message} {...profile.register('displayName')} />
            <FormError error={saveProfile.error} />
            <Button type="submit" busy={saveProfile.isPending}>Save</Button>
          </form>
        </Card>
        <Card>
          <SectionTitle>Change password</SectionTitle>
          <form noValidate className="flex flex-col gap-4" onSubmit={password.handleSubmit((v) => changePassword.mutate(v))}>
            <Input label="Current password" type="password" autoComplete="current-password"
              error={password.formState.errors.currentPassword?.message} {...password.register('currentPassword')} />
            <Input label="New password" type="password" autoComplete="new-password"
              error={password.formState.errors.newPassword?.message} {...password.register('newPassword')} />
            <Input label="Repeat new password" type="password" autoComplete="new-password"
              error={password.formState.errors.confirm?.message} {...password.register('confirm')} />
            <FormError error={changePassword.error} />
            <Button type="submit" busy={changePassword.isPending}>Change password</Button>
          </form>
        </Card>
      </div>
    </>
  );
}
