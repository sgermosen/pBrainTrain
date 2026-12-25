import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { bagOf, broken, fewest, measure, nameOf, playedOn, replay, runsOf, trace } from '../dev/bots.mjs';
import { pick, seeded } from '../js/core/random.js';
import { missing, openYard, perfectRun, standing, take, TOPICS, wagonOf } from '../js/core/yard.js';
import { BOARDS } from '../js/engine/boards.js';
import { STATIONS } from '../js/engine/world.js';

const yards = STATIONS.filter((s) => s.type === 'yard');
const [first, second, ...others] = yards;
const LETTER = Object.fromEntries(Object.entries(TOPICS).map(([letter, topic]) => [topic, letter]));
const codesOf = ({ lanes }) => lanes.join(' ').split(' ');
const count = (list, test) => list.filter(test).length;
/** What every bot gets on every board. To play them all takes a minute of processor, so `node game/dev/boards.mjs measure` writes it down. */
const NUMBERS = JSON.parse(readFileSync(new URL('board-numbers.json', import.meta.url), 'utf8'));

test('the yard of the bots gives the same as the yard of the game', () => {
  const codeOf = ({ topic, double, chest }) => LETTER[topic] + (double ? '2' : '') + (chest ? 'g' : '');
  const random = seeded(23);
  for (const board of [...yards, ...yards, ...BOARDS]) {
    const moves = [], seen = [];
    for (let yard = openYard(board); standing(yard) === 'on';) {
      const lane = Math.floor(random() * yard.lanes.length), right = random() < 0.7, refill = pick(bagOf(board), random);
      yard = take(yard, lane, right, { refill: (id) => wagonOf(refill, id) });
      moves.push({ lane, right, refill });
      seen.push({ coal: yard.coal, left: missing(yard), lanes: yard.lanes.map((wagons) => wagons.slice(0, 3).map(codeOf).join(' ')) });
    }
    assert.deepEqual(replay(board, moves), seen);
  }
  for (const board of yards) assert.equal(fewest(board), perfectRun(board), board.title);
});

test('whoever counts takes the double first, but only where it fills two places', () => {
  const taken = (need, lanes) => [...new Set(Array.from({ length: 20 }, (_, seed) => trace({ coal: 1, need, lanes }, 'counter', { seed })[0].code))].sort();
  const sidings = ['D S S', 'D2 S S', 'S D D'];
  assert.deepEqual(taken({ deporte: 2 }, sidings), ['D2']);
  assert.deepEqual(taken({ deporte: 1, any: 1 }, sidings), ['D2']);
  assert.deepEqual(taken({ deporte: 1 }, sidings), ['D', 'D2']);
  assert.deepEqual(taken({ musica: 1, any: 2 }, ['S2 M M', 'M S S']), ['M'], 'what the order names comes before');
});

/** What can be told from a board without playing it. */
function checkPieces({ lanes, need, coal, spare, brave = false, ...board }) {
  const codes = codesOf({ lanes }), bag = bagOf({ ...board, lanes });
  for (const code of codes) assert.match(code, /^[SMDWPICHV]2?g?$/);
  for (const letter of bag) assert.match(letter, /^[SMDWPICHV]$/, 'the bag brings plain wagons');
  for (const kind of Object.keys(need)) assert.ok(LETTER[kind] || ['any', 'gold', 'chest'].includes(kind), kind);
  assert.ok(lanes.length <= 3 && lanes.every((lane) => lane.split(' ').length >= 3), 'there is always a wagon to take');
  assert.equal(coal, fewest({ lanes, need, ...board }) + spare, 'coal is the shortest way plus the spare');
  assert.equal(spare, brave ? 1 : 2);
  for (const topic of Object.keys(need).filter((kind) => LETTER[kind])) assert.ok(bag.includes(LETTER[topic]), `${topic} never runs out`);
  assert.ok(count(codes, (code) => code.includes('g')) >= (need.chest ?? 0), 'chests are not refilled');
}

test('every station can be served, with the coal of its shortest way and the spare', () => yards.forEach(checkPieces));

test('each station brings one new thing and the last one puts them together', () => {
  const things = {
    choice: ({ lanes }) => lanes.length > 1,
    topics: ({ need }) => Object.keys(need).some((kind) => LETTER[kind]),
    'no free places': ({ need }) => !need.any,
    gold: ({ need }) => Boolean(need.gold),
    doubles: (board) => codesOf(board).some((code) => code.includes('2')),
    chests: ({ need }) => Boolean(need.chest),
  };
  const met = new Set();
  const news = yards.map((board) => {
    const fresh = Object.keys(things).filter((thing) => !met.has(thing) && things[thing](board));
    fresh.forEach((thing) => met.add(thing));
    return [board.number, ...fresh];
  });
  assert.deepEqual(news, [[1], [2, 'choice'], [3, 'topics'], [5, 'no free places'], [7, 'gold'], [8, 'doubles'], [10, 'chests'], [11]]);
  const last = yards.at(-1);
  assert.deepEqual(['topics', 'doubles', 'chests'].filter((thing) => !things[thing](last)), []);
  const marked = yards.filter((board) => !things.chests(board) && codesOf(board).some((code) => code.includes('g')));
  assert.deepEqual(marked, [], 'no chest where nobody asks for one');
});

test('the first station shows a golden wagon to almost everybody', () => {
  // Its three questions are chosen by hand (js/engine/opening.js), easier than the easiest of the bank.
  assert.ok(measure(first, { player: [0.95] }).gold >= 90);
  assert.ok(measure(first, { player: [0.9] }).gold >= 80);
});

test('everybody arrives at the second station, whatever they do', () => {
  for (const way of ['random', 'favourite', 'follower', 'thinker', 'first', 'last']) assert.ok(measure(second, { way }).arrive >= 95, way);
});

test('the numbers written down belong to the boards of today, to all of them and to nobody else', () => {
  const boards = [...others, ...BOARDS];
  assert.deepEqual(Object.keys(NUMBERS).sort(), boards.map(nameOf).sort(), 'run node game/dev/boards.mjs measure');
  for (const board of boards) assert.deepEqual(Object.keys(NUMBERS[nameOf(board)]), Object.keys(runsOf(board)), nameOf(board));
});

test('they are the ones that the bots get: each board plays one of its runs again', () => {
  [...others, ...BOARDS].forEach((board, i) => {
    const runs = Object.keys(runsOf(board)), run = runs[i % runs.length];
    assert.deepEqual(playedOn(board)(run), NUMBERS[nameOf(board)]?.[run], `${run} on ${nameOf(board)}: if the bots have changed, delete test/board-numbers.json and measure again`);
  });
});

/** The promises that a board breaks, by its numbers. */
const brokenBy = (board) => broken(board, (run) => NUMBERS[nameOf(board)][run]);

for (const board of others) {
  test(`${board.number} ${board.title}: following is enough to arrive, thinking earns ${board.brave ? 'the way in' : 'the stars'}`, () => assert.deepEqual(brokenBy(board), []));
}

/* ---------- «Vía libre» ---------- */

test('the boards of the line that goes on: four plain ones and a brave one, and never the same order twice in a row', () => {
  assert.ok(BOARDS.length >= 60 && BOARDS.length % 5 === 0);
  BOARDS.forEach((board, i) => {
    checkPieces(board);
    assert.equal(Boolean(board.brave), i % 5 === 4, `board ${i + 1}`);
    assert.notDeepEqual(board.need, BOARDS.at(i - 1).need, `board ${i + 1}: the line starts over after the last one`);
  });
  assert.equal(new Set(BOARDS.map(({ lanes }) => lanes.join())).size, BOARDS.length);
});

test('the nine topics have the same room in them, on the sidings and in the orders', () => {
  const letters = Object.keys(TOPICS);
  const wagons = letters.map((letter) => count(BOARDS.flatMap((board) => [...codesOf(board), ...bagOf(board)]), ([topic]) => topic === letter));
  const pieces = letters.map((letter) => BOARDS.reduce((sum, { need }) => sum + (need[TOPICS[letter]] ?? 0), 0));
  for (const counts of [wagons, pieces]) assert.ok(Math.min(...counts) >= 0.85 * Math.max(...counts), `${letters.join(' ')}: ${counts.join(' ')}`);
});

test('in all of them following is enough to arrive, and thinking earns the stars or the way in', () => {
  assert.deepEqual(BOARDS.flatMap((board, i) => brokenBy(board).map((what) => `${i + 1}: ${what}`)), []);
});
