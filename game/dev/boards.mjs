// Finds boards for «Vía libre», the line that goes on after the last station, and lays them.
//   node game/dev/boards.mjs find <file> [seconds] [kind ...]   looks for boards of each kind and adds the good ones to the file
//   node game/dev/boards.mjs lay <file>                         gives them topics and a place at the end of js/engine/boards.js
//   node game/dev/boards.mjs measure                            plays every board without numbers and writes them down for test/world.test.js
// Between the first two somebody looks at them, deletes the ugly ones and writes the `idea` of the others: numbers do not see that.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { pick, seeded, shuffled } from '../js/core/random.js';
import { TOPICS } from '../js/core/yard.js';
import { BOARDS } from '../js/engine/boards.js';
import { STATIONS } from '../js/engine/world.js';
import { broken, debtOf, fewest, nameOf, playedOn, runsOf, trace } from './bots.mjs';

/** Wagons of a new board: four in each of its three sidings, and the player sees three. */
const DEEP = 4, IN_SIGHT = 3, WAGONS = 3 * DEEP;
/** Questions of the shortest way. */
const SHORT = 5, LONG = 7;

/**
 * What a board asks for, how many doubles it has among the topics asked for (or among all, if it asks for none) and among
 * the others (`loose`), and how many chests. S, M, D and W only stand for four topics: `lay` shares out the nine.
 */
const KINDS = {
  places: { need: { S: 3, any: 2 } },
  morePlaces: { need: { S: 3, any: 3 } },
  doublePlaces: { need: { S: 3, any: 4 }, doubles: [1, 3] },
  pair: { need: { S: 3, M: 2 } },
  twoTrios: { need: { S: 3, M: 3 } },
  doubles: { need: { S: 4, M: 2 }, doubles: [1, 2], loose: [0, 1] },
  three: { need: { S: 3, M: 1, D: 1 } },
  gold: { need: { any: 5, gold: 1 } },
  doubleGold: { need: { any: 4, gold: 1 }, doubles: [1, 2] },
  goldAnd: { need: { S: 2, M: 2, gold: 1 } },
  trioAndGold: { need: { S: 3, any: 2, gold: 1 } },
  trioGoldAnd: { need: { S: 3, M: 1, gold: 1 } },
  chestAnd: { need: { S: 3, chest: 1 }, chests: 1 },
  chestAndTwo: { need: { S: 2, M: 2, chest: 1 }, chests: 1 },
  chestAndThree: { need: { S: 3, M: 1, chest: 1 }, doubles: [0, 1], chests: 1 },
  chestsAnd: { need: { S: 3, chest: 2 }, chests: 2 },
  chestAndGold: { need: { S: 2, gold: 1, chest: 1 }, chests: 1 },
  chests: { need: { chest: 2, gold: 1 }, chests: 2 },
  braveDoubles: { brave: true, need: { S: 5, M: 2 }, doubles: [2, 3], loose: [0, 1] },
  braveFour: { brave: true, need: { S: 4, M: 2 }, doubles: [1, 2], loose: [0, 1] },
  braveTrios: { brave: true, need: { S: 3, M: 3 }, doubles: [1, 2], loose: [0, 1] },
  braveChest: { brave: true, need: { S: 3, M: 2, chest: 1 }, doubles: [1, 2], loose: [0, 1], chests: 1 },
  bravePlaces: { brave: true, need: { S: 3, any: 2, gold: 1 }, doubles: [1, 2], loose: [0, 1] },
  braveGold: { brave: true, need: { gold: 2 }, doubles: [1, 3] },
  braveChests: { brave: true, need: { chest: 2, gold: 1 }, doubles: [0, 2], chests: 2 },
};
const LETTERS = ['S', 'M', 'D', 'W'];
/** Most wagons of one topic, and most pieces of one that nobody asked for: with more, any siding would do. */
const SAME = 6, OVER = 3;

const topicsOf = (codes) => new Set(codes.map((code) => code[0]));
const split = (lane) => lane.split(' ');
const isBetween = (value, [least, most]) => value >= least && value <= most;
const askedBy = ({ need }) => Object.keys(need).filter((letter) => LETTERS.includes(letter));

/** Whether these wagons can be a board of a kind, with the chests in sight and never in front. */
function isOfKind(codes, kind) {
  const { need, doubles = [0, 0], loose = [0, 0], chests = 0 } = kind, asked = askedBy(kind);
  const twice = codes.filter((code) => code.includes('2')), wanted = twice.filter(([letter]) => !asked.length || asked.includes(letter));
  const carriers = [...codes.keys()].filter((i) => codes[i].includes('g'));
  if (!isBetween(wanted.length, doubles) || !isBetween(twice.length - wanted.length, loose)) return false;
  if (carriers.length !== chests || carriers.some((i) => i % DEEP === 0 || i % DEEP >= IN_SIGHT || codes[i].includes('2'))) return false;
  const pieces = (letter) => codes.reduce((sum, code) => sum + (code[0] === letter ? (code.includes('2') ? 2 : 1) : 0), 0);
  return asked.every((letter) => isBetween(pieces(letter), [need[letter], need[letter] + OVER]))
    && topicsOf(codes).size > asked.length && LETTERS.every((letter) => codes.filter((code) => code[0] === letter).length <= SAME);
}

/** The same wagons with one thing changed: two that swap their places or their marks, a topic, or a double more or less. */
function changed(codes, random) {
  const next = [...codes], [a, b] = shuffled([...codes.keys()], random), what = random();
  if (what < 0.5) [next[a], next[b]] = [next[b], next[a]];
  else if (what < 0.6) [next[a], next[b]] = [codes[a][0] + codes[b].slice(1), codes[b][0] + codes[a].slice(1)];
  else if (what < 0.9) next[a] = pick(LETTERS, random) + next[a].slice(1);
  else next[a] = next[a].includes('2') ? next[a][0] : `${next[a][0]}2`;
  return next;
}

function boardOf(codes, kind, random) {
  const { brave = false, need } = kind, plain = [...topicsOf(codes)];
  const board = {
    ask: brave ? 2 : 1, coal: 0, spare: brave ? 1 : 2, need: Object.fromEntries(Object.entries(need).map(([piece, count]) => [TOPICS[piece] ?? piece, count])),
    lanes: [0, 1, 2].map((lane) => codes.slice(lane * DEEP, (lane + 1) * DEEP).join(' ')), bag: (random() < 0.5 ? plain : [...askedBy(kind), ...plain]).join(' '),
    ...(brave && { brave }),
  };
  return { ...board, coal: fewest(board, LONG) + board.spare };
}

/** Three sidings that are told apart at a glance, with the shortest way in sight from the start: to be found, not guessed. */
function isClear({ lanes, coal, spare, brave, ...board }) {
  const rows = lanes.map(split);
  if (rows.some((row) => topicsOf(row).size === 1) || topicsOf(rows.map(([front]) => front)).size === 1) return false;
  if (new Set(rows.map((row) => row.slice(0, IN_SIGHT).join())).size < rows.length) return false;
  if (!brave && rows.some((row) => topicsOf(row.slice(0, IN_SIGHT)).size === 1)) return false;
  return isBetween(coal - spare, [SHORT, LONG]) && fewest({ ...board, lanes: rows.map((row) => row.slice(0, IN_SIGHT).join(' ')) }, LONG) === coal - spare;
}

/** A clear board of a kind, drawn at random. */
function draw(kind, random) {
  const { doubles = [0, 0], chests = 0 } = kind;
  for (;;) {
    const codes = Array.from({ length: WAGONS }, () => pick(LETTERS, random)), spots = shuffled([...codes.keys()], random);
    for (const i of spots.filter((spot) => spot % DEEP > 0 && spot % DEEP < IN_SIGHT).slice(0, chests)) codes[i] += 'g';
    for (const i of spots.filter((spot) => codes[spot].length === 1).slice(0, doubles[0])) codes[i] += '2';
    if (!isOfKind(codes, kind)) continue;
    const board = boardOf(codes, kind, random);
    if (isClear(board)) return { codes, board };
  }
}

/** Changes without getting any closer after which it is better to start again somewhere else. */
const PATIENCE = 200;

/** Climbs from a board at random: one change at a time, and it stays when it breaks the promises by less. */
function climb(kind, random, isLate) {
  let { codes, board } = draw(kind, random), of = playedOn(board), debt = debtOf(board, of);
  for (let still = 0; debt && still < PATIENCE && !isLate(); still++) {
    const next = changed(codes, random);
    if (!isOfKind(next, kind)) continue;
    const other = boardOf(next, kind, random);
    if (!isClear(other)) continue;
    // Now and then a small step back, or it would stay on the first hill.
    const played = playedOn(other), now = debtOf(other, played, random() < 0.1 ? debt + 3 : debt);
    if (now === Infinity) continue;
    if (now < debt) still = 0;
    [codes, board, of, debt] = [next, other, played, now];
  }
  return debt ? null : { board, of };
}

const told = (moves) => `${moves.map(({ lane, code, gold }) => `${code}${lane + 1}${gold ? '*' : ''}`).join(' ')} =${moves.at(-1).coal}`;

function find(file, seconds, names) {
  const random = seeded(Date.now());
  const spent = () => { const { user, system } = process.cpuUsage(); return (user + system) / 1e6; };
  for (const name of names) {
    const end = spent() + seconds, isLate = () => spent() > end, found = new Set();
    let climbs = 0;
    for (; !isLate(); climbs++) {
      const { board, of } = climb(KINDS[name], random, isLate) ?? {};
      if (!board || found.has(board.lanes.join())) continue;
      found.add(board.lanes.join());
      const numbers = Object.fromEntries(['follower', 'behind', 'thinker', 'random'].map((way) => [way, [of(way).arrive, of(way).three].map(Math.round)]));
      appendFileSync(file, `${JSON.stringify({ kind: name, idea: '', ...board, numbers, moves: ['follower', 'thinker'].map((way) => told(trace(board, way))) })}\n`);
    }
    console.log(`${name.padEnd(14)} ${found.size} boards in ${climbs} climbs`);
  }
}

/* ---------- Laying: topics, places and the file of the game ---------- */

const NAMES = { S: 'Sabor', M: 'Música', D: 'Deporte', W: 'Mundo', P: 'Palabras', I: 'Ingenio', C: 'Ciencia', H: 'Historia', V: 'Pantalla' };
const LETTER = Object.fromEntries(Object.entries(TOPICS).map(([letter, topic]) => [topic, letter]));
/** Colours too close to stand on the same yard. */
const ALIKE = ['DH', 'DV', 'PC', 'MV'];
/** Four plain boards and a brave one. */
const BLOCK = 5;

/** The boards of each kind as far from each other as they can be. */
function spread(boards) {
  const kinds = Map.groupBy(boards, ({ kind }) => kind);
  return [...kinds.values()].flatMap((list) => list.map((board, i) => [(i + 0.5) / list.length, board])).sort(([a], [b]) => a - b).map(([, board]) => board);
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
  const write = (numbers) => writeFileSync(NUMBERS, `{\n${Object.entries(numbers).map(([key, runs]) => `${JSON.stringify(key)}: ${JSON.stringify(runs)}`).join(',\n')}\n}\n`);
  const boards = [...STATIONS.filter(({ type, number }) => type === 'yard' && number > 2), ...BOARDS];
  const now = {};
  for (const board of boards) {
    const name = nameOf(board);
    now[name] = before[name];
    if (now[name]) continue;
    const of = playedOn(board);
    now[name] = Object.fromEntries(Object.keys(runsOf(board)).map((run) => [run, of(run)]));
    console.log(name, broken(board, of).join('; ') || 'good');
    write({ ...before, ...now });
  }
  write(now);
}

const [what, file, ...rest] = process.argv.slice(2);
if (what === 'find') find(file, Number(rest[0] ?? 60), rest.length > 1 ? rest.slice(1) : Object.keys(KINDS));
if (what === 'lay') lay(file);
if (what === 'measure') writeNumbers();
