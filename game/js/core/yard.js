// Rules of the yard. Pure functions over plain data, so the engine, the tests and the bots all play the same game.

export const TOPICS = {
  S: 'sabor', M: 'musica', D: 'deporte', W: 'mundo', P: 'palabras', I: 'ingenio', C: 'ciencia', H: 'historia', V: 'pantalla',
};

/** How many other questions a missed wagon stays away. */
export const AWAY = 2;
const GOLD = 3;

/** A wagon in shorthand: the letter of its topic and its marks. 2 = double, g = carries a chest. */
export const wagonOf = (code, id) => ({ id, topic: TOPICS[code[0]], double: code.includes('2'), chest: code.includes('g') });

/** What a station asks for, one slot per piece: { musica: 3, any: 2, gold: 1, chest: 2 }. */
export const orderOf = (need) => Object.entries(need).flatMap(([kind, count]) => Array.from({ length: count }, () => ({ kind, full: false })));

export function openYard({ lanes, coal, spare, need }, extraCoal = 0) {
  let id = 0;
  return {
    step: 0, coal: coal + extraCoal, spare, combo: 0, missed: 0, saved: false, order: orderOf(need), train: [], away: [],
    lanes: lanes.map((lane) => lane.split(' ').map((code) => wagonOf(code, id++))), nextId: id,
  };
}

/** How many equal wagons are waiting at the tail for a third one. */
export function chain(train) {
  const [last, before] = [train.at(-1), train.at(-2)];
  if (!last || last.gold) return 0;
  return before && !before.gold && before.topic === last.topic ? 2 : 1;
}

export const isComplete = ({ order }) => order.every((slot) => slot.full);

/** Right answers still needed, at best. */
export function missing({ order, train }) {
  const open = (test) => order.filter((slot) => !slot.full && test(slot.kind)).length;
  const gold = open((kind) => kind === 'gold');
  const wagons = open((kind) => kind !== 'gold' && kind !== 'chest');
  return Math.max(wagons, gold ? gold * GOLD - chain(train) : 0) + open((kind) => kind === 'chest');
}

/** The first slot that takes any of these kinds, filled. */
function fill(order, ...kinds) {
  for (const kind of kinds) {
    const i = order.findIndex((slot) => slot.kind === kind && !slot.full);
    if (i >= 0) return order.map((slot, j) => (j === i ? { ...slot, full: true } : slot));
  }
  return order;
}

/**
 * Couples one wagon. Three of the same topic in a row melt into a golden one, which gives back one coal. A joker
 * takes the topic of the wagon in front of it, so it never breaks a chain.
 */
function couple(yard, wagon) {
  const topic = wagon.wild && chain(yard.train) ? yard.train.at(-1).topic : wagon.topic;
  yard.order = fill(yard.order, wagon.topic, 'any', ...(wagon.wild ? Object.values(TOPICS) : []));
  yard.train = [...yard.train, { topic, gold: false }];
  const tail = yard.train.slice(-GOLD);
  if (tail.length < GOLD || tail.some((w) => w.gold || w.topic !== topic)) return;
  yard.train = [...yard.train.slice(0, -GOLD), { topic, gold: true }];
  yard.order = fill(yard.order, 'gold');
  yard.coal += 1;
}

/**
 * The front wagon of a siding has been answered. A wagon taken back from a rival on another day is the best piece
 * of the yard: it burns no coal (`free`) and fits in any place of the order (`wild`).
 * @param options.refill makes a new wagon for the end of a siding; without it the sidings run out
 * @param options.returns whether a missed wagon comes back
 */
export function take(yard, lane, right, { refill = null, returns = true, rival = null } = {}) {
  const wagon = yard.lanes[lane][0];
  const next = { ...yard, step: yard.step + 1, coal: yard.coal - 1, combo: right ? yard.combo + 1 : 0, lanes: yard.lanes.map((l, i) => (i === lane ? l.slice(1) : [...l])) };
  const waiting = yard.away.map((a) => ({ ...a, turns: a.turns - 1 }));
  if (right) {
    if (wagon.chest) next.order = fill(next.order, 'chest');
    if (wagon.free) next.coal += 1;
    for (let i = 0; i < (wagon.double ? 2 : 1); i++) couple(next, wagon);
  } else {
    next.missed += 1;
    if (returns) waiting.push({ lane, turns: AWAY, wagon: { ...wagon, rival: rival ?? wagon.rival, again: true, free: false, wild: false } });
  }
  if (refill) for (const l of next.lanes) while (l.length < 3) l.push(refill(next.nextId++));
  for (const back of waiting.filter((a) => a.turns <= 0)) next.lanes[back.lane].unshift(back.wagon);
  next.away = waiting.filter((a) => a.turns > 0);
  return next;
}

/** Sends the front wagon of a siding to its end. It costs no coal. */
export const shunt = (yard, lane) => ({ ...yard, lanes: yard.lanes.map((l, i) => (i === lane ? [...l.slice(1), l[0]] : l)) });

/**
 * 'on', 'won', 'lost', or 'last': out of coal, exactly one piece short and something missed on the way.
 * Then the player gets one more chance with a question they have just learned.
 */
export function standing(yard) {
  if (isComplete(yard)) return 'won';
  if (yard.coal > 0) return 'on';
  return !yard.saved && yard.missed > 0 && missing(yard) === 1 ? 'last' : 'lost';
}

/**
 * Whether the best luck could still save the ride: every answer right, every wagon useful, gold whenever three fit
 * and the last chance at the end. @param each wagons that one question can load: two where there are doubles
 */
export function inReach(yard, each = 1) {
  let coal = yard.coal + yard.lanes.flat().filter((w) => w.free).length;
  let [links, pieces] = [chain(yard.train), missing(yard)];
  while (coal > 0 && pieces > 0) {
    coal -= 1;
    pieces -= each;
    links += each;
    if (links >= GOLD) { links -= GOLD; coal += 1; }
  }
  return pieces <= (yard.missed && !yard.saved ? 1 : 0);
}

/** Every wasted coal costs a star and a golden wagon gives one back. The last chance is worth one star. */
export const starsFor = ({ coal, spare, saved }) => (saved ? 1 : coal >= spare ? 3 : coal >= spare - 1 ? 2 : 1);

/** Fewest questions of a flawless run: the coal of a station is this plus its spare. */
export function perfectRun(level, limit = 9) {
  let layer = [openYard({ ...level, coal: 99 })];
  for (let questions = 1; questions <= limit; questions++) {
    const next = [];
    for (const yard of layer) {
      for (let lane = 0; lane < yard.lanes.length; lane++) {
        if (!yard.lanes[lane].length) continue;
        const after = take(yard, lane, true);
        if (isComplete(after)) return questions;
        next.push(after);
      }
    }
    layer = next.length > 4000 ? next.sort((a, b) => missing(a) - missing(b)).slice(0, 4000) : next;
  }
  return Infinity;
}

/** The coal that would be left without one more miss, with the wagons in sight and the ones on their way back; null if they are not enough to finish. */
export function coalAtBest(yard, sight = 3) {
  let layer = [{ ...yard, lanes: yard.lanes.map((lane) => lane.slice(0, sight)) }];
  while (layer.length) {
    const next = new Map();
    let best = null;
    for (const from of layer) {
      for (let lane = 0; lane < from.lanes.length; lane++) {
        if (!from.lanes[lane].length) continue;
        const after = take(from, lane, true);
        if (isComplete(after)) { best = Math.max(best ?? 0, after.coal); continue; }
        if (after.coal < 1) continue;
        // Ways that leave the same wagons, the same tail and the same order are one: the one with more coal.
        const tail = after.train.slice(-2).map((w) => (w.gold ? 'gold' : w.topic));
        const key = [after.lanes.map((l) => l.map((w) => w.id)).join('/'), tail, after.order.map((s) => Number(s.full))].join(';');
        if (!(next.get(key)?.coal >= after.coal)) next.set(key, after);
      }
    }
    if (best !== null) return best;
    layer = [...next.values()];
  }
  return null;
}
