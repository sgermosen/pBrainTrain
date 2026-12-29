// The memory game without a page: what is dealt can be told apart and has only one answer, the levels open in order, and
// the stars measure memory: whoever forgets nothing always has the three, whatever luck they had.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { face } from '../js/art/cards.js';
import { seeded, shuffled } from '../js/core/random.js';
import { CARDS_CLOCK, cardsLevel, dealFor, LEVELS, nextLevel, shelves, WORLDS } from '../js/engine/cards.js';
import { HALVES } from '../js/engine/content.js';
import { player } from './play.mjs';

const ALL = WORLDS.flatMap(({ key }) => Array.from({ length: LEVELS }, (_, i) => cardsLevel(key, i + 1)));
const SEEDS = Array.from({ length: 40 }, (_, i) => i + 1);
const nameOf = (card) => card.text ?? face(card.face).name;

test('every table is a full rectangle, and each card goes with one other and no more', () => {
  for (const level of [...ALL, CARDS_CLOCK]) for (const seed of SEEDS) for (const [i, { columns, cards }] of dealFor(level, seeded(seed)).entries()) {
    assert.equal(cards.length, level.tables[i].pairs * 2, level.title);
    assert.equal(cards.length % columns, 0, `${level.title} leaves a hole`);
    assert.ok(cards.length / columns <= 6 && columns <= 4, `${level.title} does not fit on a phone`);
    const couples = Map.groupBy(cards, (card) => card.pair);
    assert.ok([...couples.values()].every((two) => two.length === 2));
    // What is seen on two cards that do not go together is never the same, nor what is said about them.
    const names = [...couples.values()].map((two) => new Set(two.map(nameOf)));
    assert.ok(names.every((mine, a) => names.every((other, b) => a === b || mine.isDisjointFrom(other))), `${level.title}: ${cards.map(nameOf)}`);
    if (level.world !== 'naranjas') assert.ok(names.every((mine) => mine.size === 1), level.title); else assert.ok(names.every((mine) => mine.size === 2), level.title);
  }
});

test('look-alikes come with the one they are mistaken for', () => {
  for (const level of ALL.filter(({ world, tables: [{ deck }] }) => world === 'gemelos' && deck !== 'wagons')) for (const seed of SEEDS) {
    const faces = new Set(dealFor(level, seeded(seed))[0].cards.map((card) => card.face));
    const other = (key) => (key.includes(':') ? key.replace(/ask$|happy$/, (mood) => (mood === 'ask' ? 'happy' : 'ask')) : key.endsWith('<') ? key.slice(0, -1) : `${key}<`);
    assert.ok([...faces].every((key) => faces.has(other(key))), `${level.title}: ${[...faces]}`);
  }
});

test('the halves have one answer each, and they fit on a card', () => {
  for (const { key, pairs } of HALVES) {
    const texts = pairs.flat();
    assert.equal(new Set(texts.map((text) => text.toLowerCase())).size, texts.length, `${key} says something twice`);
    assert.ok(pairs.length >= 8, `${key} would always be the same`);
    for (const text of texts) {
      assert.ok(text.length <= 30, `${text}: ${text.length}`);
      assert.ok(Math.max(...text.split(/[\s-]/).map((word) => word.length)) <= 12, `${text} would break in the middle of a word`);
    }
    if (key.includes('refranes')) assert.ok(pairs.every(([a, b]) => a.endsWith('…') && b.startsWith('…')), `${key}: which half comes first`);
  }
});

test('a level opens with the one before it, and a world with three levels of the one before', () => {
  const open = (album) => shelves(album).map(({ isOpen, levels }) => (isOpen ? levels.filter((level) => level.isOpen).length : 0));
  assert.deepEqual(open({}), [1, 0, 0, 0]);
  assert.deepEqual(open({ playa: [1, 1] }), [3, 0, 0, 0]);
  assert.deepEqual(open({ playa: [1, 1, 1] }), [4, 1, 0, 0]);
  assert.deepEqual(open({ playa: [3, 3, 3, 3, 3, 3], gemelos: [1, 2, 3], naranjas: [1] }), [6, 4, 2, 0]);
  assert.equal(shelves({})[1].after, '3 niveles de La Playa');

  assert.deepEqual(nextLevel({ playa: [2] }, 'playa', 1), { world: 'playa', level: 2 });
  assert.deepEqual(nextLevel({ playa: [1, 1, 1, 1, 1, 1] }, 'playa', 6), { world: 'gemelos', level: 1 });
  assert.equal(nextLevel({ traviesos: [1, 1, 1, 1, 1, 1] }, 'traviesos', 6), null, 'after the last one there is nothing');
  assert.equal(cardsLevel('playa', 7), null);
  assert.equal(cardsLevel('nowhere', 1), null);
});

/** Somebody who holds the last `span` cards in mind plays a table. @returns the slips, counted as the screen does */
function slipsOf({ pairs, swap }, span, random) {
  const table = shuffled(Array.from({ length: pairs * 2 }, (_, i) => ({ pair: i >> 1, isSeen: false })), random);
  let [mind, slips, turns] = [[], 0, 0];
  const see = (card) => { card.isSeen = true; mind = [card, ...mind.filter((one) => one !== card)].slice(0, span); };
  while (table.some((card) => !card.isOut)) {
    const left = shuffled(table.filter((card) => !card.isOut), random);
    const partner = (card) => mind.find((one) => one !== card && one.pair === card.pair);
    const unknown = left.filter((card) => !mind.includes(card));
    const first = mind.find(partner) ?? unknown[0] ?? left[0];
    const couldKnow = left.some((card) => card !== first && card.pair === first.pair && card.isSeen);
    see(first);
    const second = partner(first) ?? unknown.find((card) => card !== first) ?? left.find((card) => card !== first);
    const wasSeen = second.isSeen;
    see(second);
    turns += 1;
    if (first.pair === second.pair) {
      for (const card of [first, second]) card.isOut = true;
      mind = mind.filter((card) => !card.isOut);
    } else if (couldKnow || wasSeen) slips += 1;
    // Of two that change places, a short memory follows none.
    if (swap && turns % swap === 0 && span < Infinity) mind = mind.filter(() => random() < 0.8);
  }
  return slips;
}

test('the stars measure memory: all of them for whoever forgets nothing, and few for whoever keeps three cards', () => {
  for (const level of ALL) {
    const [three, two] = level.slips;
    const share = (span, most) => { const random = seeded(span + level.goal); return Array.from({ length: 400 }, () => slipsOf(level.tables[0], span, random)).filter((slips) => slips <= most).length / 400; };
    assert.equal(share(Infinity, 0), 1, `${level.title}: a perfect memory slips`);
    assert.ok(share(7, three) > 0.5, `${level.title}: a good memory gets three stars ${share(7, three)}`);
    assert.ok(share(5, two) > 0.6, `${level.title}: a normal one gets two ${share(5, two)}`);
    if (level.goal >= 8) assert.ok(share(3, three) < 0.25, `${level.title}: a short one gets three ${share(3, three)}`);
  }
});

/** Plays a game to its end: every pair, unless it says how many. */
async function play(api, what, { right, wrong = 0 } = {}) {
  const run = await api.start({ kind: 'game', ...what });
  return (await api.finish(run.runId, { right: right ?? run.level.goal, wrong })).result;
}
const at = (world, level) => ({ game: 'cards', world, level });

test('a level pays each new star once, keeps the best and opens the next', async () => {
  const { api } = player(3, 4);
  const worst = await play(api, at('playa', 1), { wrong: 9 });
  assert.deepEqual([worst.won, worst.stars, worst.coins, worst.next], [true, 1, 5, { world: 'playa', level: 2 }], 'it cannot be lost');
  const best = await play(api, at('playa', 1));
  assert.deepEqual([best.stars, best.coins], [3, 10]);
  const worse = await play(api, at('playa', 1), { wrong: 2 });
  assert.deepEqual([worse.stars, worse.coins, api.player.cards.playa], [2, 0, [3]]);
  await assert.rejects(api.start({ kind: 'game', ...at('playa', 3) }), { code: 'level_locked' });
  await assert.rejects(api.start({ kind: 'game', ...at('gemelos', 1) }), { code: 'level_locked' });
  await assert.rejects(api.start({ kind: 'game', game: 'yard' }), { code: 'level_locked' }, 'the orders are on the map');
});

test('the car of games leaves the map as it was: the ride left halfway still waits, and every game is a new one', async () => {
  const { api } = player(5, 2);
  const left = await api.start({ kind: 'level', level: 3 });
  await api.answer(left.runId, { step: 0, lane: 0, option: 0, elapsedMs: 9000 });
  const map = async () => { const { active, current, levels, suggest } = await api.journey(); return { active, current, suggest, stars: levels.map(({ stars }) => stars) }; };
  const before = await map();
  assert.equal(before.active.level, 3);
  for (const game of ['cards', 'rocks', 'till', 'pairs', 'boss']) {
    const one = await api.start({ kind: 'game', game });
    const two = await api.start({ kind: 'game', game });
    assert.ok(one.runId !== two.runId && one.type === game && !one.level.number && !one.level.tools.length, game);
    if (two.rounds) assert.equal((await api.finish(two.runId, { right: 20, wrong: 0 })).result.next, null);
  }
  const after = await map();
  assert.deepEqual(after, { ...before, suggest: after.suggest });
});

test('a game makes the day if nothing else has, and a long evening of games is still one ride', async () => {
  const { api, later } = player(6);
  const evening = [];
  for (let i = 0; i < 9; i++) evening.push(await play(api, { game: 'cards' }, { right: 9 + i }));
  assert.deepEqual(evening.map(({ dayMet }) => dayMet), [true, ...Array(8).fill(false)]);
  assert.ok(evening.every(({ closing, greatDay, coins }) => !closing && !greatDay && !coins), 'no goodbye, and what can be repeated pays nothing');
  assert.deepEqual([api.profile().today.rides, api.player.days.length], [1, 1]);
  assert.deepEqual(evening.at(-1).record, { before: 16, now: 17 });
  later(1);
  await api.finish((await api.start({ kind: 'level', level: 9 })).runId, { right: 20, wrong: 0 });
  await play(api, { game: 'till' });
  assert.equal(api.profile().today.rides, 1, 'after a ride it adds nothing');
});

test('a save without games, or with broken ones, opens with the shelves empty', () => {
  for (const [cards, kept] of [[undefined, {}], [null, {}], [[3], {}], [{ playa: 3, gemelos: [2] }, { gemelos: [2] }]]) {
    const { api } = player(1, 3);
    Object.assign(api.player, { cards, toured: undefined });
    api.tidy();
    assert.deepEqual([api.player.cards, api.player.toured, api.player.levels[3].stars], [kept, false, 1]);
  }
});
