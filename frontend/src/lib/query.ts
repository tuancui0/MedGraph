import { MutationCache, QueryClient } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import { toast } from '../components/ui/toast';
import { useAuth } from './auth';

export const queryClient: QueryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      refetchOnWindowFocus: false,
      // Retrying cannot fix a request the server refused.
      retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
    },
  },
  mutationCache: new MutationCache({
    onError: (error, _variables, _context, mutation) => {
      // Forms that show their own errors opt out with meta.silent.
      if (mutation.meta?.silent) return;
      toast.error(describeError(error));
    },
    // Writes can change many lists and counts, so refresh whatever is on screen.
    onSuccess: (_data, _variables, _context, mutation) => {
      // Requests that only read, or that update the cache themselves, opt out with meta.keepCache.
      if (!mutation.meta?.keepCache) void queryClient.invalidateQueries();
    },
  }),
});

// Cached data belongs to one account. Drop it when that account signs out, expires or is replaced.
useAuth.subscribe((state, previous) => {
  if (previous.session && state.session?.user.id !== previous.session.user.id) queryClient.clear();
});

export function describeError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 412) return 'Someone else changed this. Reload the page and try again.';
    const details = Object.values(error.fields).flat();
    return details.length ? `${error.message} ${details.join(' ')}` : error.message;
  }
  return 'Could not reach the server. Check your connection and try again.';
}
