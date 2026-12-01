/**
 * Loads a fictional demo and publishes it, so that every learner feature can be tried. Local computers only.
 *
 *   node content/demo.mjs       (asks for an Admin account's email and password)
 *
 * Publishing normally needs a medical reviewer who did not write the content. For this fictional data only, the
 * script creates a temporary reviewer account named as automatic, publishes exactly the items defined in
 * demo-data.mjs that this administrator created, then removes the permission and deactivates the account.
 * Safe to run again.
 */
import { randomUUID } from 'node:crypto';
import * as demo from './demo-data.mjs';
import { base, call, count, counts, ensureReference, find, load, login, signIn } from './lib.mjs';

/** The state-changing steps still ahead, by current status. */
const ahead = { Submitted: ['claim', 'approve', 'publish'], UnderReview: ['approve', 'publish'], Approved: ['publish'] };

/** Everything of the demo that this administrator created and that still waits for publication. */
async function pending(ids, me) {
  const work = { lessons: [], relations: [], quizzes: [] };
  const own = new Set();
  for (const id of Object.values(ids)) {
    const { data: item } = await call('GET', `/knowledge/${id}/manage`);
    if (item.createdBy !== me) continue;
    own.add(id);
    const { id: versionId, status } = item.latestVersion;
    if (ahead[status]) work.lessons.push({ path: `/knowledge/${id}/versions/${versionId}`, status });
  }
  for (const [from, , to] of demo.relations) {
    for (const end of [ids[from], ids[to]]) {
      if (!own.has(end)) throw new Error('A demo lesson was created by someone else; nothing was published.');
    }
  }
  const members = new Set(Object.values(ids));
  for (let page = 1; ; page++) {
    const { data } = await call('GET', `/graph/relations?page=${page}&pageSize=100`);
    for (const row of data.items) {
      if (ahead[row.status] && members.has(row.source.id) && members.has(row.target.id)) {
        work.relations.push({ path: `/graph/relations/${row.id}`, status: row.status });
      }
    }
    if (page >= data.totalPages) break;
  }
  for (const quiz of demo.quizzes) {
    const row = await find('/quizzes/manage', (x) => x.title === quiz.title && x.createdBy === me);
    if (row?.status === 'Submitted') work.quizzes.push(row.id);
  }
  return work;
}

async function publish(work) {
  const email = `demo-reviewer-${Date.now().toString(36)}@example.test`;
  const password = `${randomUUID()}-Aa1`; // never shown or stored; the account is closed below
  const { data: account } = await call('POST', '/auth/register',
    { email, password, displayName: '[DEMO] Duyệt tự động, không phải người thật' }, undefined, null);
  const userId = account.user.id;
  try {
    await call('PUT', `/admin/users/${userId}/roles`, { roles: ['Teacher'] });
    await call('PUT', `/admin/users/${userId}/reviewer`, { isMedicalReviewer: true });
    const { accessToken: reviewer } = await login(email, password);

    // Lessons first: relationships and quizzes depend on them.
    for (const [what, list] of [['lessons published', work.lessons], ['relationships published', work.relations]]) {
      for (const { path, status } of list) {
        let current = await call('GET', path, undefined, undefined, reviewer);
        for (const step of ahead[status]) {
          current = await call('POST', `${path}/${step}`, undefined, current.etag, reviewer);
        }
        count(what);
      }
    }
    for (const id of work.quizzes) {
      const current = await call('GET', `/quizzes/${id}/manage`, undefined, undefined, reviewer);
      await call('POST', `/quizzes/${id}/publish`, undefined, current.etag, reviewer);
      count('quizzes published');
    }
  } finally {
    await call('PUT', `/admin/users/${userId}/reviewer`, { isMedicalReviewer: false });
    await call('PUT', `/admin/users/${userId}/status`, { isActive: false });
    console.log('The temporary reviewer account is deactivated.');
  }
}

try {
  if (!['localhost', '127.0.0.1', '[::1]'].includes(new URL(base).hostname)) {
    throw new Error('The demo publishes without a real review, so it only runs against this computer.');
  }
  console.log(`Loading the fictional demo into ${base}`);
  const { types, relationTypes, me } = await signIn();
  const ids = await load(demo, { demo: await ensureReference(demo.reference) }, types, relationTypes, demo.NOTE);
  const work = await pending(ids, me);
  if (work.lessons.length + work.relations.length + work.quizzes.length > 0) await publish(work);
  console.log('\nDone:', Object.keys(counts).length ? counts : 'everything was already published');
} catch (error) {
  console.error(`\nDemo stopped: ${error.message}`);
  process.exitCode = 1;
}
