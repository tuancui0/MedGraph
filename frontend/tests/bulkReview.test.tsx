/** Bulk review against a stubbed HTTP API: real page, queries and routing. */
import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { BulkReviewPage } from '../src/features/manage/BulkReviewPage';
import { useAuth } from '../src/lib/auth';
import { queryClient } from '../src/lib/query';

let posts: string[];
/** The step that fails for the second lesson, if any. */
let failing: string | null;

const json = (body: unknown, status = 200, etag?: string) => new Response(JSON.stringify(body), {
  status, headers: { 'Content-Type': 'application/json', ...(etag && { ETag: etag }) },
});
const page = (items: unknown[]) => ({ items, page: 1, pageSize: 50, totalCount: items.length, totalPages: 1 });

const version = (id: string) => ({
  id, status: 'Submitted', summary: `Summary ${id}`, changeNote: null, references: [],
  content: { learningObjectives: [], introduction: null, mainTheory: { type: 'doc', content: [] }, keyConcepts: [] },
});
const end = (id: string) => ({ id, slug: id, label: `Node ${id}`, typeCode: 'Concept' });
const relation = (id: string, target: string) => ({
  id, source: end('p'), target: end(target), typeLabel: 'part of', status: 'Submitted', certainty: 'Established', context: null,
});

beforeEach(() => {
  posts = [];
  failing = null;
  queryClient.clear();
  useAuth.getState().setSession({
    accessToken: 't', expiresAt: '2099-01-01T00:00:00Z',
    user: { id: 'u', email: 'reviewer@example.test', displayName: 'Reviewer', roles: ['Teacher'], isMedicalReviewer: true },
  });
  vi.stubGlobal('fetch', vi.fn(async (input: Request) => {
    const url = new URL(input.url);
    const path = url.pathname.replace('/api/v1/', '');
    if (input.method === 'POST') {
      const [, id, , versionId, step] = path.split('/');
      posts.push(`${versionId} ${step} ${input.headers.get('If-Match')}`);
      if (failing === step && id === 'b') return json({ title: 'Changed meanwhile.', code: 'conflict' }, 409);
      return json({}, 200, `"${versionId}-${step}"`);
    }
    if (path === 'reviews/queue') {
      return json(page(['a', 'b'].map((id) => ({ knowledgeItemId: id, versionId: `v${id}`, versionNumber: 1, title: `Lesson ${id}`, status: 'Submitted', submittedAt: null }))));
    }
    const detail = path.match(/^knowledge\/\w+\/versions\/(\w+)$/);
    if (detail) return json(version(detail[1]), 200, `"${detail[1]}-shown"`);
    if (path === 'graph/relations') {
      return json(page(url.searchParams.get('status') === 'Submitted' ? [relation('r1', 'q'), relation('r2', 'hidden')] : []));
    }
    if (path.startsWith('graph/relations/')) {
      const id = path.split('/')[2];
      return json({ relation: relation(id, id === 'r1' ? 'q' : 'hidden'), references: [], reviews: [], canReview: true, evidenceNote: null, replaces: null }, 200, '"1"');
    }
    return path === 'knowledge/hidden' ? json({ title: 'Missing', code: 'not_found' }, 404) : json({});
  }));
});

function show(address: string) {
  const router = createMemoryRouter([{ path: '/review/bulk', element: <BulkReviewPage /> }], { initialEntries: [address] });
  render(<QueryClientProvider client={queryClient}><RouterProvider router={router} /></QueryClientProvider>);
  return userEvent.setup();
}

async function publishEverything(user: ReturnType<typeof userEvent.setup>) {
  await screen.findByText('Summary vb');
  await user.click(screen.getByLabelText('Select all 2 on this page'));
  await user.click(screen.getByRole('button', { name: 'Approve and publish 2' }));
  await user.click(screen.getByLabelText(/I have read every selected item/));
  await user.click(screen.getByRole('button', { name: 'Publish 2' }));
}

describe('Bulk review', () => {
  it('publishes nothing until the reviewer selects and attests', async () => {
    const user = show('/review/bulk');
    await screen.findByText('Summary vb');

    expect(screen.getByRole('button', { name: 'Approve and publish 0' })).toHaveProperty('disabled', true);
    await user.click(screen.getByLabelText('Select Lesson a'));
    await user.click(screen.getByRole('button', { name: 'Approve and publish 1' }));

    expect(screen.getByRole('button', { name: 'Publish 1' })).toHaveProperty('disabled', true);
    expect(posts).toEqual([]);
  });

  it('runs every step for each item, starting from the version that was shown', async () => {
    const user = show('/review/bulk');

    await publishEverything(user);

    expect(await screen.findByText('2 published.')).toBeTruthy();
    expect(posts).toEqual([
      'va claim "va-shown"', 'va approve "va-claim"', 'va publish "va-approve"',
      'vb claim "vb-shown"', 'vb approve "vb-claim"', 'vb publish "vb-approve"',
    ]);
  });

  it('carries on past a failure and says where an approved item ended up', async () => {
    failing = 'publish';
    const user = show('/review/bulk');

    await publishEverything(user);

    expect(await screen.findByText('1 published, 1 not published.')).toBeTruthy();
    expect(screen.getByText(/Lesson b: Changed meanwhile\. It is approved but not published/)).toBeTruthy();
  });

  it('does not offer a relationship whose concepts are not both published', async () => {
    show('/review/bulk?tab=relations');

    await screen.findByText('Publish both concepts first.');
    await waitFor(() => expect(screen.getByLabelText('Select all 1 on this page')).toHaveProperty('disabled', false));
    expect(screen.getByLabelText('Select Node p — part of — Node hidden')).toHaveProperty('disabled', true);
  });
});
