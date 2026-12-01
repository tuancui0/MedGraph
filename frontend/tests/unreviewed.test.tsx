/** The unreviewed area against a stubbed HTTP API: real components, queries and routing. */
import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AdminDashboardPage } from '../src/features/admin/AdminPages';
import { UnreviewedGraphPage } from '../src/features/graph/UnreviewedGraphPage';
import { UnreviewedLessonPage, UnreviewedListPage } from '../src/features/knowledge/UnreviewedPages';
import { useAuth } from '../src/lib/auth';
import { queryClient } from '../src/lib/query';

let enabled: boolean;
let requests: Request[];

const lesson = {
  id: 'a', title: 'Synthetic lesson', summary: 'Synthetic summary', typeName: 'Concept',
  submittedAt: '2026-01-02T00:00:00Z',
  content: {
    learningObjectives: [], introduction: null, keyConcepts: [],
    mainTheory: { type: 'doc', content: [{ type: 'paragraph', attrs: { blockId: 'p' }, content: [{ type: 'text', text: 'Synthetic theory.' }] }] },
  },
  references: [],
};

const node = (id: string, label: string) => ({
  id, slug: id, label, typeCode: 'Concept', summary: '', degree: 1, specialtyIds: [], isPublished: false,
});
const graph = {
  rootId: null, truncated: false, totalAvailable: 2, nodes: [node('a', 'Node a'), node('b', 'Node b')],
  edges: [{ id: 'e', sourceId: 'a', targetId: 'b', typeCode: 'PART_OF', label: 'part of', directed: true, certainty: 'Established', context: null, status: 'Submitted' }],
};

beforeEach(() => {
  enabled = false;
  requests = [];
  queryClient.clear();
  useAuth.getState().setSession({
    accessToken: 't', expiresAt: '2099-01-01T00:00:00Z',
    user: { id: 'u', email: 'admin@example.test', displayName: 'Admin', roles: ['Admin'], isMedicalReviewer: false },
  });
  vi.stubGlobal('fetch', vi.fn(async (input: Request) => {
    requests.push(input.clone());
    const path = new URL(input.url).pathname;
    if (path === '/api/v1/unreviewed/access' && input.method === 'PUT') enabled = (await input.json()).enabled;
    const body = path === '/api/v1/unreviewed/access' ? { enabled }
      : path === '/api/v1/unreviewed/lessons' ? { items: [lesson], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 }
        : path === '/api/v1/unreviewed/lessons/a' ? lesson
          : path === '/api/v1/unreviewed/graph' ? graph : path === '/api/v1/knowledge-types' ? [] : { metrics: [] };
    return new Response(JSON.stringify(body), { headers: { 'Content-Type': 'application/json' } });
  }));
});

function show(address: string) {
  const router = createMemoryRouter([
    { path: '/unreviewed', element: <UnreviewedListPage /> },
    { path: '/unreviewed/graph', element: <UnreviewedGraphPage /> },
    { path: '/unreviewed/:id', element: <UnreviewedLessonPage /> },
    { path: '/admin', element: <AdminDashboardPage /> },
  ], { initialEntries: [address] });
  render(<QueryClientProvider client={queryClient}><RouterProvider router={router} /></QueryClientProvider>);
  return userEvent.setup();
}

const lessonRequests = () => requests.filter((r) => r.url.includes('/unreviewed/lessons'));

describe('Unreviewed material', () => {
  it('asks for no lessons while it is switched off', async () => {
    show('/unreviewed/a');

    expect(await screen.findByText('Unreviewed material is switched off')).toBeTruthy();
    expect(lessonRequests()).toHaveLength(0);
  });

  it('labels the list and each lesson as unreviewed and offers no study tracking', async () => {
    enabled = true;
    const user = show('/unreviewed');

    await user.click(await screen.findByRole('link', { name: 'Synthetic lesson' }));

    expect(await screen.findByText('Synthetic theory.')).toBeTruthy();
    expect(screen.getByRole('note').textContent).toContain('Not medically reviewed');
    expect(screen.queryByRole('button', { name: /completed|Bookmark/i })).toBeNull();
    expect(requests.every((r) => r.method === 'GET')).toBe(true);
  });

  it('draws a labelled graph of waiting work and links each concept to its lesson', async () => {
    enabled = true;
    const user = show('/unreviewed/graph');

    await user.click(await screen.findByRole('button', { name: 'List' }));
    await user.click(screen.getAllByRole('button', { name: 'Node a' })[0]);

    expect(screen.getByRole('note').textContent).toContain('Not medically reviewed');
    await user.click(screen.getByRole('link', { name: 'Open lesson' }));
    expect(await screen.findByText('Synthetic theory.')).toBeTruthy();
    expect(requests.some((r) => new URL(r.url).pathname.startsWith('/api/v1/graph'))).toBe(false);
  });

  it('is switched on by an administrator only after confirming', async () => {
    const user = show('/admin');

    await user.click(await screen.findByRole('button', { name: 'Show to learners' }));
    expect(requests.some((r) => r.method === 'PUT')).toBe(false);
    await user.click(screen.getByRole('button', { name: 'Yes, show them' }));

    expect(await screen.findByRole('button', { name: 'Hide unreviewed material' })).toBeTruthy();
  });
});
