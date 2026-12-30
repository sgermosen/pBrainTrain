// Format, lengths, repeats and giveaways of the question files. Errors stop the build; warnings are for the editor.
import { readFile, readdir } from 'node:fs/promises';
import { basename, join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { CONTENT } from './where.mjs';

const MAX = { text: 120, riddle: 160, option: 34, why: 190, claim: 62 };
const TRAPS = [null, 'myth', 'trick'];
const ABSOLUTE = /\b(siempre|nunca|jam[aá]s|todos|todas|ning[uú]n|ninguna|nadie|nada|solo|[uú]nic[oa]s?)\b/i;
const EMPTY_OPTIONS = /^(depende|todas|todos|ningun[oa] de|no se sabe|no se puede saber|es imposible)/i;
const INSULTS = /\b(coger\w*|conchas?|bichos?|zorras?|cueros?|pijas?|pollas?|cajetas?|pendej\w+|put[oa]s?|mierda|carajo)\b/i;
const SMALL = new Set('a al ante con cual cuales cuando cuanto cuantos cuantas como de del desde donde el ella en entre es esta este esto fue ha hay la las le lo los mas muy ni no o para pero por porque que quien se segun ser si sin sobre son su sus tan tiene tu un una uno unos y ya'.split(' '));

export const plain = (text) => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9 ]+/g, ' ').replace(/\s+/g, ' ').trim();
const words = (text) => new Set(plain(text).split(' ').filter((w) => w.length > 2 && !SMALL.has(w)));
const overlap = (a, b) => { const both = [...a].filter((w) => b.has(w)).length; return both / Math.max(1, Math.min(a.size, b.size)); };

export async function load(flavors = []) {
  if (!CONTENT) throw new Error('The questions are not here. content/README.md says where they go.');
  const folder = join(CONTENT, 'questions');
  const files = (await readdir(folder)).filter((f) => f.endsWith('.es.json')).filter((f) => !flavors.length || flavors.includes(basename(f, '.es.json')));
  const bank = [];
  for (const file of files) {
    const flavor = basename(file, '.es.json');
    for (const q of JSON.parse(await readFile(join(folder, file), 'utf8'))) bank.push({ flavor, ...q });
  }
  return bank;
}

export function check(bank) {
  const errors = [], warnings = [];
  const keys = new Set();
  const claims = new Map();
  for (const q of bank) {
    const bad = (what) => errors.push(`${q.flavor} ${q.key}: ${what}`);
    const odd = (what) => warnings.push(`${q.flavor} ${q.key}: ${what}`);
    if (!/^[a-z0-9]+(-[a-z0-9]+)+$/.test(q.key ?? '') || !q.key.startsWith(`${q.flavor}-`)) bad('key must be <flavour>-<words>, lower case ASCII');
    if (keys.has(q.key)) bad('repeated key');
    keys.add(q.key);
    if (!Number.isInteger(q.difficulty) || q.difficulty < 1 || q.difficulty > 5) bad('difficulty goes from 1 to 5');
    if (!q.why) bad('no why'); else if (q.why.length > MAX.why) bad(`why has ${q.why.length} characters (max ${MAX.why})`);
    if (/^(correcto|exacto|as[ií] es)/i.test(q.why ?? '')) bad('why begins like a teacher');
    if (!Array.isArray(q.countries) || q.countries.some((c) => !/^[A-Z]{2}$/.test(c))) bad('countries must be a list of ISO codes');
    if (!Array.isArray(q.sources) || q.sources.some((s) => !/^https:\/\/\S+$/.test(s))) bad('sources must be a list of https addresses');
    else if (q.flavor !== 'ingenio' && new Set(q.sources.map((s) => new URL(s).hostname.replace(/^www\./, ''))).size < 2) odd('fewer than two different sites as source');
    if (q.validUntil !== null && !/^\d{4}-\d\d-\d\d$/.test(q.validUntil ?? '')) bad('validUntil must be a date or null');
    if (q.back === undefined) bad('back is missing (use null)');
    if (!TRAPS.includes(q.trap ?? null)) bad('trap must be "myth", "trick" or null');
    if (q.claim) {
      const { truth, lie } = q.claim;
      for (const [name, text] of [['truth', truth], ['lie', lie]]) {
        if (!/^[«¡A-ZÁÉÍÓÚÑ0-9].*\.$/.test(text ?? '')) { bad(`claim: ${name} must be a sentence with its full stop`); continue; }
        if (text.length > MAX.claim) bad(`claim: ${name} has ${text.length} characters (max ${MAX.claim})`);
        if (claims.has(plain(text))) bad(`claim: the same ${name} as in ${claims.get(plain(text))}`);
        claims.set(plain(text), q.key);
      }
      if (truth && lie && Math.abs(truth.length - lie.length) > 12) odd('claim: one form is much longer than the other');
      if (ABSOLUTE.test(lie ?? '') !== ABSOLUTE.test(truth ?? '')) odd('claim: only one of the two says «siempre», «nunca», «solo»…');
    }
    for (const [form, name] of [[q, ''], [q.back, 'back ']]) {
      if (!form) continue;
      const limit = q.flavor === 'ingenio' ? MAX.riddle : MAX.text;
      if (!form.text) { bad(`${name}no text`); continue; }
      if (form.text.length > limit) bad(`${name}text has ${form.text.length} characters (max ${limit})`);
      else if (form.text.length > 90 && q.flavor !== 'ingenio') odd(`${name}text is long (${form.text.length})`);
      if (!/[?…:]/.test(form.text)) odd(`${name}text neither asks nor waits to be completed`);
      if (!Array.isArray(form.options) || form.options.length !== 4) { bad(`${name}needs four options`); continue; }
      if (new Set(form.options.map((o) => plain(o) || o)).size !== 4) bad(`${name}has repeated options`);
      const [right, ...wrong] = form.options;
      for (const o of form.options) {
        if (o.length > MAX.option) bad(`${name}option «${o}» has ${o.length} characters (max ${MAX.option})`);
        if (EMPTY_OPTIONS.test(o)) bad(`${name}filler option «${o}»`);
      }
      if (right.length > Math.max(...wrong.map((o) => o.length)) * 1.3 + 2) odd(`${name}the right option is clearly the longest`);
      const own = words(right);
      if (own.size && overlap(own, words(form.text)) === 1 && !wrong.some((o) => overlap(words(o), words(form.text)) === 1)) odd(`${name}the text gives the answer away`);
    }
    const all = JSON.stringify([q.text, q.options, q.why, q.back, q.claim]);
    if (/\\"|“|”/.test(all)) bad('use « » and not straight or curly quotes');
    if (/ {2}/.test(all)) bad('double space');
    if (INSULTS.test(all)) odd(`contains a word that insults somewhere: ${all.match(INSULTS)[0]}`);
  }
  const bags = bank.map((q) => words(`${q.text} ${q.options?.[0] ?? ''}`));
  for (let i = 0; i < bank.length; i++) for (let j = i + 1; j < bank.length; j++) {
    if (bags[i].size > 2 && bags[j].size > 2 && overlap(bags[i], bags[j]) >= 0.75) warnings.push(`${bank[i].key} and ${bank[j].key} look alike`);
  }
  return { errors, warnings };
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const bank = await load(process.argv.slice(2));
  const { errors, warnings } = check(bank);
  warnings.forEach((w) => console.log('warning ', w));
  errors.forEach((e) => console.log('ERROR   ', e));
  const count = (list, of) => Object.entries(list.reduce((m, q) => { m[of(q)] = (m[of(q)] ?? 0) + 1; return m; }, {})).map(([k, n]) => `${k} ${n}`).join(', ');
  const longest = bank.filter((q) => q.options[0].length > Math.max(...q.options.slice(1).map((o) => o.length))).length;
  console.log(`${bank.length} questions, ${bank.filter((q) => q.back).length} with a second form, ${errors.length} errors, ${warnings.length} warnings`);
  console.log(`flavours: ${count(bank, (q) => q.flavor)}`);
  console.log(`difficulty: ${count(bank, (q) => q.difficulty)}`);
  console.log(`claims of level 1 to 3: ${count(bank.filter((q) => q.claim && q.difficulty < 4), (q) => q.flavor) || 'none'}`);
  console.log(`myths: ${count(bank.filter((q) => q.trap === 'myth'), (q) => q.flavor) || 'none'}`);
  console.log(`local to a country: ${bank.filter((q) => q.countries.length).length}; Dominican: ${bank.filter((q) => q.countries.includes('DO')).length}`);
  console.log(`the right option is the longest in ${Math.round((longest / Math.max(1, bank.length)) * 100)} % (25 % would be chance)`);
  process.exitCode = errors.length ? 1 : 0;
}
