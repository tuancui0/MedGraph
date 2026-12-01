import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';

/** Whether an administrator currently lets signed-in users read unreviewed lessons. */
export function useUnreviewedAccess() {
  return useQuery({
    queryKey: ['unreviewed', 'access'],
    queryFn: () => unwrap(api.GET('/api/v1/unreviewed/access')),
  });
}

// Nothing is kept once a page closes, so switching access off takes effect on the next visit.
export const fresh = { staleTime: 0, gcTime: 0 };
