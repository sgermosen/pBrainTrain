// Packs content/ for the game: only what it needs, without the sources.
//   node game/dev/bank.mjs [more-questions.json …]
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';

const root = new URL('../../content/', import.meta.url);
const read = (path) => JSON.parse(readFileSync(path, 'utf8'));
const files = readdirSync(new URL('questions/', root)).filter((f) => f.endsWith('.es.json'));
const questions = files.flatMap((file) => read(new URL(`questions/${file}`, root)).map((q) => ({ topic: file.split('.')[0], ...q })));
for (const extra of process.argv.slice(2)) questions.push(...read(extra));

const slim = ({ key, topic, difficulty, text, options, why, back, trap = topic === 'ingenio' ? 'trick' : null }) => ({ key, topic, difficulty, text, options, why, back, trap });
const line = (value) => JSON.stringify(value);
const list = (name, items) => `export const ${name} = [\n${items.map((item) => `  ${line(item)},`).join('\n')}\n];\n`;
const table = (name) => read(new URL(`tables/${name}.es.json`, root)).map(({ sources, validUntil, ...rest }) => rest);
const text = `// Written by game/dev/bank.mjs from content/. Do not edit.\n${list('QUESTIONS', questions.map(slim))}${list('CLAIMS', read(new URL('claims/es.json', root)))}${list('PAIRS', table('pairs'))}${list('ROCKS', table('rocks'))}`;
writeFileSync(new URL('../js/engine/content.js', import.meta.url), text);
const count = questions.reduce((all, q) => ({ ...all, [q.topic]: (all[q.topic] ?? 0) + 1 }), {});
console.log(`${questions.length} questions, ${Math.round(text.length / 1024)} KB`, count);
