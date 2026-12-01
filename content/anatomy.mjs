/**
 * Loads heart anatomy from a downloaded Uberon ontology file and submits it for review. It never publishes.
 * Names and definitions are copied word for word; nothing is rewritten or generated.
 *
 *   node content/anatomy.mjs <path to human-view.obo>     (asks for an Admin account's email and password)
 *
 * Source: http://purl.obolibrary.org/obo/uberon/subsets/human-view.obo, CC BY 3.0. Safe to run again.
 */
import { readFileSync } from 'node:fs';
import { base, call, count, counts, ensureReference, load, signIn } from './lib.mjs';
import { parseObo, partsOf } from './obo.mjs';

const HEART = 'UBERON:0000948';
const LIMIT = 150;

function contentSet(file) {
  const { version, terms } = parseObo(readFileSync(file, 'utf8'));
  const selected = partsOf(terms, HEART, LIMIT);
  if (!version || selected[0]?.id !== HEART) throw new Error('This does not look like an Uberon file with the heart in it.');
  const chosen = new Set(selected.map((t) => t.id));

  const lessons = Object.fromEntries(selected.map((term) => {
    const aliases = new Map([term.id, ...term.synonyms].map((a) => [a.toLowerCase(), a]));
    aliases.delete(term.name.toLowerCase());
    return [term.id, {
      type: 'AnatomyStructure', name: term.name, aliases: [...aliases.values()].filter((a) => a.length <= 200).slice(0, 30),
      source: 'uberon', locator: term.id, summary: term.definition.slice(0, 2000), objectives: [],
      theory: [
        term.definition,
        `Source: Uberon ${term.id}, ${version}. Licensed CC BY 3.0. Definition copied unchanged. Uberon covers many animal species; check that a statement applies to humans.`,
      ],
    }];
  }));

  const relations = selected.flatMap((term) => [
    ...term.partOf.filter((p) => chosen.has(p)).map((p) => [term.id, 'PART_OF', p, 'uberon']),
    ...term.isA.filter((p) => chosen.has(p)).map((p) => [term.id, 'IS_A', p, 'uberon']),
  ]);

  return {
    version,
    reference: {
      type: 'Website', title: 'Uberon multi-species anatomy ontology (human-view subset)', publisher: 'Uberon / OBO Foundry',
      edition: version, url: 'http://purl.obolibrary.org/obo/uberon/subsets/human-view.obo',
      licenseName: 'CC BY 3.0', licenseUrl: 'https://creativecommons.org/licenses/by/3.0/',
      usageNotes: 'Names and definitions copied unchanged; attribute Uberon.',
      accessedOn: new Date().toISOString().slice(0, 10),
    },
    areas: [{
      specialty: { name: 'Anatomy (Uberon)', description: 'Heart structures imported from the Uberon ontology, in English. CC BY 3.0.' },
      curriculum: { 'Cardiovascular anatomy': { 'The heart': { 'Heart structures': selected.map((t) => t.id) } } },
    }],
    lessons, relations, quizzes: [],
  };
}

try {
  const file = process.argv[2];
  if (!file) throw new Error('Give the path to human-view.obo.');
  const set = contentSet(file);
  console.log(`Importing ${Object.keys(set.lessons).length} heart structures from ${set.version} into ${base}`);
  const { types, relationTypes } = await signIn();
  if (!relationTypes.IS_A) {
    relationTypes.IS_A = (await call('POST', '/graph/relation-types', {
      code: 'IS_A', label: 'is a', inverseLabel: 'has kind', description: 'The source is a kind of the target.',
      isSymmetric: false, colorToken: 'slate',
    })).data.id;
    count('relationship types');
  }
  const note = `Imported unchanged from Uberon (${set.version}), CC BY 3.0. Awaiting medical review.`;
  await load(set, { uberon: await ensureReference(set.reference) }, types, relationTypes, note);
  console.log('\nDone:', Object.keys(counts).length ? counts : 'everything was already there');
  console.log('Nothing is published. Learners see it only under Unreviewed material while that is switched on.');
} catch (error) {
  console.error(`\nImport stopped: ${error.message}`);
  process.exitCode = 1;
}
