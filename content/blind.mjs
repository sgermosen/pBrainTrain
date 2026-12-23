// A second person answers without seeing the solution: whatever they miss is wrong, ambiguous or badly written.
//   node content/blind.mjs sheet <flavour> [from] [count]    node content/blind.mjs grade <flavour> <answers.txt>
import { readFile } from 'node:fs/promises';
import { load } from './check.mjs';

const LETTERS = 'ABCD';
const [mode, flavor, file, count] = process.argv.slice(2);

/** The order depends only on the key, so the sheet and the grades agree. */
function order(key) {
  let seed = [...key].reduce((n, c) => (n * 31 + c.charCodeAt(0)) >>> 0, 7);
  const list = [0, 1, 2, 3];
  for (let i = 3; i > 0; i--) { seed = (seed * 1664525 + 1013904223) >>> 0; const j = Math.floor((seed / 2 ** 32) * (i + 1)); [list[i], list[j]] = [list[j], list[i]]; }
  return list;
}

const forms = (await load([flavor])).flatMap((q) => [{ key: q.key, text: q.text, options: q.options }, ...(q.back ? [{ key: `${q.key}/back`, ...q.back }] : [])]);
if (mode === 'sheet') {
  const from = Number(file) || 0;
  for (const f of forms.slice(from, from + (Number(count) || forms.length))) {
    console.log(`${f.key}\n  ${f.text}\n${order(f.key).map((i, n) => `  ${LETTERS[n]}) ${f.options[i]}`).join('\n')}`);
  }
} else if (mode === 'grade') {
  const answers = new Map((await readFile(file, 'utf8')).split(/\r?\n/).map((l) => l.match(/^\s*(\S+?):\s*([A-D])\b/)).filter(Boolean).map((m) => [m[1], m[2]]));
  let right = 0;
  for (const f of forms) {
    const given = answers.get(f.key);
    const answer = LETTERS[order(f.key).indexOf(0)];
    if (!given) console.log(`${f.key}: not answered`);
    else if (given === answer) right += 1;
    else console.log(`${f.key}: said ${given} (${f.options[order(f.key)[LETTERS.indexOf(given)]]}), the file says ${answer} (${f.options[0]}) | ${f.text}`);
  }
  console.log(`${right} of ${forms.length} agree`);
} else console.log('usage: blind.mjs sheet|grade <flavour> …');
