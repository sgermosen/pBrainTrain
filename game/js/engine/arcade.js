// What the stations without a yard ask: comparisons, rocks, sums and what Don Embuste says.
// Pure functions of their tables and a random source.
import { pick, shuffled } from '../core/random.js';

const count = new Intl.NumberFormat('en-US', { maximumFractionDigits: 3, useGrouping: 'min2' });
/** A row may bring its own words for what is shown after answering: a date, for example. */
const label = ([, value, words], unit) => words ?? (unit === 'año' ? String(value) : unit === '°' ? `${Math.abs(value).toFixed(0)}° ${value >= 0 ? 'norte' : 'sur'}` : `${count.format(value)} ${unit}`);

/** Every pair of rows whose difference nobody can argue with, the most evident first. */
function clearPairs({ rows, gap, apart }) {
  const width = gap ? (a, b) => Math.max(a, b) / Math.min(a, b) : (a, b) => Math.abs(a - b);
  const all = rows.flatMap((a, i) => rows.slice(i + 1).map((b) => ({ pair: [a, b], wide: width(a[1], b[1]) })));
  return all.filter(({ wide }) => wide >= (gap ?? apart)).sort((x, y) => y.wide - x.wide).map(({ pair }) => pair);
}

/** Rounds of comparisons. Within a round the question does not change, so the eyes stay on the answers, and every pair is closer than the one before. */
export function pairsFor(tables, random, { rounds = 5, each = 7 } = {}) {
  return shuffled(tables, random).slice(0, rounds).flatMap((table) => {
    const pairs = clearPairs(table);
    const [taken, seen] = [new Set(), new Map()];
    const rare = (pair) => pair.every(([name]) => (seen.get(name) ?? 0) < 2);
    return Array.from({ length: each }, (_, i) => {
      const step = pairs.slice(Math.floor((i / each) * pairs.length), Math.ceil(((i + 1) / each) * pairs.length));
      const free = step.filter((one) => !taken.has(one));
      const pair = pick(free.filter(rare).length ? free.filter(rare) : free, random);
      taken.add(pair);
      pair.forEach(([name]) => seen.set(name, (seen.get(name) ?? 0) + 1));
      const [left, right] = shuffled(pair, random);
      const first = table.least ? left[1] < right[1] : left[1] > right[1];
      return { ask: table.ask, options: [left[0], right[0]], notes: [left, right].map((row) => label(row, table.unit)), values: table.gap ? [left[1], right[1]] : null, right: first ? 0 : 1 };
    });
  });
}

export function rocksFor(sets, random, waves) {
  const some = (texts, count, hit, notes) => shuffled(texts, random).slice(0, count).map((text) => ({ text, hit, note: notes?.[text] ?? null }));
  return shuffled(sets, random).slice(0, waves).map(({ ask, yes, no, notes }, wave) => ({
    ask, rocks: shuffled([...some(yes, 4, true, notes), ...some(no, 2 + Math.min(wave, 1), false, notes)], random),
  }));
}

const GOODS = [['un mango', 'mangos'], ['un coco', 'cocos'], ['una arepa', 'arepas'], ['un helado', 'helados'], ['una piña', 'piñas'], ['un jugo', 'jugos']];
const capital = (text) => text[0].toUpperCase() + text.slice(1);

/** The shop counter: the sums of every day, a bit harder every four customers. */
export function tillFor(random, customers = 30) {
  const between = (min, max) => min + Math.floor(random() * (max - min + 1));
  const kinds = [
    () => { const n = between(2, 4); const price = between(2, 6) * 5; return [`${n} ${pick(GOODS, random)[1]} de $${price}`, n * price]; },
    () => { const [a, b] = [between(3, 9) * 5, between(3, 9) * 5]; const [x, y] = shuffled(GOODS, random); return [`${capital(x[0])} de $${a} y ${y[0]} de $${b}`, a + b]; },
    () => { const paid = pick([50, 100], random); const cost = between(3, paid / 5 - 2) * 5; return [`Cuesta $${cost} y paga con $${paid}. ¿Cuánto le devuelves?`, paid - cost]; },
    () => { const n = between(2, 5); const each = between(4, 15); return [`$${n * each} entre ${n} amigos`, each]; },
    () => { const price = between(3, 12) * 20; return [`$${price} con la mitad de descuento`, price / 2]; },
  ];
  return Array.from({ length: customers }, (_, i) => {
    const [text, right] = pick(kinds.slice(0, 2 + Math.min(3, Math.floor(i / 4))), random)();
    const near = shuffled([right + 5, right - 5, right + 10, right - 10, right * 2, right + 1, right - 1].filter((n) => n > 0 && n !== right), random);
    const options = shuffled([right, ...new Set(near)].slice(0, 3), random);
    return { text, options: options.map((n) => `$${n}`), right: options.indexOf(right) };
  });
}

/**
 * The next thing Don Embuste says: one claim, or four with a single lie in every fourth turn. The claims with the
 * lowest rank come first. A lie that was already heard is not said again while there is another.
 * @param rank (key) => number
 * @param heard keys of the lies the player has heard, oldest first
 * @param used keys of the claims of this fight
 */
export function claimsFor(questions, random, { big, rank, heard, used }) {
  const ready = shuffled(questions.filter((q) => !used.includes(q.key)), random).sort((a, b) => rank(a.key) - rank(b.key));
  const say = ({ key, claim }, lie) => ({ key, lie, text: lie ? claim.lie : claim.truth });
  if (!big && random() >= 0.55) return [say(ready[0], false)];
  const liar = ready.find((q) => !heard.includes(q.key)) ?? ready.reduce((old, q) => (heard.indexOf(q.key) < heard.indexOf(old.key) ? q : old));
  return big ? shuffled([say(liar, true), ...ready.filter((q) => q !== liar).slice(0, 3).map((q) => say(q, false))], random) : [say(liar, true)];
}
