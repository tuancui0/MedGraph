import { defineConfig } from '@playwright/test';

/**
 * Browser tests against a running, disposable MedGraph stack. They create accounts and content, so never point
 * them at real data. See docs/DEPLOYMENT.md.
 */
export default defineConfig({
  testDir: 'e2e',
  // One journey builds on the previous step.
  workers: 1,
  fullyParallel: false,
  timeout: 120_000,
  expect: { timeout: 15_000 },
  reporter: [['list']],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:8080',
    // Uses an installed browser, so nothing has to be downloaded.
    channel: process.env.E2E_BROWSER ?? 'chrome',
    ignoreHTTPSErrors: true,
    viewport: { width: 1440, height: 900 },
    actionTimeout: 15_000,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
});
