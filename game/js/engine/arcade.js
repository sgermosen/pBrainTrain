// What the stations without a yard ask: comparisons, rocks, sums and Don Embuste's claims.
// Pure functions of their tables and a random source.
import { pick, shuffled } from '../core/random.js';

const count = new Intl.NumberFormat('en-US', { maximumFractionDigits: 3 });
/** A row may bring its own words for what is shown after answering: a date, for example. */
const label = ([, value, words], unit) => words ?? (unit === 'año' ? String(value) : unit === '°' ? `${Math.abs(value).toFixed(0)}° ${value >= 0 ? 'norte' : 'sur'}` : `${count.format(value)} ${unit}`);

/** Every pair of rows whose difference nobody can argue with. */
function clearPairs({ rows, gap, apart }) {
  const found = [];
  rows.forEach((a, i) => rows.slice(i + 1).forEach((b) => {
    const wide = gap ? Math.max(a[1], b[1]) / Math.min(a[1], b[1]) >= gap : Math.abs(a[1] - b[1]) >= apart;
    if (wide) found.push([a, b]);
  }));
  return found;
}

/** Three rounds of comparisons. Within a round the question does not change, so the eyes stay on the answers. */
export function pairsFor(tables, random, { rounds = 3, each = 12 } = {}) {
  return shuffled(tables, random).slice(0, rounds).flatMap((table) => {
    const used = new Map();
    const fresh = [];
    for (const pair of shuffled(clearPairs(table), random)) {
      if (fresh.length === each) break;
      if (pair.some(([name]) => (used.get(name) ?? 0) >= 3)) continue;
      pair.forEach(([name]) => used.set(name, (used.get(name) ?? 0) + 1));
      const [left, right] = shuffled(pair, random);
      const first = table.least ? left[1] < right[1] : left[1] > right[1];
      fresh.push({ ask: table.ask, options: [left[0], right[0]], notes: [left, right].map((row) => label(row, table.unit)), values: table.gap ? [left[1], right[1]] : null, right: first ? 0 : 1 });
    }
    return fresh;
  });
}

export function rocksFor(sets, random, waves) {
  const some = (texts, count, hit, notes) => shuffled(texts, random).slice(0, count).map((text) => ({ text, hit, note: notes?.[text] ?? null }));
  return shuffled(sets, random).slice(0, waves).map(({ ask, yes, no, notes }, wave) => ({
    ask, rocks: shuffled([...some(yes, 4, true, notes), ...some(no, 2 + Math.min(wave, 1), false, notes)], random),
  }));
}

const GOODS = [['mango', 'mangos'], ['coco', 'cocos'], ['arepa', 'arepas'], ['helado', 'helados'], ['guineo', 'guineos'], ['jugo', 'jugos']];

/** The shop counter: the sums of every day, a bit harder every four customers. */
export function tillFor(random, customers = 30) {
  const between = (min, max) => min + Math.floor(random() * (max - min + 1));
  const kinds = [
    () => { const n = between(2, 4); const price = between(2, 6) * 5; return [`${n} ${pick(GOODS, random)[1]} a $${price}`, n * price]; },
    () => { const [a, b] = [between(3, 9) * 5, between(3, 9) * 5]; const [x, y] = shuffled(GOODS, random); return [`Un ${x[0]} de $${a} y un ${y[0]} de $${b}`.replace(/Un (arepa)/, 'Una $1').replace(/un (arepa)/, 'una $1'), a + b]; },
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
 * The next thing Don Embuste says: one claim, or four with a single lie in every fourth turn. A lie that was
 * already heard comes back as the truth; only when there are no new ones left he repeats the oldest.
 * @param heard keys of the lies the player has heard, oldest first
 * @param used keys of the claims of this fight
 */
export function claimsFor(claims, random, { big, heard, used }) {
  const fresh = shuffled(claims.filter((c) => !used.includes(c.key)), random);
  const unheard = fresh.filter((c) => !heard.includes(c.key));
  const say = (claim, lie) => ({ key: claim.key, text: lie ? claim.lie : claim.truth, lie, why: claim.why });
  if (!big && (!unheard.length || random() >= 0.55)) return [say(fresh[0], false)];
  const liar = unheard[0] ?? fresh.reduce((old, c) => (heard.indexOf(c.key) < heard.indexOf(old.key) ? c : old));
  return big ? shuffled([say(liar, true), ...fresh.filter((c) => c !== liar).slice(0, 3).map((c) => say(c, false))], random) : [say(liar, true)];
}
