/**
 * Loads the starter content through the public API and submits it for review. It never approves or publishes.
 * Safe to run again: whatever already exists is left alone.
 *
 *   node content/import.mjs            (asks for an Admin account's email and password)
 *   BASE_URL, MEDGRAPH_EMAIL and MEDGRAPH_PASSWORD may be set instead.
 */
import { base, counts, ensureReference, load, signIn } from './lib.mjs';
import * as content from './nursing-basics.vi.mjs';

try {
  console.log(`Importing into ${base}`);
  const { types, relationTypes } = await signIn();

  console.log('Nursing basics (draft, needs medical review):');
  const referenceIds = {};
  for (const [key, source] of Object.entries(content.references)) {
    referenceIds[key] = await ensureReference({ ...source, accessedOn: content.ACCESSED });
  }
  const { specialty, curriculum, demo } = content;
  await load({ ...content, areas: [{ specialty, curriculum }] }, referenceIds, types, relationTypes, content.CHANGE_NOTE);

  console.log('Fictional demo (for trying the interface):');
  await load(
    { ...demo, areas: [demo], relations: [demo.relation], quizzes: [demo.quiz] },
    { demo: await ensureReference(demo.reference) }, types, relationTypes, 'Dữ liệu demo hư cấu, không phải kiến thức y khoa.',
  );

  console.log('\nDone:', Object.keys(counts).length ? counts : 'everything was already there');
  console.log('Nothing is published. A second account with the medical reviewer permission must review it.');
} catch (error) {
  console.error(`\nImport stopped: ${error.message}`);
  process.exitCode = 1;
}
