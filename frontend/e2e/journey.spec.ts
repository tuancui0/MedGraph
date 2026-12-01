import { expect, test, type Page } from '@playwright/test';
import { adminEmail, adminPassword, password, pick, signedIn, toast, watch } from './helpers';

// Every name is invented; the tests contain no medical statements.
const run = Date.now().toString(36);
const names = {
  specialty: `E2E specialty ${run}`, subject: `E2E subject ${run}`, chapter: `E2E chapter ${run}`, topic: `E2E topic ${run}`,
  source: `E2E synthetic source ${run}`, first: `E2E Alpha ${run}`, second: `E2E Beta ${run}`, quiz: `E2E quiz ${run}`,
};
const email = (who: string) => `e2e-${who}-${run}@example.test`;
const problems: string[] = [];

let admin: Page;
let author: Page;
let reviewer: Page;
let student: Page;

test.describe.configure({ mode: 'serial' });

test.beforeAll(async ({ browser, request }) => {
  expect(password && adminEmail && adminPassword, 'Set E2E_PASSWORD, E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD').toBeTruthy();
  for (const who of ['author', 'reviewer']) {
    const response = await request.post('/api/v1/auth/register', { data: { email: email(who), password, displayName: `E2E ${who} ${run}` } });
    expect(response.status()).toBe(201);
  }
  admin = await signedIn(browser, adminEmail, adminPassword, problems);
});

test('an administrator grants roles and the reviewer permission', async ({ browser }) => {
  for (const who of ['author', 'reviewer']) {
    await admin.goto(`/admin/users?q=${encodeURIComponent(email(who))}`);
    await admin.getByRole('button', { name: 'Manage' }).click();
    const dialog = admin.getByRole('dialog');
    await dialog.getByLabel('Teacher').check();
    await dialog.getByLabel('Student').uncheck();
    if (who === 'reviewer') await dialog.getByLabel(/Medical reviewer/).check();
    await dialog.getByRole('button', { name: 'Save changes' }).click();
    await expect(dialog).toBeHidden();
  }
  author = await signedIn(browser, email('author'), password, problems);
  reviewer = await signedIn(browser, email('reviewer'), password, problems);
  await expect(reviewer.getByRole('link', { name: 'Review queue' })).toBeVisible();
  await expect(author.getByRole('link', { name: 'Review queue' })).toHaveCount(0);
});

test('an administrator builds the curriculum', async () => {
  await admin.goto('/manage/specialties');
  const levels = [
    ['Specialties', 'specialty', names.specialty], ['Subjects', 'subject', names.subject],
    ['Chapters', 'chapter', names.chapter], ['Topics', 'topic', names.topic],
  ];
  for (const [heading, level, name] of levels) {
    const column = admin.locator('section', { has: admin.getByRole('heading', { name: heading, exact: true }) });
    await column.getByRole('button', { name: 'Add', exact: true }).click();
    const dialog = admin.getByRole('dialog', { name: `New ${level}` });
    await dialog.getByLabel('Name').fill(name);
    await dialog.getByRole('button', { name: 'Save' }).click();
    await expect(dialog).toBeHidden();
    await column.getByRole('button', { name, exact: true }).click();
  }
});

test('an author records a source and writes a lesson', async () => {
  await author.goto('/manage/references');
  await author.getByRole('button', { name: 'New reference' }).click();
  const dialog = author.getByRole('dialog');
  await dialog.getByLabel('Title').fill(names.source);
  await dialog.getByRole('button', { name: 'Save reference' }).click();
  await expect(dialog.getByText(/so the source can be traced/)).toBeVisible();
  await dialog.getByLabel('Publisher').fill('E2E fixture');
  await dialog.getByRole('button', { name: 'Save reference' }).click();
  await expect(dialog).toBeHidden();

  for (const name of [names.first, names.second]) {
    await author.goto('/manage/knowledge');
    await author.getByRole('button', { name: 'New concept' }).click();
    await author.getByRole('dialog').getByLabel('Name').fill(name);
    await author.getByRole('dialog').getByLabel('Type').selectOption({ label: 'Concept' });
    await author.getByRole('button', { name: 'Create draft' }).click();

    await author.getByLabel('Summary', { exact: true }).fill(`Synthetic summary for ${name}.`);
    await author.getByRole('textbox', { name: 'Main theory (required)' }).click();
    await author.keyboard.type('Invented theory text for an automated check.');
    await expect(author.getByRole('button', { name: 'Submit for review' })).toBeDisabled();
    await author.getByRole('button', { name: 'Save draft' }).click();
    await toast(author, 'Draft saved.');

    await author.getByRole('button', { name: /^References \(/ }).click();
    await pick(author, 'Add a reference', names.source);
    await author.getByRole('button', { name: 'Save references' }).click();
    await expect(author.getByRole('button', { name: 'References (1)' })).toBeVisible();
    await author.getByRole('button', { name: 'Submit for review' }).click();
    await expect(author.getByRole('button', { name: 'Withdraw' })).toBeVisible();
  }
});

test('a reviewer approves and publishes the lessons', async () => {
  for (const name of [names.first, names.second]) {
    await reviewer.goto('/review');
    await reviewer.getByRole('link', { name: `${name} (v1)` }).click();
    await reviewer.getByRole('button', { name: 'Start review' }).click();
    await reviewer.getByRole('button', { name: 'Approve', exact: true }).click();
    await reviewer.getByRole('dialog').getByRole('button', { name: 'Approve' }).click();
    await reviewer.getByRole('button', { name: 'Publish' }).click();
    await expect(reviewer.getByRole('link', { name: 'View lesson' })).toBeVisible();
  }
});

test('a relationship is proposed, reviewed and published', async () => {
  await author.goto('/manage/relations');
  await author.getByRole('button', { name: 'New relationship' }).click();
  const form = author.getByRole('dialog', { name: 'New relationship' });
  await pick(form, 'From concept', names.first);
  await form.getByLabel('Relationship').selectOption({ label: 'causes' });
  await pick(form, 'To concept', names.second);
  await pick(form, 'Add a reference', names.source);
  await form.getByRole('button', { name: 'Save draft' }).click();
  await expect(form).toBeHidden();

  const row = (page: Page) => page.getByRole('row').filter({ hasText: names.first });
  await row(author).getByRole('button', { name: 'Open' }).click();
  await author.getByRole('dialog').getByRole('button', { name: 'Submit for review' }).click();
  await expect(author.getByRole('dialog').getByRole('button', { name: 'Withdraw' })).toBeVisible();

  await reviewer.goto('/manage/relations?status=Submitted');
  await row(reviewer).getByRole('button', { name: 'Open' }).click();
  const dialog = reviewer.getByRole('dialog', { name: 'Relationship' });
  await dialog.getByRole('button', { name: 'Start review' }).click();
  await dialog.getByRole('button', { name: 'Approve', exact: true }).click();
  await reviewer.getByRole('dialog', { name: 'Approve' }).getByRole('button', { name: 'Approve' }).click();
  await dialog.getByRole('button', { name: 'Publish' }).click();
  await expect(dialog.getByRole('button', { name: 'Propose a correction' })).toBeVisible();
});

test('an author orders the topic and creates a quiz that a reviewer publishes', async () => {
  await author.goto('/manage/specialties');
  for (const name of [names.specialty, names.subject, names.chapter, names.topic]) {
    await author.getByRole('button', { name, exact: true }).click();
  }
  for (const name of [names.first, names.second]) {
    await pick(author, 'Add a concept', name);
    await expect(author.getByRole('listitem').filter({ hasText: name })).toBeVisible();
  }

  await author.goto('/manage/quizzes');
  await author.getByRole('button', { name: 'New quiz' }).click();
  await author.getByRole('dialog').getByLabel('Title').fill(names.quiz);
  await author.getByRole('dialog').getByLabel('Topic (optional)').selectOption({ label: names.topic });
  await author.getByRole('button', { name: 'Create draft' }).click();
  await author.getByRole('button', { name: 'Add question' }).click();
  await author.getByLabel('Question', { exact: true }).fill('Which option says right?');
  await author.getByLabel('Option 1', { exact: true }).fill('right');
  await author.getByLabel('Option 2', { exact: true }).fill('wrong');
  await author.getByLabel('Explanation shown after submission').fill('The first option says right.');
  await pick(author, 'Concept this question assesses (optional)', names.first);
  await author.getByRole('button', { name: 'Save quiz' }).click();
  await toast(author, 'Quiz saved.');
  await author.getByRole('button', { name: 'Submit for review' }).click();
  await expect(author.getByRole('button', { name: 'Withdraw' })).toBeVisible();

  await reviewer.goto('/review');
  await reviewer.getByRole('link', { name: names.quiz }).click();
  await reviewer.getByRole('button', { name: 'Approve and publish' }).click();
  await reviewer.getByRole('dialog').getByRole('button', { name: 'Approve and publish' }).click();
  await expect(reviewer.getByText('Published', { exact: true }).first()).toBeVisible();
});

test('a student registers, studies and the progress persists', async ({ browser }) => {
  const context = await browser.newContext();
  student = await context.newPage();
  watch(student, problems);
  await student.goto('/register');
  await student.getByLabel('Name').fill(`E2E student ${run}`);
  await student.getByLabel('Email').fill(email('student'));
  await student.getByLabel('Password', { exact: true }).fill(password);
  await student.getByLabel('Repeat password').fill(password);
  await student.getByRole('button', { name: 'Create account' }).click();
  await expect(student.getByRole('heading', { name: /^Welcome/ })).toBeVisible();
  await expect(student.getByRole('link', { name: 'Knowledge', exact: true })).toHaveCount(0);

  await student.getByRole('link', { name: 'Specialties', exact: true }).click();
  for (const name of [names.specialty, names.subject, names.chapter, names.topic, names.first]) {
    await student.getByRole('link', { name: new RegExp(name) }).first().click();
  }
  await expect(student.getByRole('heading', { level: 1, name: names.first })).toBeVisible();
  await student.getByRole('button', { name: 'Bookmark' }).click();
  await expect(student.getByRole('button', { name: 'Bookmarked' })).toBeVisible();
  await student.getByRole('button', { name: 'Mark as completed' }).first().click();
  await expect(student.getByRole('button', { name: /Completed — mark as not done/ }).first()).toBeVisible();
  await student.getByText('Invented theory text for an automated check.').click({ clickCount: 3 });
  await student.getByRole('button', { name: 'green' }).click();
  await expect(student.locator('mark.mark-green')).toBeVisible();
  await student.getByLabel('New note').fill('E2E private note');
  await student.getByRole('button', { name: 'Save note' }).click();
  await expect(student.getByText('E2E private note')).toBeVisible();

  await student.reload();
  await expect(student.getByRole('button', { name: 'Bookmarked' })).toBeVisible();
  await expect(student.getByRole('button', { name: /Completed — mark as not done/ }).first()).toBeVisible();
  await expect(student.locator('mark.mark-green')).toHaveText('Invented theory text for an automated check.');
  await expect(student.getByText('E2E private note')).toBeVisible();
});

test('the graph shows the published relationship and leads to the lesson', async () => {
  await student.getByRole('link', { name: 'Open in graph' }).click();
  const canvas = student.getByTestId('graph-canvas');
  await expect(canvas).toBeVisible();
  await expect(student.getByText('2 concepts · 1 relationships')).toBeVisible();

  // Click the second node where the library actually drew it.
  await expect.poll(async () => (await canvas.boundingBox())?.height ?? 0).toBeGreaterThan(300);
  await student.waitForTimeout(800);
  const point = await canvas.evaluate((element, label) => {
    const cy = (element as unknown as { _cyreg: { cy: import('cytoscape').Core } })._cyreg.cy;
    return cy.nodes().filter((n) => n.data('label') === label)[0].renderedPosition();
  }, names.second);
  const box = (await canvas.boundingBox())!;
  expect(point.x).toBeGreaterThan(0);
  expect(point.x).toBeLessThan(box.width);
  await student.mouse.click(box.x + point.x, box.y + point.y);

  const panel = student.getByRole('complementary', { name: 'Concept details' });
  await expect(panel.getByRole('heading', { level: 2, name: names.second })).toBeVisible();
  await expect(panel.getByText('caused by')).toBeVisible();
  await panel.getByRole('link', { name: 'Open lesson' }).click();
  await expect(student.getByRole('heading', { level: 1, name: names.second })).toBeVisible();
  await student.goBack();
  await expect(panel.getByRole('heading', { level: 2, name: names.second })).toBeVisible();

  await student.getByRole('button', { name: 'list' }).click();
  await expect(student.getByRole('region', { name: 'Graph' }).getByRole('button', { name: names.first }).first()).toBeVisible();
});

test('a quiz is scored and updates the dashboard and progress', async () => {
  await student.goto(`/quizzes?q=${encodeURIComponent(names.quiz)}`);
  await student.getByRole('button', { name: 'Start quiz' }).click();
  await expect(student.getByText('The first option says right.')).toHaveCount(0);
  await student.getByLabel('wrong', { exact: true }).check();
  await expect(student.getByText('Answers saved')).toBeVisible();
  await student.reload();
  await expect(student.getByLabel('wrong', { exact: true })).toBeChecked();
  await student.getByLabel('right', { exact: true }).check();
  await student.getByRole('button', { name: 'Finish quiz' }).click();
  await student.getByRole('button', { name: 'Submit quiz' }).click();
  await expect(student.locator('p', { hasText: '1 / 1100%' })).toBeVisible();
  await expect(student.getByText('Passed', { exact: true })).toBeVisible();
  await expect(student.getByText('The first option says right.')).toBeVisible();

  await student.goto('/progress');
  const card = student.locator('section', { has: student.getByRole('heading', { name: names.specialty }) });
  await expect(card.getByText('1 of 2 · 50%')).toBeVisible();

  await student.getByRole('button', { name: 'Sign out' }).click();
  await student.getByLabel('Email').fill(email('student'));
  await student.getByLabel('Password').fill(password);
  await student.getByRole('button', { name: 'Sign in' }).click();
  await expect(student.getByRole('heading', { name: /^Welcome/ })).toBeVisible();
  await expect(student.getByRole('link', { name: names.quiz })).toBeVisible();
});

const pages = {
  student: ['/', '/specialties', '/knowledge', '/graph', '/quizzes', '/progress', '/progress?tab=history', '/profile'],
  admin: ['/manage/knowledge', '/manage/relations', '/manage/references', '/manage/quizzes', '/manage/specialties', '/admin',
    '/admin/users', '/admin/audit'],
};

for (const width of [360, 768, 1024, 1440]) {
  test(`no page scrolls sideways at ${width} px`, async () => {
    const wide: string[] = [];
    const lesson = `/knowledge/e2e-alpha-${run}`;
    for (const [who, list] of [['student', [...pages.student, lesson]], ['admin', pages.admin]] as const) {
      const page = who === 'student' ? student : admin;
      await page.setViewportSize({ width, height: 800 });
      for (const path of list) {
        await page.goto(path);
        await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
        await page.waitForLoadState('networkidle');
        const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
        if (overflow > 0) wide.push(`${path} +${overflow}px`);
      }
    }
    expect(wide).toEqual([]);
  });
}

test('on a phone the menu navigates and graph details open as a sheet', async () => {
  await student.setViewportSize({ width: 375, height: 800 });
  await student.goto('/');
  await student.getByRole('button', { name: 'Menu' }).click();
  await student.getByRole('link', { name: 'Library' }).click();
  await expect(student.getByRole('heading', { level: 1, name: 'Knowledge library' })).toBeVisible();
  await expect(student.getByRole('button', { name: 'Menu' })).toHaveAttribute('aria-expanded', 'false');
  await student.goto('/graph');
  await student.getByRole('button', { name: 'Search and filters' }).click();
  await pick(student, 'Search concepts', names.first);
  const panel = student.getByRole('complementary', { name: 'Concept details' });
  await expect(panel.getByRole('heading', { name: names.first })).toBeInViewport();
});

test('a failing server shows an error with a way to retry', async () => {
  await student.setViewportSize({ width: 1440, height: 900 });
  let fail = true;
  await student.route('**/api/v1/quizzes?*', (route) =>
    fail ? route.fulfill({ status: 503, contentType: 'application/problem+json', body: JSON.stringify({ title: 'Temporarily unavailable.', code: 'service_unavailable' }) }) : route.continue());
  // The simulated failure is expected, so it is not counted as a problem.
  const before = problems.length;
  await student.goto('/quizzes');
  await expect(student.getByText('Temporarily unavailable.')).toBeVisible();
  fail = false;
  await student.getByRole('button', { name: 'Try again' }).click();
  await expect(student.getByRole('heading', { name: names.quiz })).toBeVisible();
  problems.splice(before);
});

test('no script errors, blocked resources or server errors occurred', async () => {
  expect(problems).toEqual([]);
});
