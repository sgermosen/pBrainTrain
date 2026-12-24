// What the player remembers. Pure functions: a miss leaves the fact in the hands of a rival, and the player
// takes it back by answering it on other days. Days are whole numbers, in the player's local time.
import { hash } from './random.js';

const WEEK = 7;
/** Some weeks later, one steel wagon in three is asked again by surprise. */
const CHECK_AFTER = 21;

/** About three times the usual reading speed: nobody has read the question that fast. */
export const isRushed = ({ elapsedMs, words, seen }) => elapsedMs < (700 + 75 * words) / (seen ? 2 : 1);

/** Five ways a mind fails, five rivals. */
export function rivalFor({ fact, trap = null, elapsedMs, words }) {
  if (fact?.known) return 'olvido';
  if (isRushed({ elapsedMs, words, seen: Boolean(fact) })) return 'prisa';
  if (trap === 'myth') return 'embuste';
  if (trap === 'trick') return 'despiste';
  return 'laguna';
}

/** Right at the first meeting: nothing to repair. With help nobody can tell, so it is asked again as if it were new. */
export const meet = (day, helped = false) => ({ known: !helped, day, rival: null, wins: 0, need: 0, missDay: null, dueDay: helped ? day + 1 : null, steelDay: null });

/** What everybody repeats is harder to let go: it takes three wins. Steel is for good, even if one day it slips. */
export const lose = (day, rival, before = null) => ({ known: false, day, rival, wins: 0, need: rival === 'embuste' ? 3 : 2, missDay: day, dueDay: day + 1, steelDay: before?.steelDay ?? null });

/** A rival brings it back today. */
export const isDue = (fact, day) => Boolean(fact?.rival) && fact.dueDay <= day;

/** It can be asked as something new. */
export const isNew = (fact, day) => !fact || (!fact.known && !fact.rival && fact.dueDay <= day);

/** Steel that has not been touched for weeks. */
export const isCheck = (key, fact, day) => Boolean(fact?.known && fact.steelDay) && !fact.checked && day >= fact.steelDay + CHECK_AFTER && hash(key) % 3 === 0;

/** A rematch won. The last win has to be a week after the miss: then the wagon turns to steel, and it is theirs. */
export function win(fact, day) {
  if (!isDue(fact, day)) return fact;
  const wins = Math.min(fact.wins + 1, fact.need);
  if (wins === fact.need && day >= fact.missDay + WEEK) return { ...fact, known: true, day, wins, rival: null, dueDay: null, steelDay: day };
  const last = wins >= fact.need - 1;
  return { ...fact, day, wins: Math.min(wins, fact.need - 1), dueDay: last ? Math.max(day + 2, fact.missDay + WEEK) : day + 2 };
}

/** A rematch lost takes one win away and nothing else. */
export const slip = (fact, day, rival) => ({ ...fact, day, rival, wins: Math.max(0, fact.wins - 1), dueDay: day + 1 });

/** What one answer leaves behind. Help repairs the ride, never the memory. Before its day a rematch cannot be won or lost, but whatever is missed comes back tomorrow. */
export function learn(fact, { right, helped = false, day, rival = null }) {
  if (!right) return !fact?.rival ? lose(day, rival, fact) : isDue(fact, day) ? slip(fact, day, rival) : { ...fact, rival, dueDay: day + 1 };
  if (!fact) return meet(day, helped);
  if (fact.rival) return helped ? { ...fact, day, dueDay: Math.max(fact.dueDay, day + 1) } : win(fact, day);
  if (helped) return fact.known ? { ...fact, day } : { ...fact, day, dueDay: day + 1 };
  return { ...fact, known: true, day, dueDay: null, ...(fact.steelDay && day >= fact.steelDay + CHECK_AFTER && { checked: true }) };
}
