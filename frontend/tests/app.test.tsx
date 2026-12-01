import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { api, ApiError, refreshSession, unwrap } from '../src/api/client';
import { readSelection, RichText } from '../src/components/content/richText';
import { loginSchema, registerSchema } from '../src/features/auth/schemas';
import { questionProblem, newQuestion, toQuestionInput, changeType } from '../src/features/manage/quizDraft';
import { referenceSchema, toReferenceForm } from '../src/features/manage/referenceSchema';
import { useAuth } from '../src/lib/auth';

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
const session = (token: string) => ({
  accessToken: token, expiresAt: '2099-01-01T00:00:00Z',
  user: { id: 'u', email: 'a@example.test', displayName: 'A', roles: ['Student'], isMedicalReviewer: false },
});

describe('API client', () => {
  it('renews an expired token once and repeats the request, body included', async () => {
    useAuth.getState().setSession(session('old'));
    const seen: { path: string; auth: string | null; body: string }[] = [];
    vi.stubGlobal('fetch', vi.fn(async (input: Request | string, init?: RequestInit) => {
      const request = input instanceof Request ? input : new Request(input, init);
      const path = new URL(request.url).pathname;
      seen.push({ path, auth: request.headers.get('Authorization'), body: await request.text() });
      if (path === '/api/v1/auth/refresh') return json(200, session('new'));
      return request.headers.get('Authorization') === 'Bearer new' ? json(200, { id: 'n' }) : json(401, { code: 'unauthorized' });
    }));

    await unwrap(api.POST('/api/v1/notes', { body: { knowledgeItemId: 'k', body: 'text' } }));

    expect(seen.map((s) => s.path)).toEqual(['/api/v1/notes', '/api/v1/auth/refresh', '/api/v1/notes']);
    expect(seen[2].body).toContain('text');
    expect(useAuth.getState().session?.accessToken).toBe('new');
  });

  it('shares one refresh between simultaneous callers and signs out when it is refused', async () => {
    useAuth.getState().setSession(session('old'));
    const fetch = vi.fn(async () => json(401, { code: 'invalid_session' }));
    vi.stubGlobal('fetch', fetch);

    await Promise.all([refreshSession(), refreshSession(), refreshSession()]);

    expect(fetch).toHaveBeenCalledTimes(1);
    expect(useAuth.getState().status).toBe('signedOut');
  });

  it('turns problem details into errors with field messages', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json(400, { title: 'Invalid', code: 'validation_failed', errors: { email: ['Taken'] }, traceId: 't1' })));

    const error = await unwrap(api.POST('/api/v1/auth/login', { body: { email: 'a', password: 'b' } })).catch((e) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 400, code: 'validation_failed', fields: { email: ['Taken'] }, traceId: 't1' });
  });
});

describe('form rules', () => {
  it('mirrors the password and email rules', () => {
    expect(loginSchema.safeParse({ email: 'nope', password: 'x' }).success).toBe(false);
    const base = { displayName: 'A', email: 'a@example.test' };
    expect(registerSchema.safeParse({ ...base, password: 'Abcdefgh12', confirm: 'Abcdefgh12' }).success).toBe(true);
    expect(registerSchema.safeParse({ ...base, password: 'abcdefgh12', confirm: 'abcdefgh12' }).success).toBe(false);
    expect(registerSchema.safeParse({ ...base, password: 'Abcdefgh12', confirm: 'other' }).success).toBe(false);
  });

  it('requires a traceable reference', () => {
    const form = { ...toReferenceForm(), title: 'T' };
    expect(referenceSchema.safeParse(form).success).toBe(false);
    expect(referenceSchema.safeParse({ ...form, publisher: 'P' }).success).toBe(true);
    expect(referenceSchema.safeParse({ ...form, publisher: 'P', url: 'javascript:alert(1)' }).success).toBe(false);
  });

  it('checks quiz questions by type', () => {
    const single = { ...newQuestion(), prompt: 'p', explanation: 'e' };
    expect(questionProblem(single)).toBe('Fill in every option.');
    single.options = single.options.map((o, i) => ({ ...o, text: `o${i}` }));
    expect(questionProblem(single)).toBeNull();

    const blank = changeType(single, 'FillBlank');
    blank.options[0].text = 'answer';
    expect(questionProblem(blank)).toBeNull();
    expect(toQuestionInput(blank).options).toEqual([{ text: 'answer', isCorrect: true, matchText: null }]);
  });
});

describe('RichText', () => {
  const document = {
    type: 'doc',
    content: [{ type: 'paragraph', attrs: { blockId: 'b1' }, content: [
      { type: 'text', text: 'Hello ' },
      { type: 'text', text: 'brave world', marks: [{ type: 'bold' }, { type: 'link', attrs: { href: 'javascript:alert(1)' } }] },
    ] }, { type: 'paragraph', content: [{ type: 'text', text: '<img src=x onerror=alert(1)>' }] }],
  };

  it('renders text as text and ignores unsafe links', () => {
    const { container } = render(<RichText document={document} field="mainTheory" />);

    expect(container.querySelector('img')).toBeNull();
    expect(container.querySelector('a')).toBeNull();
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeTruthy();
    expect(container.querySelector('strong')?.textContent).toBe('brave world');
  });

  it('reads a selection within one block, even when it ends just outside it', () => {
    const { container } = render(<><RichText document={document} field="mainTheory" /><p id="after">After</p></>);
    const block = container.querySelector('[data-block-id="b1"]')!;
    const select = (endNode: Node, endOffset: number) => {
      const range = window.document.createRange();
      range.setStart(block.firstChild!, 0);
      range.setEnd(endNode, endOffset);
      const selection = window.getSelection()!;
      selection.removeAllRanges();
      selection.addRange(range);
      return readSelection(selection);
    };

    expect(select(block.nextElementSibling!, 0)).toMatchObject({ blockId: 'b1', startOffset: 0, endOffset: 17, quotedText: 'Hello brave world' });
    expect(select(container.querySelector('#after')!.firstChild!, 3)).toBeNull();
  });

  it('applies highlights across formatting boundaries', () => {
    const highlight = { id: 'h', knowledgeVersionId: 'v', field: 'mainTheory', blockId: 'b1', startOffset: 3, endOffset: 11,
      quotedText: 'lo brave', color: 'yellow', comment: null, isCurrentVersion: true };
    const { container } = render(<RichText document={document} field="mainTheory" highlights={[highlight]} />);

    expect([...container.querySelectorAll('mark')].map((m) => m.textContent)).toEqual(['lo ', 'brave']);
  });
});
