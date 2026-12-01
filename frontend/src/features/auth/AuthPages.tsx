import { zodResolver } from '@hookform/resolvers/zod';
import { useMutation } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { Link, useLocation } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Button, Card, FormError, Input } from '../../components/ui';
import { useAuth } from '../../lib/auth';
import { useDocumentTitle } from '../../lib/utils';
import { applyServerErrors, loginSchema, registerSchema, type LoginValues, type RegisterValues } from './schemas';

export function LoginPage() {
  useDocumentTitle('Sign in');
  const location = useLocation();
  const { register, handleSubmit, formState } = useForm<LoginValues>({ resolver: zodResolver(loginSchema) });
  const signIn = useMutation({
    meta: { silent: true },
    mutationFn: (body: LoginValues) => unwrap(api.POST('/api/v1/auth/login', { body })),
    onSuccess: (session) => useAuth.getState().setSession(session),
  });

  return (
    <Card>
      <h1 className="text-2xl font-bold">Sign in</h1>
      <form noValidate className="mt-5 flex flex-col gap-4" onSubmit={handleSubmit((v) => signIn.mutate(v))}>
        <Input label="Email" type="email" autoComplete="username" error={formState.errors.email?.message} {...register('email')} />
        <Input label="Password" type="password" autoComplete="current-password" error={formState.errors.password?.message} {...register('password')} />
        <FormError error={signIn.error} />
        <Button type="submit" busy={signIn.isPending}>Sign in</Button>
      </form>
      <p className="mt-4 text-sm">
        New here? <Link className="text-blue underline" to="/register" state={location.state}>Create an account</Link>
      </p>
    </Card>
  );
}

export function RegisterPage() {
  useDocumentTitle('Create an account');
  const location = useLocation();
  const { register, handleSubmit, formState, setError } = useForm<RegisterValues>({ resolver: zodResolver(registerSchema) });
  const create = useMutation({
    meta: { silent: true },
    mutationFn: ({ email, password, displayName }: RegisterValues) =>
      unwrap(api.POST('/api/v1/auth/register', { body: { email, password, displayName } })),
    onSuccess: (session) => useAuth.getState().setSession(session),
    onError: (error) => applyServerErrors(error, setError, ['email', 'password', 'displayName']),
  });
  const errors = formState.errors;

  return (
    <Card>
      <h1 className="text-2xl font-bold">Create a student account</h1>
      <form noValidate className="mt-5 flex flex-col gap-4" onSubmit={handleSubmit((v) => create.mutate(v))}>
        <Input label="Name" autoComplete="name" error={errors.displayName?.message} {...register('displayName')} />
        <Input label="Email" type="email" autoComplete="email" error={errors.email?.message} {...register('email')} />
        <Input label="Password" type="password" autoComplete="new-password" hint="At least 10 characters, with upper case, lower case and a digit."
          error={errors.password?.message} {...register('password')} />
        <Input label="Repeat password" type="password" autoComplete="new-password" error={errors.confirm?.message} {...register('confirm')} />
        <FormError error={create.error} />
        <Button type="submit" busy={create.isPending}>Create account</Button>
      </form>
      <p className="mt-4 text-sm">
        Already registered? <Link className="text-blue underline" to="/login" state={location.state}>Sign in</Link>
      </p>
    </Card>
  );
}
