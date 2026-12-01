// Checks a running deployment without creating or changing content.
//   BASE_URL=https://host node deployment/smoke-test.mjs
// Optional: SMOKE_EMAIL and SMOKE_PASSWORD (any account) add the signed-in checks. Nothing secret is printed.
// HTTP_URL=http://host also checks the redirect. Exit code 0 means every check passed.

const base = (process.env.BASE_URL ?? 'http://localhost:8080').replace(/\/$/, '');
const https = base.startsWith('https:');
const { SMOKE_EMAIL: email, SMOKE_PASSWORD: password, HTTP_URL: plain } = process.env;
let failed = 0;
let passed = 0;

function check(name, ok, detail = '') {
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${!ok && detail ? `  (${detail})` : ''}`);
  if (ok) passed++;
  else failed++;
}

const get = (path, options = {}) => fetch(base + path, { redirect: 'manual', signal: AbortSignal.timeout(15_000), ...options });
const json = (path, token) => get(path, { headers: token ? { Authorization: `Bearer ${token}` } : {} });

async function main() {
  const health = await get('/healthz');
  check('web server is healthy', health.status === 200, health.status);
  const ready = await get('/health/ready');
  check('API and database are ready', ready.status === 200 && (await ready.text()).includes('Healthy'), ready.status);

  const page = await get('/');
  const html = await page.text();
  check('application page is served', page.status === 200 && html.includes('<div id="root">'), page.status);
  check('content security policy', /default-src 'self'/.test(page.headers.get('content-security-policy') ?? ''));
  check('nosniff header', page.headers.get('x-content-type-options') === 'nosniff');
  check('server version is hidden', !/\d/.test(page.headers.get('server') ?? ''), page.headers.get('server'));
  check('page is revalidated on each visit', /no-cache/.test(page.headers.get('cache-control') ?? ''));
  if (https) check('strict transport security', /max-age=\d{7,}/.test(page.headers.get('strict-transport-security') ?? ''));

  const script = html.match(/src="(\/assets\/[^"]+\.js)"/)?.[1];
  const asset = script ? await get(script) : null;
  check('script is served and cached', asset?.status === 200 && /max-age=3\d{7}/.test(asset.headers.get('cache-control') ?? ''));
  check('deep links load the application', (await get('/knowledge/anything')).status === 200);
  check('a missing asset is not the page', (await get('/assets/missing.js')).status === 404);

  const swagger = await get('/swagger/v1/swagger.json');
  check('API explorer is not exposed', !(swagger.headers.get('content-type') ?? '').includes('json'));

  const anonymous = await json('/api/v1/specialties');
  check('anonymous API access is refused',
    anonymous.status === 401 && (anonymous.headers.get('content-type') ?? '').includes('problem+json'), anonymous.status);
  check('API responses are not cached', anonymous.headers.get('cache-control') === 'no-store');

  const forged = await get('/api/v1/auth/refresh', {
    method: 'POST', headers: { 'X-MedGraph-Client': 'web', Origin: 'https://attacker.example' },
  });
  check('cross-site session renewal is refused', forged.status === 403, forged.status);

  if (plain) {
    const redirect = await fetch(plain, { redirect: 'manual' });
    check('HTTP redirects to HTTPS', redirect.status === 301 && redirect.headers.get('location')?.startsWith('https://'), redirect.status);
  }

  if (!email || !password) {
    console.log('SKIP  signed-in checks (set SMOKE_EMAIL and SMOKE_PASSWORD)');
    return;
  }

  const origin = new URL(base).origin;
  const login = await get('/api/v1/auth/login', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }),
  });
  check('sign in', login.status === 200, login.status);
  if (login.status !== 200) return;
  const { accessToken } = await login.json();
  const cookie = login.headers.getSetCookie().find((c) => c.startsWith('medgraph_refresh=')) ?? '';
  check('refresh cookie is HttpOnly, Secure and SameSite=Strict',
    /httponly/i.test(cookie) && /secure/i.test(cookie) && /samesite=strict/i.test(cookie));

  for (const path of ['/api/v1/auth/me', '/api/v1/specialties', '/api/v1/knowledge', '/api/v1/knowledge-types',
    '/api/v1/graph/relation-types', '/api/v1/graph/search?q=aa', '/api/v1/quizzes', '/api/v1/learning/dashboard']) {
    const response = await json(path, accessToken);
    check(`GET ${path}`, response.status === 200, response.status);
  }

  const session = (path) => get(path, {
    method: 'POST', headers: { 'X-MedGraph-Client': 'web', Origin: origin, Cookie: cookie.split(';')[0] },
  });
  const refreshed = await session('/api/v1/auth/refresh');
  check('session renewal from this origin', refreshed.status === 200, refreshed.status);
  const next = refreshed.headers.getSetCookie().find((c) => c.startsWith('medgraph_refresh='))?.split(';')[0] ?? '';
  const out = await get('/api/v1/auth/logout', { method: 'POST', headers: { 'X-MedGraph-Client': 'web', Origin: origin, Cookie: next } });
  check('sign out', out.status === 204, out.status);
  const after = await get('/api/v1/auth/refresh', { method: 'POST', headers: { 'X-MedGraph-Client': 'web', Origin: origin, Cookie: next } });
  check('the session cannot be used after signing out', after.status === 401, after.status);
}

try {
  await main();
} catch (error) {
  check('deployment is reachable', false, error.cause?.code ?? error.message);
}
console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
