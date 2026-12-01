import { useQuery } from '@tanstack/react-query';
import { useId, useState } from 'react';
import { api, unwrap } from '../../api/client';
import { Input } from '../../components/ui';
import { useDebounced } from '../../lib/utils';

export const useKnowledgeTypes = () =>
  useQuery({ queryKey: ['knowledge-types'], staleTime: 5 * 60_000, queryFn: () => unwrap(api.GET('/api/v1/knowledge-types')) });

export const useRelationTypes = () =>
  useQuery({ queryKey: ['relation-types'], staleTime: 5 * 60_000, queryFn: () => unwrap(api.GET('/api/v1/graph/relation-types')) });

export const useSpecialtyOptions = () =>
  useQuery({
    queryKey: ['specialties', 'options'],
    staleTime: 60_000,
    queryFn: async () => (await unwrap(api.GET('/api/v1/specialties', { params: { query: { pageSize: 100 } } }))).items,
  });

export type Picked = { id: string; label: string };

/** Type-ahead over a server search: results are plain buttons, so it works with keyboard and touch. */
export function SearchPicker({ label, queryKey, search, onPick, placeholder, error }: {
  label: string;
  queryKey: string;
  search: (term: string) => Promise<(Picked & { detail?: string })[]>;
  onPick: (item: Picked) => void;
  placeholder?: string;
  error?: string;
}) {
  const [term, setTerm] = useState('');
  const q = useDebounced(term.trim());
  const listId = useId();
  const results = useQuery({ queryKey: ['picker', queryKey, q], enabled: q.length >= 2, queryFn: () => search(q) });

  return (
    <div>
      <Input label={label} type="search" value={term} error={error} placeholder={placeholder ?? 'Type at least 2 characters'}
        aria-controls={listId} autoComplete="off" onChange={(e) => setTerm(e.target.value)} />
      <div id={listId} aria-live="polite">
        {q.length >= 2 && (
          <ul className="mt-1 max-h-56 overflow-y-auto rounded-lg border border-line bg-white">
            {results.isPending && <li className="px-3 py-2 text-sm text-muted">Searching…</li>}
            {results.isError && <li className="px-3 py-2 text-sm text-danger">Search failed. Try again.</li>}
            {results.data?.length === 0 && <li className="px-3 py-2 text-sm text-muted">No matches.</li>}
            {results.data?.map((item) => (
              <li key={item.id}>
                <button type="button" className="flex w-full flex-col items-start px-3 py-2 text-left text-sm hover:bg-canvas"
                  onClick={() => { onPick(item); setTerm(''); }}>
                  <span className="font-medium text-navy">{item.label}</span>
                  {item.detail && <span className="text-muted">{item.detail}</span>}
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}

/** Concepts an author can link to, including unpublished ones. */
export const searchManagedKnowledge = async (term: string) =>
  (await unwrap(api.GET('/api/v1/knowledge/manage', { params: { query: { q: term, pageSize: 10 } } }))).items
    .filter((row) => !row.archivedAt)
    .map((row) => ({ id: row.id, label: row.name, detail: `${row.typeCode}${row.isPublished ? '' : ' · not published'}` }));

export const searchReferences = async (term: string) =>
  (await unwrap(api.GET('/api/v1/references', { params: { query: { q: term, pageSize: 10 } } }))).items
    .map((r) => ({ id: r.id, label: r.title, detail: [r.publisher, r.publicationYear, r.doi].filter(Boolean).join(' · ') }));
