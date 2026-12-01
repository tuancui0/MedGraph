import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { AttemptView } from '../src/api/types';
import { AttemptRunner } from '../src/features/quizzes/AttemptRunner';
import { useAuth } from '../src/lib/auth';
import { queryClient } from '../src/lib/query';

const session = (id: string) => ({
  accessToken: `token-${id}`, expiresAt: '2099-01-01T00:00:00Z',
  user: { id, email: `${id}@example.test`, displayName: id, roles: ['Student'], isMedicalReviewer: false },
});
const json = (status: number, body: unknown) =>
  new Response(status === 204 ? null : JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

describe('cached data and identity', () => {
  it('is discarded when the session ends or another account takes over', () => {
    useAuth.getState().setSession(session('first'));
    queryClient.setQueryData(['notes', 'x'], 'private');

    // A renewed token for the same person keeps the cache.
    useAuth.getState().setSession({ ...session('first'), accessToken: 'renewed' });
    expect(queryClient.getQueryData(['notes', 'x'])).toBe('private');

    useAuth.getState().setSession(session('second'));
    expect(queryClient.getQueryData(['notes', 'x'])).toBeUndefined();

    queryClient.setQueryData(['notes', 'y'], 'private');
    useAuth.getState().setSession(null);
    expect(queryClient.getQueryData(['notes', 'y'])).toBeUndefined();
  });
});

const attempt: AttemptView = {
  attemptId: 'a', quizId: 'q', quizTitle: 'Quiz', status: 'InProgress', deadlineAt: null, serverTime: new Date().toISOString(),
  result: null,
  questions: [{ id: 'one', type: 'FillBlank', prompt: 'Prompt', points: 1, options: null, matchChoices: null, response: null }],
};

describe('AttemptRunner', () => {
  it('saves answers and submits once confirmed', async () => {
    useAuth.getState().setSession(session('s'));
    const calls: string[] = [];
    vi.stubGlobal('fetch', vi.fn(async (request: Request) => {
      calls.push(`${request.method} ${new URL(request.url).pathname}`);
      return request.method === 'PUT' ? json(204, null) : json(200, attempt);
    }));
    const finished = vi.fn();
    const user = userEvent.setup();
    render(<AttemptRunner attempt={attempt} onFinished={finished} />);

    await user.type(screen.getByLabelText('Your answer'), 'word');
    await user.click(screen.getByRole('button', { name: 'Finish quiz' }));
    await user.click(screen.getByRole('button', { name: 'Submit quiz' }));

    await waitFor(() => expect(finished).toHaveBeenCalledOnce());
    expect(calls.at(-1)).toBe('POST /api/v1/quizzes/attempts/a/submit');
    expect(calls.slice(0, -1).every((c) => c === 'PUT /api/v1/quizzes/attempts/a/answers/one')).toBe(true);
  });

  it('shows the result when the attempt was already closed elsewhere', async () => {
    useAuth.getState().setSession(session('s'));
    vi.stubGlobal('fetch', vi.fn(async () => json(409, { title: 'This attempt is finished or out of time.', code: 'attempt_closed' })));
    const finished = vi.fn();
    const user = userEvent.setup();
    render(<AttemptRunner attempt={attempt} onFinished={finished} />);

    await user.type(screen.getByLabelText('Your answer'), 'word');

    await waitFor(() => expect(finished).toHaveBeenCalled(), { timeout: 3000 });
  });

  it('keeps the quiz open when an answer cannot be saved', async () => {
    useAuth.getState().setSession(session('s'));
    vi.stubGlobal('fetch', vi.fn(async () => json(500, { title: 'Down', code: 'internal_error' })));
    const finished = vi.fn();
    const user = userEvent.setup();
    render(<AttemptRunner attempt={attempt} onFinished={finished} />);

    await user.type(screen.getByLabelText('Your answer'), 'word');
    await user.click(screen.getByRole('button', { name: 'Finish quiz' }));
    await user.click(screen.getByRole('button', { name: 'Submit quiz' }));

    expect(await screen.findByRole('button', { name: 'Try saving again' })).toBeTruthy();
    expect(finished).not.toHaveBeenCalled();
  });
});
