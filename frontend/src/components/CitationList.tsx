import type { Citation } from '../api/types';
import { formatDate } from '../lib/utils';
import { Badge } from './ui';

export function CitationList({ citations }: { citations: Citation[] }) {
  if (citations.length === 0) return <p className="text-sm text-muted">No references recorded.</p>;
  return (
    <ol className="flex list-decimal flex-col gap-3 pl-5 text-sm">
      {citations.map((c, i) => (
        <li key={`${c.referenceId}-${c.locator ?? i}`} className="break-words">
          {c.authors.length > 0 && <>{c.authors.join(', ')}. </>}
          <cite className="font-medium not-italic">{c.title}</cite>.{' '}
          {[c.containerTitle, c.edition, c.publisher, c.publicationYear].filter(Boolean).join(', ')}
          {c.locator && <> — {c.locator}</>}
          <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-muted">
            {c.doi && <a className="text-blue underline" href={`https://doi.org/${c.doi}`} target="_blank" rel="noreferrer">DOI {c.doi}</a>}
            {c.isbn && <span>ISBN {c.isbn}</span>}
            {c.url && <a className="text-blue underline" href={c.url} target="_blank" rel="noreferrer">Open source</a>}
            {c.accessedOn && <span>Accessed {formatDate(c.accessedOn)}</span>}
            {c.licenseName && <span>Licence: {c.licenseName}</span>}
            <Badge tone={c.isVerified ? 'success' : 'neutral'}>{c.isVerified ? 'Verified' : 'Not verified'}</Badge>
          </div>
          {c.note && <p className="mt-1 text-muted">{c.note}</p>}
        </li>
      ))}
    </ol>
  );
}
