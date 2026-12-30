// Packs the questions for the game in js/engine/content.js, which git ignores: only what it needs, without the sources.
//   node game/dev/bank.mjs [more-questions.json …]   the real ones, and writes the days that are missing in their calendar.
//                                                    Where they are not (content/where.mjs), made-up ones
//   node game/dev/bank.mjs --made-up                 made-up ones, also where the real ones are
//   node game/dev/bank.mjs --if-missing              only if nothing is packed yet
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { CONTENT } from '../../content/where.mjs';
import { tagsOf } from '../js/engine/dare.js';
import { writeDays } from './calendar.mjs';

const PACKED = fileURLToPath(new URL('../js/engine/content.js', import.meta.url));
const read = (path) => JSON.parse(readFileSync(path, 'utf8'));

function real(folder) {
  const files = readdirSync(join(folder, 'questions')).filter((f) => f.endsWith('.es.json'));
  const book = join(folder, 'daily.es.json');
  return {
    questions: files.flatMap((file) => read(join(folder, 'questions', file)).map((q) => ({ topic: file.split('.')[0], ...q }))),
    tables: Object.fromEntries(['pairs', 'rocks', 'halves'].map((name) => [name, read(join(folder, 'tables', `${name}.es.json`))])),
    book: existsSync(book) ? read(book) : null,
  };
}

const slim = ({ key, topic, difficulty, text, options, why, back, trap, claim }) => ({ key, topic, difficulty, text, options, why, back, ...(trap && { trap }), ...(claim && { claim }) });
const line = (value) => JSON.stringify(value);
const list = (name, items) => `export const ${name} = [\n${items.map((item) => `  ${line(item)},`).join('\n')}\n];\n`;

function write({ questions, tables, book }, from) {
  const table = (name) => tables[name].map(({ sources, validUntil, ...rest }) => rest);
  return `// Written by game/dev/bank.mjs from ${from}. Do not edit.\n${list('QUESTIONS', questions.map(slim))}${list('PAIRS', table('pairs'))}${list('ROCKS', table('rocks'))}${list('HALVES', table('halves'))}export const EXPRESS = ${line({ from: Date.parse(book.from) / 86400000, days: book.days.map(tagsOf) })};\n`;
}

/** Whether what is packed is what the real questions say now, neither made up nor old. */
export function isCurrent() {
  const bank = CONTENT && real(CONTENT);
  return Boolean(bank?.book) && existsSync(PACKED) && readFileSync(PACKED, 'utf8') === write(bank, 'content/');
}

/** @returns what it did, in one line */
export async function pack({ isMadeUp = !CONTENT, extra = [] } = {}) {
  const bank = isMadeUp ? (await import('../../content/made-up.mjs')).madeUp : real(CONTENT);
  for (const file of extra) bank.questions.push(...read(file));

  /** The final boss needs plenty to say about what anybody may have met. */
  const said = bank.questions.filter((q) => q.claim && q.difficulty < 4).length;
  if (said < 160) throw new Error(`Only ${said} easy questions have a claim: Don Embuste needs 160.`);

  /** The express of the days to come, written down so that every version of the game asks the same. */
  bank.book = writeDays(bank.book, bank.questions, bank.today ?? new Date());
  const { from, days } = bank.book;
  if (!isMadeUp) writeFileSync(join(CONTENT, 'daily.es.json'), `{\n  "from": ${line(from)},\n  "days": [\n${days.map((keys) => `    ${line(keys)}`).join(',\n')}\n  ]\n}\n`);

  const text = write(bank, isMadeUp ? 'content/made-up.mjs' : 'content/');
  writeFileSync(PACKED, text);
  const count = Object.entries(Object.groupBy(bank.questions, (q) => q.topic)).map(([topic, some]) => `${topic} ${some.length}`).join(', ');
  return `${bank.questions.length} ${isMadeUp ? 'MADE-UP questions (content/README.md says where the real ones are)' : 'questions'}, ${Math.round(text.length / 1024)} KB, ${days.length} days of the express from ${from}: ${count}`;
}

export const packIfMissing = async () => (existsSync(PACKED) ? null : pack());

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const args = process.argv.slice(2);
  const said = args.includes('--if-missing') ? await packIfMissing() : await pack({ ...args.includes('--made-up') && { isMadeUp: true }, extra: args.filter((arg) => !arg.startsWith('--')) });
  if (said) console.log(said);
}
