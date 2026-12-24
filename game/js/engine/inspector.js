// Don Soleno asks about what has just happened: what crossed the window or what the player has done. Never about
// something that did not happen, and never the same kind of question twice in a row.
import { pick, shuffled } from '../core/random.js';

const BALLOONS = { 'balloon-red': 'Rojo', 'balloon-blue': 'Azul', 'balloon-green': 'Verde', 'balloon-yellow': 'Amarillo' };
/** Questions answered before he comes. */
const AFTER = 3;

const PLANS = {
  colour(random) {
    const [seen] = shuffled(Object.keys(BALLOONS), random);
    return { shows: [{ step: 1, sight: seen }], ask: '¿De qué color era el globo que pasó?', right: BALLOONS[seen], options: Object.values(BALLOONS) };
  },
  first(random) {
    const [one, two] = shuffled(Object.keys(BALLOONS), random);
    return { shows: [{ step: 1, sight: one }, { step: 2, sight: two }], ask: 'Pasaron dos globos. ¿Cuál pasó primero?', right: BALLOONS[one], options: Object.values(BALLOONS) };
  },
  count(random) {
    const many = 1 + Math.floor(random() * 3);
    return { shows: shuffled(Object.keys(BALLOONS), random).slice(0, many).map((sight, step) => ({ step, sight })), ask: '¿Cuántos globos pasaron por la ventana?', right: String(many), options: ['1', '2', '3', '4'], fixed: true };
  },
  /** What the player did, not what they saw: it is filled in when he comes. */
  wagon: () => ({ shows: [], ask: '¿De qué tema fue el primer vagón que tocaste en esta estación?' }),
};

export function planVisit(random, last) {
  const kind = pick(Object.keys(PLANS).filter((k) => k !== last), random);
  const { options, fixed, ...plan } = PLANS[kind](random);
  return { kind, after: AFTER, asked: false, ...plan, options: options ? (fixed ? options : shuffled(options, random)) : null };
}

/** The player left and came back: what crossed the window before is not fair to ask. */
export const afterBreak = (visit) => (visit.asked || visit.kind === 'wagon' ? visit : { ...visit, kind: 'wagon', right: null, options: null, ...PLANS.wagon() });

/** @param taken topics of the wagons of this run, in order */
export function questionOf(visit, { taken, topics, names, random }) {
  if (visit.kind !== 'wagon') return visit;
  const others = shuffled(topics.filter((t) => t !== taken[0]), random).slice(0, 3);
  return { ...visit, right: names[taken[0]], options: shuffled([taken[0], ...others], random).map((t) => names[t]) };
}
