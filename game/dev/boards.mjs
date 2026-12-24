// Finds boards for «Vía libre», the line that goes on after the last station, and lays them.
//   node game/dev/boards.mjs find <file> [seconds] [family ...]   adds to the file every good board it finds, one in each line
//   node game/dev/boards.mjs lay <file>                           gives them topics and a place at the end of js/engine/boards.js
//   node game/dev/boards.mjs measure                              plays every board without numbers and writes them down for test/world.test.js
// Between the first two somebody looks at them, deletes the ugly ones and writes the `idea` of the others: numbers do not see that.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { seeded, shuffled } from '../js/core/random.js';
import { TOPICS } from '../js/core/yard.js';
import { BOARDS } from '../js/engine/boards.js';
import { STATIONS } from '../js/engine/world.js';
import { broken, fewest, flawOf, nameOf, playedOn, runsOf, trace } from './bots.mjs';

/** Wagons of a new board: four in each of its three sidings, and the player sees three. */
const DEEP = 4, IN_SIGHT = 3;
/** Questions of the shortest way. */
const SHORT = 5, LONG = 7;

/**
 * What a board asks for and what stands on its sidings: how many wagons of each topic, how many doubles among the
 * topics asked for (or any, if it asks for none), how many of the others (`loose`) and how many chests. S, M, D and W
 * only stand for four topics: `lay` shares out the nine.
 */
const FAMILIES = {
  places: { need: { S: 3, any: 2 }, wagons: { S: [4, 5], M: [2, 4], D: [2, 4], W: [0, 2] } },
  morePlaces: { need: { S: 3, any: 3 }, wagons: { S: [4, 5], M: [2, 4], D: [2, 4], W: [0, 2] } },
  pair: { need: { S: 3, M: 2 }, wagons: { S: [3, 5], M: [3, 4], D: [1, 3], W: [0, 3] } },
  twoTrios: { need: { S: 3, M: 3 }, wagons: { S: [4, 5], M: [4, 5], D: [1, 3], W: [0, 2] } },
  three: { need: { S: 3, M: 1, D: 1 }, wagons: { S: [3, 5], M: [2, 3], D: [2, 3], W: [1, 3] } },
  gold: { need: { any: 5, gold: 1 }, wagons: { S: [3, 5], M: [3, 5], D: [1, 3], W: [1, 3] } },
  goldAnd: { need: { S: 2, M: 2, gold: 1 }, wagons: { S: [3, 5], M: [3, 5], D: [1, 3], W: [1, 3] } },
  trioAndGold: { need: { S: 3, any: 2, gold: 1 }, wagons: { S: [4, 5], M: [2, 4], D: [2, 4], W: [0, 2] } },
  trioGoldAnd: { need: { S: 3, M: 1, gold: 1 }, wagons: { S: [4, 5], M: [3, 4], D: [2, 3], W: [0, 2] } },
  doubles: { need: { S: 4, M: 2 }, wagons: { S: [3, 4], M: [2, 4], D: [2, 3], W: [1, 3] }, doubles: [1, 2] },
  doublePlaces: { need: { S: 3, any: 4 }, wagons: { S: [3, 4], M: [2, 4], D: [2, 4], W: [1, 2] }, doubles: [1, 3] },
  doubleGold: { need: { any: 4, gold: 1 }, wagons: { S: [3, 4], M: [3, 4], D: [2, 3], W: [1, 3] }, doubles: [1, 2] },
  chests: { need: { chest: 2, gold: 1 }, wagons: { S: [3, 5], M: [3, 5], D: [1, 3], W: [1, 3] }, chests: 2 },
  chestAnd: { need: { S: 3, chest: 1 }, wagons: { S: [3, 5], M: [2, 4], D: [2, 4], W: [1, 3] }, chests: 1 },
  chestAndTwo: { need: { S: 2, M: 2, chest: 1 }, wagons: { S: [3, 4], M: [3, 4], D: [2, 3], W: [1, 3] }, chests: 1 },
  chestsAnd: { need: { S: 3, chest: 2 }, wagons: { S: [3, 5], M: [2, 4], D: [2, 4], W: [1, 3] }, chests: 2 },
  mix: { need: { S: 2, gold: 1, chest: 1 }, wagons: { S: [3, 5], M: [3, 5], D: [1, 3], W: [1, 3] }, chests: 1 },
  mixDouble: { need: { S: 3, M: 1, chest: 1 }, wagons: { S: [3, 4], M: [2, 3], D: [2, 4], W: [1, 3] }, doubles: [1, 1], chests: 1 },
  braveDoubles: { brave: true, need: { S: 5, M: 2 }, wagons: { S: [4, 5], M: [2, 4], D: [2, 4], W: [0, 2] }, doubles: [2, 3], loose: [0, 1] },
  braveTrios: { brave: true, need: { S: 3, M: 3 }, wagons: { S: [3, 5], M: [3, 5], D: [2, 4], W: [0, 2] }, doubles: [1, 2] },
  braveChest: { brave: true, need: { S: 3, M: 2, chest: 1 }, wagons: { S: [3, 5], M: [3, 5], D: [2, 4], W: [0, 2] }, doubles: [1, 2], chests: 1 },
  braveGold: { brave: true, need: { gold: 2 }, wagons: { S: [3, 5], M: [3, 5], D: [2, 4], W: [0, 2] }, doubles: [1, 3] },
  braveChests: { brave: true, need: { chest: 2, gold: 1 }, wagons: { S: [3, 5], M: [3, 5], D: [1, 3], W: [1, 3] }, doubles: [0, 1], chests: 2 },
};

const topicsOf = (codes) => new Set(codes.map((code) => code[0]));
const split = (lane) => lane.split(' ');

/** A board of a family, or nothing if the draw does not fit on the sidings. */
function draw({ need, wagons, doubles = [0, 0], loose = [0, 0], chests = 0, brave = false }, random) {
  const between = ([least, most]) => least + Math.floor(random() * (most - least + 1));
  const codes = shuffled(Object.entries(wagons).flatMap(([letter, range]) => Array(between(range)).fill(letter)), random);
  if (codes.length !== 3 * DEEP) return null;
  const asked = Object.keys(need).filter((kind) => kind in TOPICS);
  const spots = shuffled([...codes.keys()], random);
  for (const i of [...spots.filter((spot) => !asked.length || asked.includes(codes[spot])).slice(0, between(doubles)), ...spots.filter((spot) => asked.length && !asked.includes(codes[spot])).slice(0, between(loose))]) codes[i] += '2';
  const buried = spots.filter((spot) => spot % DEEP > 0 && spot % DEEP < IN_SIGHT && codes[spot].length === 1);
  for (const i of buried.slice(0, chests)) codes[i] += 'g';
  const plain = [...topicsOf(codes)];
  return {
    ask: brave ? 2 : 1, coal: 0, spare: brave ? 1 : 2, need: Object.fromEntries(Object.entries(need).map(([kind, count]) => [TOPICS[kind] ?? kind, count])),
    lanes: [0, 1, 2].map((lane) => codes.slice(lane * DEEP, (lane + 1) * DEEP).join(' ')), bag: (random() < 0.5 ? plain : [...asked, ...plain]).join(' '),
    ...(brave && { brave }),
  };
}

/** Three sidings that are told apart at a glance, with the shortest way in sight from the start: to be found, not guessed. */
function isClear(board) {
  const rows = board.lanes.map(split);
  if (rows.some((row) => topicsOf(row).size === 1) || topicsOf(rows.map(([front]) => front)).size === 1) return false;
  if (new Set(rows.map((row) => row.slice(0, IN_SIGHT).join())).size < rows.length) return false;
  if (!board.brave && rows.some((row) => topicsOf(row.slice(0, IN_SIGHT)).size === 1)) return false;
  const shortest = fewest(board, LONG);
  return shortest >= SHORT && shortest <= LONG && fewest({ ...board, lanes: rows.map((row) => row.slice(0, IN_SIGHT).join(' ')) }, LONG) === shortest;
}

/** Without a single miss, whoever thinks has to arrive with more coal than whoever follows. A quick look: a few runs of each. */
function isPromising(board) {
  const left = (way) => { let sum = 0; for (let seed = 1; seed <= 6; seed++) sum += trace(board, way, { seed }).at(-1).coal; return sum / 6; };
  const others = Math.max(left('follower'), left('behind'));
  return others < board.spare + 1.6 && left('thinker') - others > 0.6;
}

const told = (moves) => `${moves.map(({ lane, code, gold }) => `${code}${lane + 1}${gold ? '*' : ''}`).join(' ')} =${moves.at(-1).coal}`;

function find(file, seconds, names) {
  const random = seeded(Date.now());
  const spent = () => { const { user, system } = process.cpuUsage(); return (user + system) / 1e6; };
  for (const [i, name] of names.entries()) {
    const seen = { drawn: 0, clear: 0, promising: 0, good: 0 }, flaws = {};
    while (spent() < (i + 1) * seconds) {
      const board = draw(FAMILIES[name], random);
      if (!board) continue;
      seen.drawn += 1;
      if (!isClear(board)) continue;
      seen.clear += 1;
      board.coal = fewest(board) + board.spare;
      if (!isPromising(board)) continue;
      seen.promising += 1;
      const of = playedOn(board);
      const flaw = flawOf(board, of);
      if (flaw) { flaws[flaw] = (flaws[flaw] ?? 0) + 1; continue; }
      seen.good += 1;
      const numbers = Object.fromEntries(['follower', 'behind', 'thinker', 'random'].map((way) => [way, [of(way).arrive, of(way).three].map(Math.round)]));
      appendFileSync(file, `${JSON.stringify({ family: name, idea: '', ...board, numbers, moves: ['follower', 'thinker'].map((way) => told(trace(board, way))) })}\n`);
    }
    console.log(name.padEnd(14), JSON.stringify(seen), Object.entries(flaws).sort(([, a], [, b]) => b - a).map(([flaw, times]) => `${flaw}: ${times}`).join('; '));
  }
}

/* ---------- Laying: topics, places and the file of the game ---------- */

const NAMES = { S: 'Sabor', M: 'Música', D: 'Deporte', W: 'Mundo', P: 'Palabras', I: 'Ingenio', C: 'Ciencia', H: 'Historia', V: 'Pantalla' };
const LETTER = Object.fromEntries(Object.entries(TOPICS).map(([letter, topic]) => [topic, letter]));
/** Colours too close to stand on the same yard. */
const ALIKE = ['DH', 'DV', 'PC', 'MV'];
/** Four plain boards and a brave one. */
const BLOCK = 5;

/** The boards of each family as far from each other as they can be. */
function spread(boards) {
  const families = Map.groupBy(boards, ({ family }) => family);
  return [...families.values()].flatMap((list) => list.map((board, i) => [(i + 0.5) / list.length, board])).sort(([a], [b]) => a - b).map(([, board]) => board);
}

/** Orders equal to the one before. The line starts over after the last board, so that one comes before the first. */
const repeats = (boards) => boards.filter(({ need }, i) => JSON.stringify(need) === JSON.stringify(boards.at(i - 1).need)).length;

/** Whole blocks, and what is left out. */
function inBlocks(boards, random) {
  const plain = spread(boards.filter(({ brave }) => !brave)), brave = spread(boards.filter((board) => board.brave));
  const blocks = Math.min(brave.length, Math.floor(plain.length / (BLOCK - 1)));
  const row = (last) => Array.from({ length: blocks }, (_, i) => [...plain.slice(i * (BLOCK - 1), (i + 1) * (BLOCK - 1)), last[i]]).flat();
  let best = row(brave);
  for (let i = 0; i < 1000 && repeats(best); i++) { const other = row(shuffled(brave, random)); if (repeats(other) < repeats(best)) best = other; }
  return { row: best, out: boards.filter((board) => !best.includes(board)) };
}

/** The same board with other topics. */
function dressed({ idea, ask, coal, spare, need, lanes, bag, brave }, as) {
  const change = (codes) => codes.replace(/[A-Z]/g, (letter) => as[letter]);
  return {
    idea: idea.replace(/\{(.)\}/g, (_, letter) => NAMES[as[letter]]).replace(/\b(a) (?=I)/gi, '$1n '), ask, coal, spare, need: Object.fromEntries(Object.entries(need).map(([kind, count]) => [TOPICS[as[LETTER[kind]]] ?? kind, count])),
    lanes: lanes.map(change), bag: change(bag), ...(brave && { brave }),
  };
}

/** Four topics that are told apart at a glance, in the place of S, M, D and W. */
function suit(random) {
  for (;;) {
    const letters = shuffled(Object.keys(TOPICS), random).slice(0, 4);
    if (!ALIKE.some(([a, b]) => letters.includes(a) && letters.includes(b))) return Object.fromEntries([...'SMDW'].map((letter, i) => [letter, letters[i]]));
  }
}

/** How uneven the topics are, in the wagons and in the orders, and how often an order asks for a topic of the one before. */
function unevenness(boards) {
  const wagons = Object.fromEntries(Object.keys(TOPICS).map((letter) => [letter, 0])), asked = { ...wagons };
  let cost = 0;
  boards.forEach(({ lanes, bag, need }, i) => {
    for (const letter of `${lanes.join('')}${bag}`.replace(/[^A-Z]/g, '')) wagons[letter] += 1;
    for (const kind in need) if (LETTER[kind]) { asked[LETTER[kind]] += need[kind]; if (boards.at(i - 1).need[kind]) cost += 0.05; }
  });
  for (const counts of [wagons, asked].map(Object.values)) {
    const mean = counts.reduce((a, b) => a + b, 0) / counts.length;
    for (const count of counts) cost += (count / mean - 1) ** 2;
  }
  return cost;
}

const FILE = new URL('../js/engine/boards.js', import.meta.url);
const literal = (numbers) => Object.entries(numbers).map(([key, value]) => `${key}: ${value}`).join(', ');
const line = ({ idea, ask, coal, spare, need, lanes, bag, brave }) => `  // ${idea}
  { ${literal({ ask, coal, spare })}, need: { ${literal(need)} }, lanes: [${lanes.map((lane) => `'${lane}'`).join(', ')}], bag: '${bag}'${brave ? ', brave: true' : ''} },
`;

function lay(file) {
  const chosen = readFileSync(file, 'utf8').trim().split('\n').map((text) => JSON.parse(text)).filter(({ idea }) => idea);
  for (const board of chosen) {
    const bad = broken(board);
    if (bad.length) throw new Error(`${board.lanes.join(' | ')}: ${bad.join('; ')}`);
  }
  const random = seeded(BOARDS.length + 1);
  const { row, out } = inBlocks(chosen, random);
  let laid = row.map((board) => dressed(board, suit(random))), cost = unevenness([...BOARDS, ...laid]);
  for (let i = 0; i < 40000 && cost > 0.005; i++) {
    const at = Math.floor(random() * row.length), other = laid.with(at, dressed(row[at], suit(random))), now = unevenness([...BOARDS, ...other]);
    if (now <= cost) [laid, cost] = [other, now];
  }
  writeFileSync(FILE, readFileSync(FILE, 'utf8').replace(/\];\s*$/, () => `${laid.map(line).join('')}];\n`));
  console.log(`${laid.length} boards laid, ${BOARDS.length + laid.length} in all. Unevenness ${cost.toFixed(3)}, repeated orders ${repeats([...BOARDS, ...laid])}. Left out: ${out.map(({ lanes }) => lanes.join(' | ')).join('; ') || 'none'}`);
}

/* ---------- The numbers that the guards read ---------- */

const NUMBERS = new URL('../test/board-numbers.json', import.meta.url);

/** Plays the boards that have no numbers yet, and forgets those that are gone. It writes after each one: they can be many. */
function writeNumbers() {
  const before = existsSync(NUMBERS) ? JSON.parse(readFileSync(NUMBERS, 'utf8')) : {};
  const boards = [...STATIONS.filter(({ type, number }) => type === 'yard' && number > 2), ...BOARDS];
  const now = {};
  for (const board of boards) {
    const name = nameOf(board);
    now[name] = before[name];
    if (now[name]) continue;
    const of = playedOn(board);
    now[name] = Object.fromEntries(Object.keys(runsOf(board)).map((run) => [run, of(run)]));
    console.log(name, broken(board, of).join('; ') || 'good');
    writeFileSync(NUMBERS, `{\n${Object.entries({ ...before, ...now }).map(([key, runs]) => `${JSON.stringify(key)}: ${JSON.stringify(runs)}`).join(',\n')}\n}\n`);
  }
}

const [what, file, ...rest] = process.argv.slice(2);
if (what === 'find') find(file, Number(rest[0] ?? 10), rest.length > 1 ? rest.slice(1) : Object.keys(FAMILIES));
if (what === 'lay') lay(file);
if (what === 'measure') writeNumbers();
