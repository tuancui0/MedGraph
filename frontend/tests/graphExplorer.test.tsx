/**
 * The explorer against a stubbed HTTP API: real components, queries and routing; only the network and the
 * drawing surface are replaced.
 */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { GraphRenderer, GraphRendererEvents } from '../src/features/graph/adapters/GraphRenderer';
import { GraphExplorerPage } from '../src/features/graph/GraphExplorerPage';
import { RendererContext } from '../src/features/graph/rendererContext';
import { useAuth } from '../src/lib/auth';
import { edge, node, types } from './graphFixtures';

const relationTypes = [
  { id: 'r1', code: 'CAUSES', label: 'causes', inverseLabel: 'caused by', description: null, isSymmetric: false, canonicalTypeId: null, colorToken: 'red', isActive: true, version: 1 },
  { id: 'r2', code: 'TREATS', label: 'treats', inverseLabel: 'treated by', description: null, isSymmetric: false, canonicalTypeId: null, colorToken: 'green', isActive: true, version: 1 },
];

type Reply = { status?: number; body: unknown };
let routes: (url: URL) => Reply;
let requests: URL[];

function fakeRenderer() {
  const events: Partial<GraphRendererEvents> = {};
  const renderer: GraphRenderer = {
    mount: vi.fn(), setData: vi.fn(), highlight: vi.fn(), zoomIn: vi.fn(), zoomOut: vi.fn(), fit: vi.fn(), focus: vi.fn(),
    relayout: vi.fn(), resize: vi.fn(), destroy: vi.fn(),
    on: (event, handler) => { events[event] = handler; return () => undefined; },
  };
  return { renderer, events };
}

function show(address: string, canvas = fakeRenderer()) {
  const router = createMemoryRouter([
    { path: '/graph', element: <GraphExplorerPage /> },
    { path: '/knowledge/:slug', element: <p>Lesson page</p> },
  ], { initialEntries: [address] });
  const factory = () => Promise.resolve(canvas.renderer);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <RendererContext.Provider value={factory}><RouterProvider router={router} /></RendererContext.Provider>
    </QueryClientProvider>,
  );
  return { ...canvas, router, user: userEvent.setup() };
}

const graphCalls = () => requests.filter((u) => u.pathname === '/api/v1/graph');
const lastDrawn = (renderer: GraphRenderer) => vi.mocked(renderer.setData).mock.lastCall?.[0];

beforeEach(() => {
  requests = [];
  useAuth.getState().setSession({
    accessToken: 't', expiresAt: '2099-01-01T00:00:00Z',
    user: { id: 'u', email: 'student@example.test', displayName: 'Student', roles: ['Student'], isMedicalReviewer: false },
  });
  const base = { rootId: 'a', nodes: [node('a'), node('b')], edges: [edge('ab', 'a', 'b')], truncated: false, totalAvailable: null };
  routes = (url) => {
    switch (url.pathname) {
      case '/api/v1/knowledge-types': return { body: types };
      case '/api/v1/graph/relation-types': return { body: relationTypes };
      case '/api/v1/specialties': return { body: { items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 } };
      case '/api/v1/graph': return { body: base };
      case '/api/v1/graph/search': return { body: [node('a')] };
      case '/api/v1/graph/nodes/a': return { body: { node: node('a'), related: [], relatedTruncated: false, references: [] } };
      case '/api/v1/graph/nodes/a/neighbors':
        return { body: { rootId: 'a', nodes: [node('a'), node('c')], edges: [edge('ac', 'a', 'c')], truncated: false, totalAvailable: 1 } };
      default: return { status: 404, body: { title: 'Missing', code: 'not_found' } };
    }
  };
  vi.stubGlobal('fetch', vi.fn(async (input: Request) => {
    const url = new URL(input.url);
    requests.push(url);
    const { status = 200, body } = routes(url);
    return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
  }));
});

describe('Knowledge Graph Explorer', () => {
  it('asks where to start and draws nothing until told', async () => {
    show('/graph');

    expect(await screen.findByText('Choose where to start')).toBeTruthy();
    expect(graphCalls()).toHaveLength(0);
  });

  it('draws exactly what the API returns and starts from a search result', async () => {
    const { renderer, router, user } = show('/graph');

    await user.type(screen.getByLabelText('Search concepts'), 'Node');
    await user.click(await screen.findByRole('button', { name: /Node a/ }));

    await waitFor(() => expect(lastDrawn(renderer)?.nodes.map((n) => n.id)).toEqual(['a', 'b']));
    expect(graphCalls()[0].searchParams.get('rootId')).toBe('a');
    expect(router.state.location.search).toContain('root=a');
  });

  it('shows a selected node and links to its lesson', async () => {
    const { events, renderer, router, user } = show('/graph?root=a');
    await waitFor(() => expect(renderer.setData).toHaveBeenCalled());

    events.select!('a');

    const panel = screen.getByRole('complementary', { name: 'Concept details' });
    expect(await within(panel).findByText('Summary a')).toBeTruthy();
    await waitFor(() => expect(renderer.highlight).toHaveBeenLastCalledWith({ selectedId: 'a', path: null }));
    await user.click(within(panel).getByRole('link', { name: /Open lesson/ }));
    expect(router.state.location.pathname).toBe('/knowledge/slug-a');
  });

  it('expands neighbours, excluding those already shown, then resets', async () => {
    const { events, renderer, user } = show('/graph?root=a');
    await waitFor(() => expect(renderer.setData).toHaveBeenCalled());

    events.expand!('a');

    await waitFor(() => expect(lastDrawn(renderer)?.nodes.map((n) => n.id)).toEqual(['a', 'b', 'c']));
    const call = requests.find((u) => u.pathname.endsWith('/neighbors'))!;
    expect(call.searchParams.getAll('exclude')).toEqual(['b']);

    await user.click(screen.getByRole('button', { name: 'Reset graph' }));
    await waitFor(() => expect(lastDrawn(renderer)?.nodes.map((n) => n.id)).toEqual(['a', 'b']));
  });

  it('keeps expanding past pages that hold only concepts already shown', async () => {
    const previous = routes;
    routes = (url) => {
      if (url.pathname !== '/api/v1/graph/nodes/a/neighbors') return previous(url);
      const first = url.searchParams.get('offset') === '0';
      return { body: { rootId: 'a', nodes: first ? [node('a'), node('b')] : [node('a'), node('z')],
        edges: [], truncated: first, totalAvailable: 80 } };
    };
    const { events, renderer } = show('/graph?root=a');
    await waitFor(() => expect(renderer.setData).toHaveBeenCalled());

    events.expand!('a');

    await waitFor(() => expect(lastDrawn(renderer)?.nodes.map((n) => n.id)).toEqual(['a', 'b', 'z']));
    expect(requests.filter((u) => u.pathname.endsWith('/neighbors')).map((u) => u.searchParams.get('offset'))).toEqual(['0', '50']);
  });

  it('filters on the server and changes depth', async () => {
    const { user } = show('/graph?root=a');

    await user.click(await screen.findByLabelText('treats'));
    await waitFor(() => expect(graphCalls().at(-1)!.searchParams.getAll('relationTypes')).toEqual(['CAUSES']));
    await user.click(within(screen.getByRole('group', { name: 'Depth' })).getByRole('button', { name: '3' }));
    await waitFor(() => expect(graphCalls().at(-1)!.searchParams.get('depth')).toBe('3'));

    await user.click(screen.getByLabelText('causes'));
    expect(await screen.findByText('Every type is filtered out')).toBeTruthy();
  });

  it('offers the same graph as a list', async () => {
    const { user } = show('/graph?root=a');
    await screen.findByText(/2 concepts · 1 relationships/);

    await user.click(screen.getByRole('button', { name: 'list' }));

    const graph = screen.getByRole('region', { name: 'Graph' });
    expect(within(graph).getAllByRole('button', { name: 'Node b' }).length).toBeGreaterThan(0);
    expect(within(graph).getByText(/causes/)).toBeTruthy();
  });

  it('says when the response was cut short', async () => {
    const previous = routes;
    routes = (url) => url.pathname === '/api/v1/graph'
      ? { body: { rootId: null, nodes: [node('a')], edges: [], truncated: true, totalAvailable: 500 } } : previous(url);

    show('/graph?specialty=s');

    expect(await screen.findByText(/Showing 1 of 500 concepts/)).toBeTruthy();
  });

  it('shows empty and error states, and retries', async () => {
    const previous = routes;
    let fail = true;
    routes = (url) => {
      if (url.pathname !== '/api/v1/graph') return previous(url);
      return fail ? { status: 500, body: { title: 'Broken', code: 'internal_error', traceId: 'abc' } }
        : { body: { rootId: null, nodes: [], edges: [], truncated: false, totalAvailable: 0 } };
    };
    const { user } = show('/graph?specialty=s');

    expect(await screen.findByText('Something went wrong')).toBeTruthy();
    expect(screen.getByText(/abc/)).toBeTruthy();
    fail = false;
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('No published concepts here')).toBeTruthy();
  });

  it('never requests drafts for a student, even when the address asks', async () => {
    show('/graph?root=a&preview=1');

    await waitFor(() => expect(graphCalls()).not.toHaveLength(0));
    expect(graphCalls()[0].searchParams.get('includeUnpublished')).toBe('false');
  });
});
