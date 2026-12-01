/** Reads the parts of an OBO ontology file that the anatomy import needs. The file is data and is never executed. */

const unescape = (value) => value.replace(/\\(.)/g, (_, c) => (c === 'n' ? ' ' : c));

export function parseObo(source) {
  const version = source.match(/^data-version: (.+)$/m)?.[1].trim();
  const terms = new Map();
  for (const block of source.split(/\r?\n\r?\n/)) {
    if (!block.startsWith('[Term]')) continue;
    const term = { synonyms: [], isA: [], partOf: [] };
    for (const line of block.split(/\r?\n/)) {
      let m;
      if ((m = line.match(/^id: (\S+)/))) term.id = m[1];
      else if ((m = line.match(/^name: (.+)/))) term.name = m[1].trim();
      else if ((m = line.match(/^def: "((?:[^"\\]|\\.)*)"/))) term.definition = unescape(m[1]).trim();
      else if ((m = line.match(/^synonym: "((?:[^"\\]|\\.)*)" EXACT/))) term.synonyms.push(unescape(m[1]).trim());
      else if ((m = line.match(/^is_a: (UBERON:\d+)/))) term.isA.push(m[1]);
      else if ((m = line.match(/^relationship: (?:part_of|BFO:0000050) (UBERON:\d+)/))) term.partOf.push(m[1]);
      else if (line === 'is_obsolete: true') term.obsolete = true;
    }
    if (term.id?.startsWith('UBERON:') && term.name && !term.obsolete) terms.set(term.id, term);
  }
  return { version, terms };
}

/**
 * The root and everything stated to be part of it or a kind of one of those, nearest first. Only terms with
 * a definition are kept, and at most `limit`; the search still passes through terms without one.
 */
export function partsOf(terms, rootId, limit) {
  const seen = new Set([rootId]);
  const selected = terms.get(rootId)?.definition ? [terms.get(rootId)] : [];
  let frontier = new Set([rootId]);
  while (frontier.size && selected.length < limit) {
    const next = [...terms.values()]
      .filter((t) => !seen.has(t.id) && [...t.partOf, ...t.isA].some((p) => frontier.has(p)))
      .sort((a, b) => a.id.localeCompare(b.id));
    next.forEach((t) => seen.add(t.id));
    selected.push(...next.filter((t) => t.definition).slice(0, limit - selected.length));
    frontier = new Set(next.map((t) => t.id));
  }
  return selected;
}
