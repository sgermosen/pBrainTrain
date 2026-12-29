// Packs content/ for the game: only what it needs, without the sources.
//   node game/dev/bank.mjs [more-questions.json …]
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { writeDays } from './calendar.mjs';
import { tagsOf } from '../js/engine/dare.js';

const root = new URL('../../content/', import.meta.url);
const read = (path) => JSON.parse(readFileSync(path, 'utf8'));
const files = readdirSync(new URL('questions/', root)).filter((f) => f.endsWith('.es.json'));
const questions = files.flatMap((file) => read(new URL(`questions/${file}`, root)).map((q) => ({ topic: file.split('.')[0], ...q })));
for (const extra of process.argv.slice(2)) questions.push(...read(extra));

/** The final boss needs plenty to say about what anybody may have met. */
const said = questions.filter((q) => q.claim && q.difficulty < 4).length;
if (said < 160) throw new Error(`Only ${said} easy questions have a claim: Don Embuste needs 160.`);

/** The express of the days to come, written down so that every version of the game asks the same. */
const book = new URL('daily.es.json', root);
const express = writeDays(existsSync(book) ? read(book) : null, questions, new Date());
writeFileSync(book, `{\n  "from": ${JSON.stringify(express.from)},\n  "days": [\n${express.days.map((keys) => `    ${JSON.stringify(keys)}`).join(',\n')}\n  ]\n}\n`);

const slim = ({ key, topic, difficulty, text, options, why, back, trap, claim }) => ({ key, topic, difficulty, text, options, why, back, ...(trap && { trap }), ...(claim && { claim }) });
const line = (value) => JSON.stringify(value);
const list = (name, items) => `export const ${name} = [\n${items.map((item) => `  ${line(item)},`).join('\n')}\n];\n`;
const table = (name) => read(new URL(`tables/${name}.es.json`, root)).map(({ sources, validUntil, ...rest }) => rest);
const text = `// Written by game/dev/bank.mjs from content/. Do not edit.\n${list('QUESTIONS', questions.map(slim))}${list('PAIRS', table('pairs'))}${list('ROCKS', table('rocks'))}${list('HALVES', table('halves'))}export const EXPRESS = ${line({ from: Date.parse(express.from) / 86400000, days: express.days.map(tagsOf) })};\n`;
writeFileSync(new URL('../js/engine/content.js', import.meta.url), text);
const count = questions.reduce((all, q) => ({ ...all, [q.topic]: (all[q.topic] ?? 0) + 1 }), {});
console.log(`${questions.length} questions, ${Math.round(text.length / 1024)} KB, ${express.days.length} days of the express from ${express.from}`, count);
