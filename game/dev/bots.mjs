// Plays the yards with bots. They chose the boards (dev/boards.mjs) and they guard them (test/world.test.js).
//   node game/dev/bots.mjs             every yard of the map, with a line for each bot: arrivals and three stars of each 100 runs, and questions
//   node game/dev/bots.mjs 8 b12       only this station and this board of the line that goes on
//
// The bots walk every way the answers can go and every siding they could take, each with its probability, and draw lots
// only below one run of each 200. What refills the sidings is a sample, and it is dealt: each topic comes equally often
// in each place.
import { pathToFileURL } from 'node:url';
import { seeded, shuffled } from '../js/core/random.js';
import { TOPICS } from '../js/core/yard.js';
import { BOARDS } from '../js/engine/boards.js';
import { STATIONS } from '../js/engine/world.js';

/** Chance of a right answer by level of the question, 1 to 3. */
export const PLAYERS = { adult: [0.90, 0.78, 0.60], child: [0.84, 0.70, 0.52], flawless: [1, 1, 1] };
/** The other side of a question just missed, after reading why. Nobody has measured it. */
const SEEN_BEFORE = 0.92;
/** A topic that the player does not follow, at any level. */
const WEAK = 0.45;

/* ---------- The yard of core/yard.js, in seven numbers ----------
 * Finding a board takes millions of wagons, too many for objects. A wagon is six bits: its topic among those of the
 * board (1 to 7) and its marks. A siding is up to five wagons in one number, the front one in the lowest bits; a sixth
 * falls off, because it takes three misses in one siding and no run has the coal to reach it. The order has three bits
 * for each topic, with the free places as topic 0, and two for gold and for chests: when it is zero, the train leaves.
 * world.test.js plays this yard and the real one side by side.
 */
const TOPIC = 7, DOUBLE = 8, CHEST = 16, SEEN = 32, WAGON = 63;
const IN_SIGHT = (1 << 18) - 1, SIDING = (1 << 30) - 1;
const GOLD_AT = 24, CHEST_AT = 26;
/** Places of a yard in the stack: three sidings, the order, the tail of the train and the wagons that are away. */
const ORDER = 3, TAIL = 4, SOON = 5, LATER = 6, SIZE = 8;
const stack = new Int32Array(SIZE * 80);
/** Golden wagons that the last move made. */
let made = 0;

/**
 * Answers the front wagon of a siding. The yard that comes out is left in the next place of the stack.
 * @param refill what fills the hole at the end of the siding, or 0
 * @returns coal that comes back: one for each golden wagon, and the one of a wagon that comes back when nobody needs it
 */
function move(at, lane, right, refill) {
  const to = at + SIZE;
  const wagon = stack[at + lane] & WAGON;
  let order = stack[at + ORDER], tail = stack[at + TAIL], spared = 0;
  made = 0;
  for (let l = 0; l < 3; l++) stack[to + l] = stack[at + l];
  let siding = stack[at + lane] >> 6;
  if (refill && siding < 1 << 12) siding |= refill << 12;
  stack[to + lane] = siding;
  if (right) {
    const topic = wagon & TOPIC;
    if (wagon & SEEN && !(order >> 3 * topic & 7 || order & 7 || wagon & CHEST && order >> CHEST_AT)) spared = 1;
    if (wagon & CHEST && order >> CHEST_AT) order -= 1 << CHEST_AT;
    for (let k = wagon & DOUBLE ? 2 : 1; k; k--) {
      if (order >> 3 * topic & 7) order -= 1 << 3 * topic; else if (order & 7) order -= 1;
      tail = tail >> 2 === topic ? tail + 1 : topic * 4 + 1;
      if ((tail & 3) === 3) { tail = 0; made += 1; if (order >> GOLD_AT & 3) order -= 1 << GOLD_AT; }
    }
  }
  stack[to + ORDER] = order;
  stack[to + TAIL] = tail;
  const back = stack[at + SOON];
  if (back) stack[to + (back >> 6)] = (stack[to + (back >> 6)] << 6 | back & WAGON) & SIDING;
  stack[to + SOON] = stack[at + LATER];
  stack[to + LATER] = right ? 0 : lane << 6 | wagon | SEEN;
  return made + spared;
}

/** Wagons that the order still needs, not counting chests. */
function wagonsLeft(order, tail) {
  let wagons = 0;
  for (let rest = order & (1 << GOLD_AT) - 1; rest; rest >>= 3) wagons += rest & 7;
  const gold = order >> GOLD_AT & 3;
  return gold ? Math.max(wagons, 3 * gold - (tail & 3)) : wagons;
}

const piecesLeft = (at) => wagonsLeft(stack[at + ORDER], stack[at + TAIL]) + (stack[at + ORDER] >> CHEST_AT);

/* ---------- Ways of choosing ----------
 * They get the place of a yard in the stack and give a set of sidings, one bit for each. To whoever follows the order
 * two sidings are often the same, and then it is a coin that chooses: a bot that always took the first of them would
 * judge how the board is drawn and not the board.
 */

/** The sidings of the highest value. */
function best(at, { sidings }, value) {
  let set = 0, most = -1;
  for (let lane = 0; lane < sidings; lane++) {
    const now = value(at, lane);
    if (now > most) { most = now; set = 1 << lane; } else if (now === most) set |= 1 << lane;
  }
  return set;
}

/** Wagons equal to the front one that wait at the tail, if the order asks for gold. */
const links = (at, lane) => (stack[at + ORDER] >> GOLD_AT & 3 && stack[at + TAIL] >> 2 === (stack[at + lane] & TOPIC) ? stack[at + TAIL] & 3 : 0);

/**
 * How much the order asks for the front wagon of a siding: the one that completes the gold, a named piece, the way to a
 * chest. Gold can be read in another way, `eager`: going on with the tail comes before any other piece.
 */
function wanted(at, lane, eager = false) {
  const order = stack[at + ORDER], wagons = stack[at + lane], pair = links(at, lane);
  if (order >> CHEST_AT && wagons & CHEST) return 8;
  if (pair && (eager || pair + (wagons & DOUBLE ? 2 : 1) > 2)) return 5 + pair;
  if (order >> 3 * (wagons & TOPIC) & 7) return 4;
  if (order >> CHEST_AT && wagons & (CHEST << 6 | CHEST << 12)) return 3;
  return pair ? 2 : order & 7 ? 1 : 0;
}

const follower = (at, game) => best(at, game, (from, lane) => wanted(from, lane));
const eager = (at, game) => best(at, game, (from, lane) => wanted(from, lane, true));

/** Whether the front wagon fills two places of the order. */
function fillsTwo(at, lane) {
  const order = stack[at + ORDER], wagon = stack[at + lane] & WAGON;
  return wagon & DOUBLE && (order >> 3 * (wagon & TOPIC) & 7) + (order & 7) > 1;
}

/** Follows the order and, among equals, takes the double that fills two places: station 8 teaches it and the siding says it, «vale por dos». */
const counter = (at, game) => best(at, game, (from, lane) => wanted(from, lane) + (fillsTwo(from, lane) ? 0.5 : 0));

/** Follows the order and, among equals, prefers the siding whose next wagons are asked for too, or make a pair for the gold. */
function behind(at, game) {
  const order = stack[at + ORDER];
  return best(at, game, (from, lane) => {
    const wagons = stack[from + lane];
    const good = (wagon) => order >> 3 * (wagon & TOPIC) & 7 && wagon & TOPIC || order >> CHEST_AT && wagon & CHEST || order >> GOLD_AT & 3 && (wagon & TOPIC) === (wagons & TOPIC);
    return wanted(from, lane) + (good(wagons >> 6 & WAGON) ? 0.5 : good(wagons >> 12 & WAGON) ? 0.25 : 0);
  });
}

const goesOn = (at, lane) => (stack[at + TAIL] >> 2 === (stack[at + lane] & TOPIC) ? stack[at + TAIL] & 3 : 0);
const size = (wagon) => (wagon & DOUBLE ? 2 : 1);

/** A single rule and no thinking; when it has nothing to say, the order. A board where one of these does better than a plan is no riddle. */
export const HABITS = {
  /** The siding where a double comes first. */
  double: (at, game) => best(at, game, (from, lane) => {
    for (let depth = 0; depth < 3; depth++) if (stack[from + lane] >> 6 * depth & DOUBLE) return 20 - depth;
    return wanted(from, lane);
  }),
  /** Whatever goes on with the tail, asked for or not. */
  tail: (at, game) => best(at, game, (from, lane) => (goesOn(from, lane) ? 10 : 0) + wanted(from, lane)),
  /** The longest line of one topic, counting the tail. */
  longest: (at, game) => best(at, game, (from, lane) => {
    const wagons = stack[from + lane];
    let line = goesOn(from, lane);
    for (let depth = 0; depth < 3 && (wagons >> 6 * depth & TOPIC) === (wagons & TOPIC); depth++) line += size(wagons >> 6 * depth);
    return line;
  }),
  /** The topic that is seen the most, and then whatever goes on with the tail. */
  common: (at, game) => best(at, game, (from, lane) => {
    let seen = goesOn(from, lane) * 100;
    for (let l = 0; l < game.sidings; l++) for (let depth = 0; depth < 3; depth++) if ((stack[from + l] >> 6 * depth & TOPIC) === (stack[from + lane] & TOPIC)) seen += size(stack[from + l] >> 6 * depth);
    return seen;
  }),
};

/**
 * What a player expects to burn for a piece that is not in sight: a wagon of a topic, any wagon, a chest, and gold
 * with a pair at the tail, with one wagon and with none.
 */
const SEEK = { topic: 2.6, any: 1.15, chest: 4, gold: [5, 4, 2.4] };
/** What a miss costs in a plan: its coal and the wait until the wagon is back. */
const MISS = 2;

function guess(order, tail) {
  let coal = (order & 7) * SEEK.any;
  for (let rest = (order & (1 << GOLD_AT) - 1) >> 3; rest; rest >>= 3) coal += (rest & 7) * SEEK.topic;
  const gold = order >> GOLD_AT & 3;
  if (gold) coal = Math.max(coal, SEEK.gold[tail & 3] + (gold - 1) * SEEK.gold[0]);
  return -coal - (order >> CHEST_AT) * SEEK.chest;
}

/**
 * No plan is better than this: every wagon useful, every three in a row and every double of the board still to come.
 * Half a double can be left over, and in a row it counts all the same.
 */
function dream(order, tail, { single, double, doubles }) {
  const wagons = wagonsLeft(order, tail), pairs = Math.min(doubles, wagons >> 1), halves = Math.min(doubles, wagons);
  return Math.floor(((tail & 3) + wagons + halves) / 3) - Math.max((wagons - 2 * pairs) * single + pairs * double, order >> CHEST_AT);
}

/** Plans and choices already made: they depend only on what is in sight. Each yard has a place in the table and two names, so that no other passes for it. */
const PLACES = 1 << 16;
const plans = new Float64Array(PLACES), names = new Int32Array(2 * PLACES);
let place = 0, name = 0, surname = 0;

/** Looks for a yard among them. When it is not there, `place`, `name` and `surname` say where to keep it. */
function known(at, key) {
  name = key;
  surname = 0;
  for (let i = 0; i < 7; i++) {
    name = Math.imul(name ^ stack[at + i], 0x9e3779b1);
    name ^= name >>> 15;
    surname = Math.imul(surname + stack[at + i] | 0, 0x85ebca6b) ^ surname >>> 13;
  }
  place = name >>> 16;
  return names[2 * place] === name && names[2 * place + 1] === surname;
}

function keep(where, first, last, value) {
  names[2 * where] = first;
  names[2 * where + 1] = last;
  plans[where] = value;
  return value;
}

/** The siding that the order asks for, where a plan starts to look: a good one at once leaves the others out of the question. */
function likely(at, sidings) {
  let first = 0, most = -1;
  for (let lane = 0; lane < sidings; lane++) { const value = wanted(at, lane, true); if (value > most) { most = value; first = lane; } }
  return first;
}

/** The coal that the rest of the order takes, less the coal of the golden wagons, with the best order of the wagons in sight. */
function plan(at, game) {
  if (known(at, 2 * game.id)) return plans[place];
  const where = place, first = name, last = surname;
  const order = stack[at + ORDER], tail = stack[at + TAIL];
  let best = guess(order, tail);
  if (order) {
    const start = likely(at, game.sidings);
    best = Math.max(best, after(at, start, game, best));
    for (let lane = 0; lane < 3; lane++) if (lane !== start) best = Math.max(best, after(at, lane, game, best));
  }
  return keep(where, first, last, best);
}

function after(at, lane, game, least) {
  const wagon = stack[at + lane] & WAGON;
  if (!wagon) return -Infinity;
  const gain = move(at, lane, true, 0) - game.cost[wagon];
  const to = at + SIZE;
  return gain + dream(stack[to + ORDER], stack[to + TAIL], game) > least ? gain + plan(to, game) : -Infinity;
}

/**
 * Looks ahead with what the screen shows and nothing else: three wagons of each siding, the order, the tail of the
 * train and what is about to come back. Thinks of both ends of the next answer, right and wrong, and of the best
 * way to go on from each.
 */
function thinker(at, game) {
  const eyes = at + SIZE, next = eyes + SIZE;
  for (let i = 0; i < SIZE; i++) stack[eyes + i] = i < 3 ? stack[at + i] & IN_SIGHT : stack[at + i];
  if (known(eyes, 2 * game.id + 1)) return plans[place];
  const where = place, first = name, last = surname;
  const hope = dream(stack[eyes + ORDER], stack[eyes + TAIL], game);
  let set = 0, most = -Infinity;
  for (let lane = 0; lane < game.sidings; lane++) {
    const right = game.chance[stack[eyes + lane] & WAGON];
    const won = move(eyes, lane, true, 0) + plan(next, game);
    if (right * won + (1 - right) * hope <= most) continue;
    move(eyes, lane, false, 0);
    const value = right * won + (1 - right) * plan(next, game);
    if (value > most + 1e-9) { most = value; set = 1 << lane; }
  }
  return keep(where, first, last, set);
}

export const WAYS = {
  random: (at, { sidings }) => (1 << sidings) - 1,
  /** Always the topic they like, and if it is not there, anything. */
  favourite: (at, game) => best(at, game, (from, lane) => Number((stack[from + lane] & TOPIC) === game.liked)),
  follower, eager, counter, behind, thinker, ...HABITS,
  first: () => 1, middle: (at, { sidings }) => (sidings > 1 ? 2 : 1), last: (at, { sidings }) => 1 << sidings - 1,
};

/* ---------- Playing ---------- */

const LETTER = Object.fromEntries(Object.entries(TOPICS).map(([letter, topic]) => [topic, letter]));
/** What refills the sidings, the same as in the game. */
export const bagOf = ({ bag, lanes }) => (bag ?? lanes.join(' ').replace(/[^A-Z ]/g, '')).split(' ');

/** The game asks the question of the level nearest to the one that the station wants, and one more for a double. */
function chanceAt(levels, level) {
  const [low, high] = [Math.floor(level), Math.ceil(level)].map((l) => levels[Math.min(3, l) - 1]);
  const part = level % 1;
  return part < 0.45 ? low : part > 0.55 ? high : (low + high) / 2;
}

let games = 0;
const opened = new WeakMap();
/**
 * A board seen by a player.
 * @param options.player one of PLAYERS, or three chances of their own
 * @param options.weak letter of a topic that the player does not follow
 */
function gameOf(board, { player = 'adult', weak = null } = {}) {
  const kept = opened.get(board) ?? new Map(), key = `${player} ${weak}`;
  opened.set(board, kept);
  if (kept.has(key)) return kept.get(key);
  const { lanes, need, ask = 1 } = board;
  const letters = [...new Set([...lanes.join(' ').split(' '), ...bagOf(board), ...Object.keys(need).flatMap((kind) => LETTER[kind] ?? [])].map((code) => code[0]))];
  const wagonOf = (code) => letters.indexOf(code[0]) + 1 + (code.includes('2') ? DOUBLE : 0) + (code.includes('g') ? CHEST : 0);
  const levels = PLAYERS[player] ?? player;
  const chance = Float64Array.from({ length: WAGON + 1 }, (_, wagon) => (wagon & SEEN ? SEEN_BEFORE : letters[(wagon & TOPIC) - 1] === weak ? WEAK : chanceAt(levels, ask + (wagon & DOUBLE ? 1 : 0))));
  const cost = chance.map((right) => 1 + MISS * (1 - right));
  kept.set(key, {
    id: ++games, letters, wagonOf, chance, cost, sidings: lanes.length, bag: bagOf(board).map(wagonOf),
    lanes: lanes.map((lane) => lane.split(' ').reduceRight((all, code) => all << 6 | wagonOf(code), 0)),
    single: Math.min(SEEK.any, ...cost.filter((_, wagon) => !(wagon & DOUBLE))), double: Math.min(...cost.filter((_, wagon) => wagon & DOUBLE)), doubles: lanes.join().split('2').length - 1,
    order: letters.reduce((all, letter, i) => all + ((need[TOPICS[letter]] ?? 0) << 3 * (i + 1)), (need.any ?? 0) + ((need.gold ?? 0) << GOLD_AT) + ((need.chest ?? 0) << CHEST_AT)),
  });
  return kept.get(key);
}

function open(game) {
  stack.fill(0, 0, SIZE);
  stack.set(game.lanes);
  stack[ORDER] = game.order;
}

const sizeOf = (set) => (set & 1) + (set >> 1 & 1) + (set >> 2 & 1);
/** One of the sidings of a set. */
function someOf(set, random) {
  let left = Math.floor(random() * sizeOf(set)), lane = 0;
  while (!(set >> lane & 1) || left--) lane++;
  return 1 << lane;
}

const codeOf = (wagon, { letters }) => letters[(wagon & TOPIC) - 1] + (wagon & DOUBLE ? '2' : '') + (wagon & CHEST ? 'g' : '');

/** Below this chance a run is followed to its end but no longer split. */
const CRUMB = 0.005;
/**
 * How many times the whole bag comes in each place of the line. Who thinks lives on the wagons in sight, so luck hardly
 * counts; for whoever always goes the same way, by habit or because there is never a miss, it is all that is left.
 */
const roundsOf = (way, { hand, player }) => (way === 'thinker' ? 2 : hand || player === 'flawless' || way in HABITS ? 12 : 4);
/** Questions of the longest run there can be. */
const LONGEST = 20;

/**
 * Plays a board to the end in every way, at the first try, without tools or extra coal.
 * @param options.hand 'top' or 'bottom' for whoever takes always the same side when two sidings are the same to them
 * @returns percentages of arrivals, of three stars and of runs with a golden wagon, and the median of questions
 */
export function measure(board, { player, weak, way = 'follower', hand } = {}) {
  const game = gameOf(board, { player, weak });
  const { chance, bag, letters } = game;
  const choose = WAYS[way], random = seeded(1), rounds = roundsOf(way, { hand, player });
  const deals = Array.from({ length: LONGEST }, () => shuffled(Array(rounds).fill(bag).flat(), random));
  const runs = rounds * bag.length;
  const sum = { arrive: 0, three: 0, gold: 0 };
  const lengths = new Float64Array(64);
  let run = 0;
  // Without what was planned before, the same question always gets the same answer.
  names.fill(0);

  /** The siding or sidings to take, when it does not matter that they are several. */
  function sidingsFrom(at, weight) {
    const set = choose(at, game);
    if (hand === 'top') return set & -set;
    if (hand === 'bottom') return 1 << 31 - Math.clz32(set);
    return weight < CRUMB ? someOf(set, random) : set;
  }

  function walk(at, coal, missed, weight, gold = false) {
    const asked = at / SIZE, order = stack[at + ORDER];
    if (order && coal > 0) {
      const set = sidingsFrom(at, weight), share = weight / sizeOf(set), refill = deals[asked][run];
      for (let lane = 0; lane < game.sidings; lane++) {
        if (!(set >> lane & 1)) continue;
        const right = chance[stack[at + lane] & WAGON];
        const both = share >= CRUMB && right < 1 && right > 0, well = both || random() < right;
        if (well) walk(at + SIZE, coal - 1 + move(at, lane, true, refill), missed, both ? share * right : share, gold || made > 0);
        if (both || !well) walk(at + SIZE, coal - 1 + move(at, lane, false, refill), true, both ? share * (1 - right) : share, gold);
      }
      return;
    }
    const lastStop = order && missed && piecesLeft(at) === 1;
    lengths[asked + (lastStop ? 1 : 0)] += weight;
    if (gold) sum.gold += weight;
    if (lastStop) sum.arrive += weight * SEEN_BEFORE;
    if (order) return;
    sum.arrive += weight;
    if (coal >= board.spare) sum.three += weight;
  }

  for (; run < runs; run++) {
    game.liked = run % letters.length + 1;
    open(game);
    walk(0, board.coal, false, 1);
  }
  let median = 0;
  for (let half = 0; half + lengths[median] < runs / 2; median++) half += lengths[median];
  return { ...Object.fromEntries(Object.entries(sum).map(([key, value]) => [key, 100 * value / runs])), questions: median };
}

/** Fewest questions of a flawless run with the wagons of the board, or Infinity when it takes more than `most`. */
export function fewest(board, most = 9) {
  const game = gameOf(board);
  const finds = (at, questions) => {
    if (!stack[at + ORDER]) return true;
    if (Math.max(Math.ceil(wagonsLeft(stack[at + ORDER], stack[at + TAIL]) / 2), stack[at + ORDER] >> CHEST_AT) > questions) return false;
    for (let lane = 0; lane < game.sidings; lane++) {
      if (!(stack[at + lane] & WAGON)) continue;
      move(at, lane, true, 0);
      if (finds(at + SIZE, questions - 1)) return true;
    }
    return false;
  };
  open(game);
  for (let questions = 1; questions <= most; questions++) if (finds(0, questions)) return questions;
  return Infinity;
}

/**
 * Plays these moves on the yard of the bots, to compare it with the real one.
 * @param moves [{ lane, right, refill }], the refill in shorthand
 * @returns the coal, the pieces left and the three wagons in sight of each siding, after every move
 */
export function replay(board, moves) {
  const game = gameOf(board);
  let { coal } = board;
  open(game);
  return moves.map(({ lane, right, refill }, i) => {
    coal += move(i * SIZE, lane, right, game.wagonOf(refill)) - 1;
    const at = (i + 1) * SIZE;
    const lanes = game.lanes.map((_, l) => [0, 6, 12].map((bits) => stack[at + l] >> bits & WAGON).filter(Boolean).map((wagon) => codeOf(wagon, game)).join(' '));
    return { coal, left: piecesLeft(at), lanes };
  });
}

/** The wagons that a way of choosing takes when every answer is right: [{ lane, code, gold, coal }]. */
export function trace(board, way, { seed = 1, player } = {}) {
  const game = gameOf(board, { player });
  const taken = [];
  let { coal } = board;
  const random = seeded(seed);
  game.liked = 1;
  open(game);
  for (let at = 0; stack[at + ORDER] && coal > 0; at += SIZE) {
    const lane = 31 - Math.clz32(someOf(WAYS[way](at, game), random)), code = codeOf(stack[at + lane] & WAGON, game);
    coal += move(at, lane, true, game.bag[Math.floor(random() * game.bag.length)]) - 1;
    taken.push({ lane, code, gold: made, coal });
  }
  return taken;
}

/* ---------- What a board has to keep ---------- */

/** The ways to follow the order: without gold in it and without doubles there is only one. */
const readingsOf = ({ need, lanes }) => ['follower', ...(need.gold ? ['eager'] : []), ...(lanes.join().includes('2') ? ['counter'] : [])];
const askedIn = ({ need }) => Object.keys(need).flatMap((kind) => LETTER[kind] ?? []);
const SIDINGS = ['first', 'middle', 'last'];

/** All that the numbers of a board depend on, in one line: their name in test/board-numbers.json. */
export const nameOf = ({ lanes, need, coal, spare, ask = 1, ...board }) => `${Object.entries(need).map(([kind, count]) => `${count} ${kind}`).join(', ')}: ${lanes.join(' | ')}, bag ${bagOf({ lanes, ...board }).join(' ')}, coal ${coal}, spare ${spare}, level ${ask}`;

/** Everybody who plays a board to judge it, by name. */
export function runsOf(board) {
  const { brave, lanes } = board;
  const weak = askedIn(board).length ? askedIn(board) : [...new Set(lanes.join(' ').split(' ').map(([letter]) => letter))];
  return Object.fromEntries([
    ...readingsOf(board).flatMap((way) => [
      [way, { way }], [`${way} flawless`, { way, player: 'flawless' }], [`${way} child`, { way, player: 'child' }],
      [`${way} from top`, { way, hand: 'top' }], [`${way} from bottom`, { way, hand: 'bottom' }],
    ]),
    ...['behind', 'thinker', 'random', ...SIDINGS.slice(0, lanes.length), ...Object.keys(HABITS)].map((way) => [way, { way }]),
    ['thinker child', { way: 'thinker', player: 'child' }],
    ...(brave ? weak.map((letter) => [`thinker weak in ${TOPICS[letter]}`, { way: 'thinker', weak: letter }]) : []),
  ]);
}

const round = (points) => Math.round(points * 10) / 10;

/** Plays each of those runs when somebody asks for it, and only once: percentages of arrivals and of three stars, and questions. */
export function playedOn(board) {
  const runs = runsOf(board), kept = {};
  return (name) => {
    if (!kept[name]) { const { arrive, three, questions } = measure(board, runs[name]); kept[name] = { arrive: round(arrive), three: round(three), questions }; }
    return kept[name];
  };
}

/**
 * The promises of a board: whoever follows the order arrives, however they read it and whichever side they start from,
 * and all the more if they miss nothing; thinking ahead is what earns the stars, and in a brave yard the way in; and no
 * luck, siding or habit does it. A wagon that comes back when nobody needs it burns no coal, which since version 2 takes
 * a few points to the arrivals of the brave ones and leaves a few boards some points short of what they were chosen for.
 * @param of the runs of the board, as `playedOn` gives them
 * @returns [what, points, least, most], the cheap ones first: the points are not played until somebody asks
 */
function promisesOf(board, of) {
  const { brave = false, lanes } = board, readings = readingsOf(board), sidings = SIDINGS.slice(0, lanes.length), reward = brave ? 'arrive' : 'three';
  const least = (names) => Math.min(...names.map((name) => of(name).arrive));
  const most = (names, key = 'arrive') => Math.max(...names.map((name) => of(name)[key]));
  const each = (...ends) => ends.flatMap((end) => readings.map((way) => way + end));
  const more = (names) => of('thinker')[reward] - most(names, reward);
  const gain = brave ? 'arrivals' : '3 stars';
  return [
    ['following without a miss, arrivals', () => least(each(' flawless')), 90],
    ['following always from the same side, arrivals', () => least(each(' from top', ' from bottom')), brave ? 50 : 75],
    ['following, arrivals', () => least(readings), brave ? 65 : 82, brave ? 90 : 100],
    ['a child who follows, arrivals', () => least(each(' child')), brave ? 45 : 75],
    ['following instead of random, arrivals', () => least(readings) - of('random').arrive, 11],
    ['following instead of a single siding, arrivals', () => least(readings) - most(sidings), 0],
    ['looking behind, arrivals', () => of('behind').arrive, brave ? 60 : 82],
    ['thinking, arrivals', () => of('thinker').arrive, brave ? 65 : 85, brave ? 90 : 100],
    [`thinking instead of following, ${gain}`, () => more(readings), brave ? 6 : 16],
    [`thinking instead of looking behind, ${gain}`, () => more(['behind']), brave ? 5 : 10],
    [`thinking instead of a habit, ${gain}`, () => more([...sidings, ...Object.keys(HABITS)]), -3],
    ...['follower', 'thinker'].map((way) => [`questions of the ${way}`, () => of(way).questions, 5, 9]),
    ...Object.keys(runsOf(board)).filter((name) => name.includes('weak')).map((name) => [`${name}, arrivals`, () => of(name).arrive, 55]),
  ];
}

/** How far a value is from where it should be. */
const lack = ([, points, least, most = 100]) => { const value = points(); return Math.max(0, least - value, value - most); };
/** What a board does not keep, in words: [] for a good one. */
export const broken = (board, of = playedOn(board)) => promisesOf(board, of).filter(lack).map(([what, points, least, most = 100]) => `${what}: ${round(points())}, not ${least} to ${most}`);
/** The same in points, for whoever looks for boards: 0 for a good one. Over `enough` it is Infinity, and the rest is not played. */
export function debtOf(board, of = playedOn(board), enough = Infinity) {
  let debt = 0;
  for (const promise of promisesOf(board, of)) if ((debt += lack(promise)) > enough) return Infinity;
  return debt;
}

/* ---------- The table for people ---------- */

const cell = (value, width) => String(value).padStart(width);
const told = (moves) => `${moves.map(({ lane, code, gold }) => `${code}${gold ? '*' : ''}(${lane + 1})`).join(' ')}, coal left ${moves.at(-1)?.coal}`;

/** Everything about one board, in lines. */
export function report(board, title) {
  const of = playedOn(board);
  const row = (name) => { const { arrive, three, questions } = of(name); return `  ${name.padEnd(24)}${cell(Math.round(arrive), 6)}${cell(Math.round(three), 6)}${cell(questions, 6)}`; };
  return [
    `${title}${board.brave ? ' (brave)' : ''}. ${nameOf(board)}`,
    ...['follower', 'thinker'].map((way) => `  ${way.padEnd(9)} ${told(trace(board, way))}`),
    `  ${' '.repeat(24)}arrive   3 ★   len`,
    ...Object.keys(runsOf(board)).map(row),
    // The first two stations only teach: everybody arrives, and that is all they promise.
    ...(board.number < 3 ? [] : broken(board, of)).map((what) => `  NOT KEPT: ${what}`),
  ].join('\n');
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  const asked = process.argv.slice(2);
  const boards = [...STATIONS.filter(({ type }) => type === 'yard').map((s) => [String(s.number), s, s.title]), ...BOARDS.map((board, i) => [`b${i + 1}`, board, 'of the line that goes on'])];
  for (const [name, board, title] of boards) if (asked.length ? asked.includes(name) : name[0] !== 'b') console.log(`${report(board, `${name} ${title}`)}\n`);
}
