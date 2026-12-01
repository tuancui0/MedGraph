// Measures the graph API and explorer against a large synthetic dataset in a disposable stack.
//   E2E_BASE_URL=... E2E_ADMIN_EMAIL=... E2E_ADMIN_PASSWORD=... node e2e/graph-load.mjs <specialtyId> <hubId> <farId>
import { chromium } from '@playwright/test';

const [specialty, hub, far] = process.argv.slice(2);
const base = process.env.E2E_BASE_URL ?? 'http://localhost:8080';
const browser = await chromium.launch({ channel: process.env.E2E_BROWSER ?? 'chrome' });
const page = await browser.newPage({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 } });

await page.goto(`${base}/login`);
await page.getByLabel('Email').fill(process.env.E2E_ADMIN_EMAIL);
await page.getByLabel('Password').fill(process.env.E2E_ADMIN_PASSWORD);
const signIn = page.waitForResponse((r) => r.url().endsWith('/api/v1/auth/login'));
await page.getByRole('button', { name: 'Sign in' }).click();
const { accessToken } = await (await signIn).json();

const calls = {
  'specialty overview, 100 nodes': `/graph?specialtyId=${specialty}`,
  'specialty overview, 300 nodes': `/graph?specialtyId=${specialty}&limit=300`,
  'hub, depth 1, 300 nodes': `/graph?rootId=${hub}&limit=300`,
  'hub, depth 3, 300 nodes': `/graph?rootId=${hub}&depth=3&limit=300`,
  'hub neighbours': `/graph/nodes/${hub}/neighbors`,
  'hub details': `/graph/nodes/${hub}`,
  search: '/graph/search?q=load%20node%2012',
  path: `/graph/path?from=${hub}&to=${far}&maxLength=6`,
};
for (const [name, path] of Object.entries(calls)) {
  const times = [];
  let status = 0;
  let bytes = 0;
  for (let i = 0; i < 4; i++) {
    const started = performance.now();
    const response = await page.request.get(`${base}/api/v1${path}`, { headers: { Authorization: `Bearer ${accessToken}` } });
    bytes = (await response.body()).length;
    status = response.status();
    times.push(performance.now() - started);
  }
  times.sort((a, b) => a - b);
  console.log(`${name.padEnd(32)} ${status}  median ${Math.round(times[2])} ms  ${Math.round(bytes / 1024)} kB`);
}

const started = Date.now();
await page.goto(`${base}/graph?specialty=${specialty}`);
await page.getByText(/concepts · /).waitFor({ timeout: 60_000 });
const drawn = () => page.evaluate(() => document.querySelector('[data-testid=graph-canvas]')?._cyreg?.cy.nodes().length ?? 0);
while ((await drawn()) === 0) await page.waitForTimeout(100);
console.log(`explorer, default view: ${await drawn()} nodes visible ${Date.now() - started} ms after navigation`);

// Fill the view to its 300 node limit by expanding, then time interaction frames.
await page.goto(`${base}/graph?root=${hub}&depth=3&node=${hub}`);
await page.getByText(/concepts · /).waitFor({ timeout: 60_000 });
const panel = page.getByRole('complementary', { name: 'Concept details' });
for (let i = 0; i < 6; i++) {
  await panel.getByRole('button', { name: 'Expand' }).click();
  await page.waitForTimeout(2500);
}
console.log(await page.getByText(/concepts · /).textContent());
const frames = await page.evaluate(async () => {
  const cy = document.querySelector('[data-testid=graph-canvas]')._cyreg.cy;
  const times = [];
  let last = performance.now();
  for (let i = 0; i < 90; i++) {
    cy.panBy({ x: i % 2 ? 14 : -10, y: i % 3 ? 6 : -9 });
    await new Promise((resolve) => requestAnimationFrame(resolve));
    const now = performance.now();
    times.push(now - last);
    last = now;
  }
  times.sort((a, b) => a - b);
  return { nodes: cy.nodes().length, edges: cy.edges().length, median: Math.round(times[45]), p95: Math.round(times[85]) };
});
console.log(`panning ${frames.nodes} nodes / ${frames.edges} edges: median frame ${frames.median} ms, 95th percentile ${frames.p95} ms`);
await browser.close();
