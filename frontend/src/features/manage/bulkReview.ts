/**
 * Publishes several items one after another through the ordinary review endpoints, so the server applies every rule
 * to each of them: independence, citations, published ends and the review history.
 */
import { api, ifMatch, tagged, type Tagged } from '../../api/client';
import { describeError } from '../../lib/query';

export type ReviewStep = 'claim' | 'approve' | 'publish';

export type ReviewItem = {
  key: string;
  label: string;
  status: string;
  /** The version the reviewer was shown. A later change makes the first step fail. */
  etag: string;
  run: (step: ReviewStep, etag: string) => Promise<Tagged<unknown>>;
};

export type ReviewOutcome = { published: number; failed: { key: string; label: string; message: string }[] };

export function lessonItem(id: string, versionId: string, label: string, status: string, etag: string): ReviewItem {
  const path = { path: { id, versionId } };
  return {
    key: versionId, label, status, etag,
    run: (step, tag) => {
      const options = { params: path, headers: ifMatch(tag) };
      if (step === 'claim') return tagged(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/claim', options));
      if (step === 'approve') return tagged(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/approve', { ...options, body: { comment: null } }));
      return tagged(api.POST('/api/v1/knowledge/{id}/versions/{versionId}/publish', { ...options, body: { reviewDueAt: null } }));
    },
  };
}

export function relationItem(id: string, label: string, status: string, etag: string): ReviewItem {
  return {
    key: id, label, status, etag,
    run: (step, tag) => {
      const options = { params: { path: { id } }, headers: ifMatch(tag) };
      if (step === 'claim') return tagged(api.POST('/api/v1/graph/relations/{id}/claim', options));
      if (step === 'approve') return tagged(api.POST('/api/v1/graph/relations/{id}/approve', { ...options, body: { comment: null } }));
      return tagged(api.POST('/api/v1/graph/relations/{id}/publish', options));
    },
  };
}

export async function publishAll(items: ReviewItem[], onProgress: (done: number) => void): Promise<ReviewOutcome> {
  const outcome: ReviewOutcome = { published: 0, failed: [] };
  for (const [index, item] of items.entries()) {
    onProgress(index);
    let etag = item.etag;
    let approved = false;
    try {
      const steps: ReviewStep[] = item.status === 'UnderReview' ? ['approve', 'publish'] : ['claim', 'approve', 'publish'];
      for (const step of steps) {
        etag = (await item.run(step, etag)).etag;
        approved ||= step === 'approve';
      }
      outcome.published++;
    } catch (error) {
      const message = describeError(error);
      outcome.failed.push({
        key: item.key, label: item.label,
        // An approved item has left the queue, so say where to find it.
        message: approved ? `${message} It is approved but not published; publish it from its own page.` : message,
      });
    }
  }
  return outcome;
}
