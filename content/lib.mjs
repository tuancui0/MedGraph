/** Talks to the public API and loads a content set, leaving everything submitted for review. */
import { createInterface } from 'node:readline';
import { Writable } from 'node:stream';

export const base = (process.env.BASE_URL ?? 'http://localhost:8080').replace(/\/$/, '');
export const counts = {};
export const count = (what) => { counts[what] = (counts[what] ?? 0) + 1; };
let token;

export async function ask(question, hidden = false) {
  let muted = false;
  const output = new Writable({ write(chunk, _, done) { if (!muted) process.stdout.write(chunk); done(); } });
  const reader = createInterface({ input: process.stdin, output, terminal: process.stdin.isTTY });
  const answer = new Promise((resolve) => reader.question(question, resolve));
  muted = hidden;
  const value = await answer;
  reader.close();
  if (hidden) process.stdout.write('\n');
  return value;
}

export async function call(method, path, body, etag, as = token) {
  for (let attempt = 0; ; attempt++) {
    const response = await fetch(`${base}/api/v1${path}`, {
      method,
      headers: {
        'X-MedGraph-Client': 'web', Origin: base,
        ...(as && { Authorization: `Bearer ${as}` }),
        ...(body && { 'Content-Type': 'application/json' }),
        ...(etag && { 'If-Match': etag }),
      },
      body: body && JSON.stringify(body),
    });
    if (response.status === 429 && attempt < 5) {
      const seconds = Number(response.headers.get('retry-after') ?? 10);
      console.log(`Rate limited; waiting ${seconds} s`);
      await new Promise((r) => setTimeout(r, seconds * 1000));
      continue;
    }
    const text = await response.text();
    const data = text ? JSON.parse(text) : null;
    if (!response.ok) {
      const error = new Error(`${method} ${path} → ${response.status} ${data?.code ?? ''} ${data?.detail ?? data?.title ?? ''} ${JSON.stringify(data?.errors ?? '')}`);
      error.code = data?.code;
      throw error;
    }
    return { data, etag: response.headers.get('etag') };
  }
}

export const login = async (email, password) =>
  (await call('POST', '/auth/login', { email, password }, undefined, null)).data;

/** Signs in the account the content is created with, asking for anything not in the environment. */
export async function signIn() {
  const email = process.env.MEDGRAPH_EMAIL ?? await ask('Admin email: ');
  const password = process.env.MEDGRAPH_PASSWORD ?? await ask('Password (hidden): ', true);
  const session = await login(email, password);
  token = session.accessToken;
  const types = Object.fromEntries((await call('GET', '/knowledge-types')).data.map((t) => [t.code, t.id]));
  const relationTypes = Object.fromEntries((await call('GET', '/graph/relation-types')).data.map((t) => [t.code, t.id]));
  return { types, relationTypes, me: session.user.id };
}

/** Looks through every page of a list for an exact match. */
export async function find(path, match) {
  for (let page = 1; ; page++) {
    const { data } = await call('GET', `${path}${path.includes('?') ? '&' : '?'}page=${page}&pageSize=100`);
    const hit = data.items.find(match);
    if (hit || page >= data.totalPages) return hit;
  }
}

async function ensure(path, name, body, what) {
  const query = body.specialtyId ?? body.subjectId ?? body.chapterId;
  const existing = await find(`/${path}${query ? `?parentId=${query}` : ''}`, (x) => x.name === name);
  if (existing) return existing.id;
  count(what);
  return (await call('POST', `/${path}`, body)).data.id;
}

export async function ensureReference(source) {
  const existing = await find(`/references?q=${encodeURIComponent(source.title.slice(0, 100))}`, (x) => x.title === source.title);
  if (existing) return existing.id;
  count('references');
  return (await call('POST', '/references', source)).data.id;
}

const text = (value) => ({ type: 'text', text: value });
const paragraph = (value) => ({ type: 'paragraph', content: [text(value)] });
const document = (blocks) => ({
  type: 'doc',
  content: blocks.map((block) =>
    typeof block === 'string' ? paragraph(block)
      : Array.isArray(block) ? { type: 'bulletList', content: block.map((item) => ({ type: 'listItem', content: [paragraph(item)] })) }
        : { type: 'heading', attrs: { level: 2 }, content: [text(block.h)] }),
});

async function ensureLesson(lesson, typeId, specialtyId, citation, note) {
  let row = await find(`/knowledge/manage?q=${encodeURIComponent(lesson.name)}`, (x) => x.name === lesson.name);
  if (!row) {
    row = (await call('POST', '/knowledge', {
      typeId, name: lesson.name, aliases: lesson.aliases, specialtyIds: [specialtyId], primarySpecialtyId: specialtyId,
    })).data;
    count('lessons');
  }
  const { data: item } = await call('GET', `/knowledge/${row.id}/manage`);
  const path = `/knowledge/${item.id}/versions/${item.latestVersion.id}`;
  let version = await call('GET', path);
  // Only finish a version this script left half done; never overwrite reviewed or edited work.
  if (version.data.status !== 'Draft' || version.data.reviews.length || version.data.references.length) return item.id;
  version = await call('PUT', path, {
    title: lesson.name, summary: lesson.summary, changeNote: note,
    content: {
      learningObjectives: lesson.objectives.map((t) => ({ text: t })),
      mainTheory: document(lesson.theory), keyConcepts: [],
    },
  }, version.etag);
  version = await call('PUT', `${path}/references`, { references: [citation] }, version.etag);
  await call('POST', `${path}/submit`, undefined, version.etag);
  count('lessons submitted');
  return item.id;
}

/** A question is either [lesson, prompt, explanation, right, ...wrong] or a full object with a type. */
function toRequest(question, ids) {
  if (!Array.isArray(question)) {
    const { lesson, ...rest } = question;
    return { points: 1, ...rest, knowledgeItemId: ids[lesson] };
  }
  const [lesson, prompt, explanation, right, ...wrong] = question;
  return {
    type: 'SingleChoice', prompt, explanation, points: 1, knowledgeItemId: ids[lesson],
    options: [{ text: right, isCorrect: true }, ...wrong.map((t) => ({ text: t, isCorrect: false }))],
  };
}

export async function load(set, referenceIds, types, relationTypes, note) {
  const ids = {};
  const topics = {};
  for (const area of set.areas) {
    const specialtyId = await ensure('specialties', area.specialty.name, area.specialty, 'specialties');
    const mine = Object.values(area.curriculum).flatMap((chapters) => Object.values(chapters).flatMap((t) => Object.values(t))).flat();
    for (const key of mine) {
      const lesson = set.lessons[key];
      const citation = { referenceId: referenceIds[lesson.source ?? 'demo'], locator: lesson.locator };
      ids[key] = await ensureLesson(lesson, types[lesson.type], specialtyId, citation, note);
      console.log(`  ${lesson.name}`);
    }
    for (const [subject, chapters] of Object.entries(area.curriculum)) {
      const subjectId = await ensure('subjects', subject, { specialtyId, name: subject }, 'subjects');
      for (const [chapter, inside] of Object.entries(chapters)) {
        const chapterId = await ensure('chapters', chapter, { subjectId, name: chapter }, 'chapters');
        for (const [topic, keys] of Object.entries(inside)) {
          topics[topic] = await ensure('topics', topic, { chapterId, name: topic }, 'topics');
          const current = await call('GET', `/topics/${topics[topic]}`);
          const present = current.data.entries ?? current.data.lessons; // entries include unpublished lessons
          if (!present.length) {
            await call('PUT', `/topics/${topics[topic]}/knowledge`, { knowledgeItemIds: keys.map((k) => ids[k]) }, current.etag);
          }
        }
      }
    }
  }

  for (const [from, code, to, source, certainty = 'Established'] of set.relations) {
    const request = {
      sourceItemId: ids[from], targetItemId: ids[to], relationTypeId: relationTypes[code], certainty,
      references: [{ referenceId: referenceIds[source ?? 'demo'] }],
      evidenceNote: note,
    };
    let relation;
    try {
      relation = await call('POST', '/graph/relations', request);
      count('relationships');
    } catch (error) {
      if (error.code !== 'duplicate_relation') throw error;
      continue;
    }
    await call('POST', `/graph/relations/${relation.data.relation.id}/submit`, undefined, relation.etag);
  }

  for (const quiz of set.quizzes) {
    const row = await find('/quizzes/manage', (x) => x.title === quiz.title);
    if (row && (row.status !== 'Draft' || row.questionCount)) continue;
    const id = row?.id ?? (await call('POST', '/quizzes', {
      title: quiz.title, description: note.slice(0, 2000), topicId: topics[quiz.topic], passScorePercent: 70,
      shuffleQuestions: true, shuffleOptions: true,
    })).data.id;
    const current = await call('GET', `/quizzes/${id}/manage`);
    const saved = await call('PUT', `/quizzes/${id}/questions`, {
      questions: quiz.questions.map((question) => toRequest(question, ids)),
    }, current.etag);
    await call('POST', `/quizzes/${id}/submit`, undefined, saved.etag);
    count('quizzes submitted');
  }
  return ids;
}
