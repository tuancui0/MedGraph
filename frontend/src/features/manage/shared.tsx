import { Trash2 } from 'lucide-react';
import { useState } from 'react';
import type { CitationInput } from '../../api/types';
import { Button, Dialog, Input, Textarea } from '../../components/ui';
import { formatDateTime, humanize } from '../../lib/utils';
import { SearchPicker, searchReferences } from '../shared/lookups';

export type DraftCitation = CitationInput & { title: string };

/** Choose sources and say where in each one the supporting passage is. */
export function CitationEditor({ value, onChange, disabled }: {
  value: DraftCitation[]; onChange: (next: DraftCitation[]) => void; disabled?: boolean;
}) {
  const patch = (index: number, change: Partial<DraftCitation>) =>
    onChange(value.map((c, i) => (i === index ? { ...c, ...change } : c)));
  return (
    <div className="flex flex-col gap-3">
      {value.length === 0 && <p className="text-sm text-muted">No references yet. At least one is required before approval.</p>}
      {value.map((citation, i) => (
        <div key={`${citation.referenceId}-${i}`} className="rounded-lg border border-line p-3">
          <div className="flex items-start justify-between gap-2">
            <p className="text-sm font-medium break-words">{citation.title}</p>
            {!disabled && (
              <button type="button" aria-label={`Remove ${citation.title}`} className="p-1 text-muted hover:text-danger"
                onClick={() => onChange(value.filter((_, j) => j !== i))}><Trash2 className="size-4" /></button>
            )}
          </div>
          <div className="mt-2 grid gap-2 sm:grid-cols-2">
            <Input label="Location (chapter, pages)" disabled={disabled} maxLength={200} value={citation.locator ?? ''}
              onChange={(e) => patch(i, { locator: e.target.value || null })} />
            <Input label="Note" disabled={disabled} maxLength={1000} value={citation.note ?? ''}
              onChange={(e) => patch(i, { note: e.target.value || null })} />
          </div>
        </div>
      ))}
      {!disabled && (
        <SearchPicker label="Add a reference" queryKey="reference" search={searchReferences}
          onPick={(item) => onChange([...value, { referenceId: item.id, title: item.label, locator: null, note: null }])} />
      )}
    </div>
  );
}

export function ReviewHistory({ reviews }: { reviews: { decision: string; comment: string | null; reviewerName: string; at: string }[] }) {
  if (reviews.length === 0) return <p className="text-sm text-muted">No review activity yet.</p>;
  return (
    <ol className="flex flex-col gap-2 text-sm">
      {reviews.map((r, i) => (
        <li key={i} className="border-l-2 border-line pl-3">
          <p><span className="font-medium">{humanize(r.decision)}</span> by {r.reviewerName}</p>
          <p className="text-muted">{formatDateTime(r.at)}</p>
          {r.comment && <p className="whitespace-pre-wrap">{r.comment}</p>}
        </li>
      ))}
    </ol>
  );
}

export type WorkflowAction = {
  id: string;
  label: string;
  /** Asks for a comment first; required ones cannot be sent empty. */
  comment?: 'required' | 'optional';
  variant?: 'primary' | 'secondary' | 'danger';
};

export function WorkflowButtons({ actions, busy, onAct, disabledReason }: {
  actions: WorkflowAction[]; busy: boolean; onAct: (id: string, comment: string | null) => void; disabledReason?: string;
}) {
  const [asking, setAsking] = useState<WorkflowAction | null>(null);
  const [comment, setComment] = useState('');
  if (actions.length === 0) return null;
  return (
    <div>
      <div className="flex flex-wrap gap-2">
        {actions.map((action) => (
          <Button key={action.id} variant={action.variant ?? 'secondary'} busy={busy} disabled={!!disabledReason}
            onClick={() => {
              if (!action.comment) return onAct(action.id, null);
              setComment('');
              setAsking(action);
            }}>{action.label}</Button>
        ))}
      </div>
      {disabledReason && <p className="mt-1 text-sm text-warning">{disabledReason}</p>}
      <Dialog open={!!asking} title={asking?.label ?? ''} onClose={() => setAsking(null)}>
        <Textarea label={asking?.comment === 'required' ? 'Explain your decision to the author' : 'Comment (optional)'}
          maxLength={2000} value={comment} onChange={(e) => setComment(e.target.value)} />
        <div className="mt-4 flex justify-end gap-2">
          <Button variant="secondary" onClick={() => setAsking(null)}>Cancel</Button>
          <Button disabled={asking?.comment === 'required' && !comment.trim()}
            onClick={() => { onAct(asking!.id, comment.trim() || null); setAsking(null); }}>{asking?.label}</Button>
        </div>
      </Dialog>
    </div>
  );
}

/** Which workflow actions to offer. The server decides what is actually permitted. */
export function reviewActions(status: string, who: { owns: boolean; canReview: boolean; canPublish: boolean }): WorkflowAction[] {
  const actions: WorkflowAction[] = [];
  if (status === 'Draft' && who.owns) actions.push({ id: 'submit', label: 'Submit for review', variant: 'primary' });
  if (status === 'Submitted' && who.owns) actions.push({ id: 'withdraw', label: 'Withdraw' });
  if (status === 'Submitted' && who.canReview) actions.push({ id: 'claim', label: 'Start review', variant: 'primary' });
  if (status === 'UnderReview' && who.canReview) {
    actions.push(
      { id: 'approve', label: 'Approve', comment: 'optional', variant: 'primary' },
      { id: 'request-changes', label: 'Request changes', comment: 'required' },
      { id: 'reject', label: 'Reject', comment: 'required', variant: 'danger' },
    );
  }
  if (status === 'Approved' && who.canPublish) actions.push({ id: 'publish', label: 'Publish', variant: 'primary' });
  if (status === 'Approved' && who.canReview) actions.push({ id: 'reopen', label: 'Reopen', comment: 'optional' });
  return actions;
}
