// Plays the yards with bots. They chose the boards (dev/boards.mjs) and they guard them (test/world.test.js).
//   node game/dev/bots.mjs             every yard of the map: player by player, way of choosing by way of choosing
//   node game/dev/bots.mjs 8 11        only these stations
//
// The bots do not draw lots with the answers: they walk every way the answers can go, each with its probability,
// and only what refills the sidings is left to chance. A few dozen bags say as much as thousands of runs.
import { pathToFileURL } from 'node:url';
import { seeded } from '../js/core/random.js';
import { TOPICS } from '../js/core/yard.js';
import { STATIONS } from '../js/engine/world.js';

/** Chance of a right answer by level of the question, 1 to 3. */
export const PLAYERS = { adult: [0.90, 0.78, 0.60], child: [0.84, 0.70, 0.52] };
/** The same question again, after reading why. */
const SEEN_BEFORE = 0.92;
/** A topic that the player does not follow, at any level. */
const WEAK = 0.45;

/* ---------- The yard of core/yard.js, in seven numbers ----------
 * Finding a board takes millions of wagons, too many for objects. A wagon is six bits: its topic among those of the
 * board (1 to 7) and its marks. A siding is up to five wagons in one number, the front one in the lowest bits. The
 * order has three bits for each topic, with the free places as topic 0, and two for gold and for chests: when it is
 * zero, the train leaves. world.test.js plays this yard and the real one side by side.
 */
const TOPIC = 7, DOUBLE = 8, CHEST = 16, SEEN = 32, WAGON = 63;
const IN_SIGHT = (1 << 18) - 1;
const GOLD_AT = 24, CHEST_AT = 26;
/** Places of a yard in the stack: three sidings, the order, the tail of the train and the wagons that are away. */
const ORDER = 3, TAIL = 4, SOON = 5, LATER = 6, SIZE = 8;
const stack = new Int32Array(SIZE * 80);

/**
 * Answers the front wagon of a siding. The yard that comes out is left in the next place of the stack.
 * @param refill what fills the hole at the end of the siding, or 0
 * @returns golden wagons made
 */
function move(at, lane, right, refill) {
  const to = at + SIZE;
  const wagon = stack[at + lane] & WAGON;
  let order = stack[at + ORDER], tail = stack[at + TAIL], golds = 0;
  for (let l = 0; l < 3; l++) stack[to + l] = stack[at + l];
  let siding = stack[at + lane] >> 6;
  if (refill && siding < 1 << 12) siding |= refill << 12;
  stack[to + lane] = siding;
  if (right) {
    const topic = wagon & TOPIC;
    if (wagon & CHEST && order >> CHEST_AT) order -= 1 << CHEST_AT;
    for (let k = wagon & DOUBLE ? 2 : 1; k; k--) {
      if (order >> 3 * topic & 7) order -= 1 << 3 * topic; else if (order & 7) order -= 1;
      tail = tail >> 2 === topic ? tail + 1 : topic * 4 + 1;
      if ((tail & 3) === 3) { tail = 0; golds += 1; if (order >> GOLD_AT & 3) order -= 1 << GOLD_AT; }
    }
  }
  stack[to + ORDER] = order;
  stack[to + TAIL] = tail;
  const back = stack[at + SOON];
  if (back) stack[to + (back >> 6)] = stack[to + (back >> 6)] << 6 | back & WAGON;
  stack[to + SOON] = stack[at + LATER];
  stack[to + LATER] = right ? 0 : lane << 6 | wagon | SEEN;
  return golds;
}

/** Wagons that the order still needs, not counting chests. */
function wagonsLeft(order, tail) {
  let wagons = 0;
  for (let rest = order & (1 << GOLD_AT) - 1; rest; rest >>= 3) wagons += rest & 7;
  const gold = order >> GOLD_AT & 3;
  return gold ? Math.max(wagons, 3 * gold - (tail & 3)) : wagons;
}

const piecesLeft = (at) => wagonsLeft(stack[at + ORDER], stack[at + TAIL]) + (stack[at + ORDER] >> CHEST_AT);

/* ---------- Ways of choosing: they get the place of a yard in the stack and give a siding ---------- */

/** How much the order asks for the front wagon of a siding: the pair to finish if it asks for gold, the way to the chest if it asks for chests. */
function wanted(at, lane) {
  const order = stack[at + ORDER], tail = stack[at + TAIL], wagons = stack[at + lane], topic = wagons & TOPIC;
  if (order >> CHEST_AT && wagons & CHEST) return 8;
  if (order >> GOLD_AT & 3 && tail >> 2 === topic) return 5 + (tail & 3);
  if (order >> 3 * topic & 7) return 4;
  if (order >> CHEST_AT && wagons >> 6 & CHEST) return 3;
  if (order >> CHEST_AT && wagons >> 12 & CHEST) return 2;
  return order & 7 ? 1 : 0;
}

/** Takes what the order asks for and, among equals, the siding that is drawn first. */
function follower(at, { sidings }) {
  let best = 0, most = -1;
  for (let lane = 0; lane < sidings; lane++) {
    const value = wanted(at, lane);
    if (value > most) { most = value; best = lane; }
  }
  return best;
}

/** The same, but among equals whichever: a board must not depend on the order in which its sidings are drawn. */
function casual(at, { sidings, random }) {
  let best = 0, most = -1, equals = 0;
  for (let lane = 0; lane < sidings; lane++) {
    const value = wanted(at, lane);
    if (value > most) { most = value; best = lane; equals = 1; } else if (value === most && random() * ++equals < 1) best = lane;
  }
  return best;
}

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

/** Never better than this: every wagon useful and every three in a row. */
function dream(order, tail, { cheapest }) {
  const wagons = wagonsLeft(order, tail);
  return Math.floor(((tail & 3) + wagons) / 3) - Math.max(wagons * cheapest, order >> CHEST_AT);
}

/** Plans already made. A plan depends only on what is in sight, so it serves any run of the same board and player. */
const PLANS = 1 << 15;
const plans = new Float64Array(PLANS), planned = new Int32Array(PLANS);

/** The coal that the rest of the order takes, less the coal of the golden wagons, with the best order of the wagons in sight. */
function plan(at, game) {
  let one = game.id, two = 0;
  for (let i = 0; i < 7; i++) { one = Math.imul(one ^ stack[at + i], 0x9e3779b1); one ^= one >>> 15; two = Math.imul(two + stack[at + i] | 0, 0x85ebca6b) ^ two >>> 13; }
  const slot = one >>> 17, name = two ^ game.id | 1;
  if (planned[slot] === name) return plans[slot];
  const order = stack[at + ORDER], tail = stack[at + TAIL];
  let best = guess(order, tail);
  if (order) for (let lane = 0; lane < 3; lane++) best = Math.max(best, after(at, lane, game, best));
  planned[slot] = name;
  plans[slot] = best;
  return best;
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
  let best = 0, most = -Infinity;
  for (let lane = 0; lane < game.sidings; lane++) {
    const right = game.chance[stack[eyes + lane] & WAGON];
    const won = move(eyes, lane, true, 0) + plan(next, game);
    move(eyes, lane, false, 0);
    const value = right * won + (1 - right) * plan(next, game);
    if (value > most + 1e-9) { most = value; best = lane; }
  }
  return best;
}

const anywhere = (at, { sidings, random }) => Math.floor(random() * sidings);

/** Always the topic they like, and if it is not there, anything. */
function favourite(at, game) {
  for (let lane = 0; lane < game.sidings; lane++) if ((stack[at + lane] & TOPIC) === game.liked) return lane;
  return anywhere(at, game);
}

export const WAYS = {
  random: anywhere, favourite, follower, casual, thinker,
  first: () => 0, middle: (at, { sidings }) => Math.min(1, sidings - 1), last: (at, { sidings }) => sidings - 1,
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
/**
 * @param options.player one of PLAYERS, or three chances of their own
 * @param options.weak letter of a topic that the player does not follow
 */
function gameOf(board, { player = 'adult', weak = null } = {}) {
  const { lanes, need, ask = 1 } = board;
  const known = [...new Set([...lanes.join(' ').split(' '), ...bagOf(board), ...Object.keys(need).flatMap((kind) => LETTER[kind] ?? [])].map((code) => code[0]))];
  const wagonOf = (code) => known.indexOf(code[0]) + 1 + (code.includes('2') ? DOUBLE : 0) + (code.includes('g') ? CHEST : 0);
  const levels = PLAYERS[player] ?? player;
  const chance = Float64Array.from({ length: WAGON + 1 }, (_, wagon) => (wagon & SEEN ? SEEN_BEFORE : known[(wagon & TOPIC) - 1] === weak ? WEAK : chanceAt(levels, ask + (wagon & DOUBLE ? 1 : 0))));
  const cost = chance.map((right) => 1 + MISS * (1 - right));
  return {
    id: ++games, known, wagonOf, chance, cost, sidings: lanes.length, cheapest: Math.min(cost[SEEN], cost[DOUBLE] / 2), bag: bagOf(board).map(wagonOf),
    lanes: lanes.map((lane) => lane.split(' ').reduceRight((all, code) => all << 6 | wagonOf(code), 0)),
    order: known.reduce((all, letter, i) => all + ((need[TOPICS[letter]] ?? 0) << 3 * (i + 1)), (need.any ?? 0) + ((need.gold ?? 0) << GOLD_AT) + ((need.chest ?? 0) << CHEST_AT)),
  };
}

function open(game) {
  stack.fill(0, 0, SIZE);
  stack.set(game.lanes);
  stack[ORDER] = game.order;
}

const codeOf = (wagon, { known }) => known[(wagon & TOPIC) - 1] + (wagon & DOUBLE ? '2' : '') + (wagon & CHEST ? 'g' : '');

/** Below this chance a run is followed to its end but no longer split in two. */
const CRUMB = 0.003;

/**
 * Plays a board to the end in every way, at the first try, without tools or extra coal.
 * @returns percentages of arrivals, of three and of two stars, of runs with a golden wagon, and the median of questions
 */
export function measure(board, { player, weak, way = 'follower', bags = 24, seed = 1 } = {}) {
  const game = gameOf(board, { player, weak });
  const { chance, bag, known } = game;
  const choose = WAYS[way];
  const sum = { arrive: 0, three: 0, two: 0, gold: 0 };
  const lengths = new Float64Array(64);
  let refills;

  function walk(at, { coal, asked, missed, golds }, weight) {
    const order = stack[at + ORDER];
    if (order && coal > 0) {
      const lane = choose(at, game);
      const right = chance[stack[at + lane] & WAGON];
      const go = (well, part) => {
        const gold = move(at, lane, well, refills[asked]);
        walk(at + SIZE, { coal: coal - 1 + gold, asked: asked + 1, missed: missed || !well, golds: golds + gold }, part);
      };
      if (weight < CRUMB) { go(game.random() < right, weight); return; }
      go(true, weight * right);
      go(false, weight * (1 - right));
      return;
    }
    const lastStop = order && missed && piecesLeft(at) === 1;
    lengths[asked + (lastStop ? 1 : 0)] += weight;
    if (golds) sum.gold += weight;
    if (lastStop) sum.arrive += weight * SEEN_BEFORE;
    if (order) return;
    sum.arrive += weight;
    if (coal >= board.spare) sum.three += weight; else if (coal >= board.spare - 1) sum.two += weight;
  }

  for (let b = 0; b < bags; b++) {
    game.random = seeded(seed * 1e6 + b);
    game.liked = b % known.length + 1;
    refills = Array.from({ length: 40 }, () => bag[Math.floor(game.random() * bag.length)]);
    open(game);
    walk(0, { coal: board.coal, asked: 0, missed: false, golds: 0 }, 1);
  }
  let median = 0;
  for (let half = 0; half + lengths[median] < bags / 2; median++) half += lengths[median];
  return { ...Object.fromEntries(Object.entries(sum).map(([key, value]) => [key, 100 * value / bags])), questions: median };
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
 * @returns the coal, the pieces left and the sidings after each one
 */
export function replay(board, moves) {
  const game = gameOf(board);
  let { coal } = board;
  open(game);
  return moves.map(({ lane, right, refill }, i) => {
    coal += move(i * SIZE, lane, right, game.wagonOf(refill)) - 1;
    const at = (i + 1) * SIZE;
    const lanes = game.lanes.map((_, l) => {
      const codes = [];
      for (let siding = stack[at + l]; siding; siding >>= 6) codes.push(codeOf(siding & WAGON, game));
      return codes.join(' ');
    });
    return { coal, left: piecesLeft(at), lanes };
  });
}

/** The wagons that a way of choosing takes when every answer is right: [{ lane, code, gold, coal }]. */
export function trace(board, way, { seed = 1, player } = {}) {
  const game = gameOf(board, { player });
  const taken = [];
  let { coal } = board;
  game.random = seeded(seed);
  game.liked = 1;
  open(game);
  for (let at = 0; stack[at + ORDER] && coal > 0; at += SIZE) {
    const lane = WAYS[way](at, game), code = codeOf(stack[at + lane] & WAGON, game);
    const gold = move(at, lane, true, game.bag[Math.floor(game.random() * game.bag.length)]);
    coal += gold - 1;
    taken.push({ lane, code, gold, coal });
  }
  return taken;
}

/* ---------- The table for people ---------- */

const cell = (value, width) => String(value).padStart(width);
const told = (moves) => `${moves.map(({ lane, code, gold }) => `${code}${gold ? '*' : ''}(${lane + 1})`).join(' ')}, coal left ${moves.at(-1)?.coal}`;

/** Everything about one board, in lines. */
export function report(board, title, { bags = 60 } = {}) {
  const { lanes, need, coal, spare, brave, ask = 1 } = board;
  const players = [['adult', {}], ['child', { player: 'child' }], ...Object.keys(need).filter((kind) => LETTER[kind]).map((kind) => [`weak in ${kind}`, { weak: LETTER[kind] }])];
  const row = (way) => players.map(([, options]) => {
    const m = measure(board, { ...options, way, bags: way === 'random' || way === 'favourite' ? 3 * bags : bags });
    return `${cell(Math.round(m.arrive), 6)}${cell(Math.round(m.three), 6)}${cell(Math.round(m.two), 5)}${cell(m.questions, 6)}`;
  }).join('  ');
  return [
    `${title}${brave ? ' (brave)' : ''}: ${Object.entries(need).map(([kind, count]) => `${count} ${kind}`).join(', ')}. Coal ${coal}, spare ${spare}, questions of level ${ask}, bag ${bagOf(board).join(' ')}`,
    ...lanes.map((lane) => `    ${lane}`),
    ...['follower', 'thinker'].map((way) => `  ${way.padEnd(9)} ${told(trace(board, way))}`),
    `  ${' '.repeat(9)}${players.map(([name]) => name.padStart(23)).join('  ')}`,
    `  ${' '.repeat(9)}${players.map(() => 'arrive   3 ★  2 ★   len').join('  ')}`,
    ...['random', 'favourite', 'follower', 'thinker'].map((way) => `  ${way.padEnd(9)}${row(way)}`),
  ].join('\n');
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  const wanted = process.argv.slice(2).map(Number);
  for (const station of STATIONS.filter((s) => s.type === 'yard' && (!wanted.length || wanted.includes(s.number)))) console.log(`${report(station, `${station.number} ${station.title}`)}\n`);
}
