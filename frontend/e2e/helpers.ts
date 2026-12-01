import { expect, type Browser, type Page } from '@playwright/test';

export const password = process.env.E2E_PASSWORD ?? '';
export const adminEmail = process.env.E2E_ADMIN_EMAIL ?? '';
export const adminPassword = process.env.E2E_ADMIN_PASSWORD ?? '';

/** Problems a user would not necessarily see: script errors and blocked resources. */
export function watch(page: Page, problems: string[]) {
  page.on('pageerror', (error) => problems.push(`page error: ${error.message}`));
  page.on('console', (message) => {
    // Failed requests are logged by the browser; the tests assert on those through the interface.
    if (message.type() === 'error' && !message.text().startsWith('Failed to load resource')) {
      problems.push(`console: ${message.text()}`);
    }
  });
  page.on('response', (response) => {
    if (response.status() >= 500) problems.push(`server error ${response.status()} ${response.url()}`);
  });
}

export async function signedIn(browser: Browser, email: string, secret: string, problems: string[]) {
  const context = await browser.newContext();
  const page = await context.newPage();
  watch(page, problems);
  await page.goto('/login');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(secret);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: /^Welcome/ })).toBeVisible();
  return page;
}

/** Types into a search picker and chooses the matching result. */
export async function pick(scope: Page | ReturnType<Page['getByRole']>, label: string, value: string) {
  await scope.getByLabel(label).fill(value);
  await scope.getByRole('button', { name: new RegExp(value) }).first().click();
}

export const toast = (page: Page, text: string | RegExp) => expect(page.getByText(text).first()).toBeVisible();
