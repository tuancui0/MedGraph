import { useEffect, type ReactNode } from 'react';
import { Navigate, Outlet, useLocation, useRouteError } from 'react-router';
import { refreshSession } from '../api/client';
import { Button, ButtonLink, ErrorState, Loading } from '../components/ui';
import { useAuth, usePermissions, type Permissions } from '../lib/auth';
import { useDocumentTitle } from '../lib/utils';

/** Restores the session from the refresh cookie once, when the application starts. */
export function useSessionRestore() {
  const status = useAuth((s) => s.status);
  useEffect(() => {
    if (status === 'loading') refreshSession().catch(() => useAuth.getState().setUnavailable());
  }, [status]);
  return status;
}

export function RootGate({ children }: { children: ReactNode }) {
  const status = useSessionRestore();
  const location = useLocation();

  if (status === 'loading') return <div className="mx-auto max-w-xl p-8"><Loading label="Restoring your session" /></div>;
  if (status === 'unavailable') {
    return (
      <div className="mx-auto max-w-xl p-8">
        <ErrorState error={new TypeError('offline')} onRetry={() => useAuth.setState({ status: 'loading' })} />
      </div>
    );
  }
  if (status === 'signedOut') {
    return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  }
  return <>{children}</>;
}

export function RequireRole({ need }: { need: keyof Permissions }) {
  const permissions = usePermissions();
  return permissions[need] ? <Outlet /> : <NoAccessPage />;
}

function NoAccessPage() {
  useDocumentTitle('No access');
  return (
    <div className="py-10 text-center">
      <h1 className="text-2xl font-bold">You do not have access to this page</h1>
      <p className="mt-2 text-muted">Ask an administrator if you need this permission.</p>
      <ButtonLink to="/" className="mt-4">Go to your dashboard</ButtonLink>
    </div>
  );
}

export function NotFoundPage() {
  useDocumentTitle('Page not found');
  return (
    <div className="py-10 text-center">
      <h1 className="text-2xl font-bold">Page not found</h1>
      <p className="mt-2 text-muted">The address may be wrong, or the content was moved.</p>
      <ButtonLink to="/" className="mt-4">Go to your dashboard</ButtonLink>
    </div>
  );
}

/** Shown when a page fails to load or render. */
export function RouteError() {
  const error = useRouteError();
  console.error(error);
  return (
    <div role="alert" className="mx-auto max-w-xl p-8 text-center">
      <h1 className="text-2xl font-bold">This page could not be shown</h1>
      <p className="mt-2 text-muted">Reload to try again. If it keeps happening, the application may have been updated.</p>
      <Button className="mt-4" onClick={() => window.location.reload()}>Reload</Button>
    </div>
  );
}
