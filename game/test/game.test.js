import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FLAVORS } from '../js/art/sprites.js';
import { learn, lose, meet } from '../js/core/memory.js';
import { seeded } from '../js/core/random.js';
import { coalAtBest, TOPICS } from '../js/core/yard.js';
import { EXPRESS } from '../js/engine/content.js';
import { keysOf, tagOf } from '../js/engine/dare.js';
import { Game } from '../js/engine/game.js';
import { OPENING } from '../js/engine/opening.js';
import { figure } from '../js/art/cast.js';
import { BOARDS } from '../js/engine/boards.js';
import { freeStation } from '../js/engine/free.js';
import { STATIONS } from '../js/engine/world.js';
import { player, ride } from './play.mjs';

const NOON = new Date(2026, 11, 23, 12).getTime();
const DAY = 24 * 60 * 60 * 1000;
const READ = 9000;
/** The real bank, with something for Don Embuste to say about every question. */
const BANK = new Game().bank.map((q) => ({ ...q, claim: { truth: `Es verdad ${q.key}.`, lie: `Es mentira ${q.key}.` } }));

function game({ seed = 7, day = 0, ...rest } = {}) {
  const clock = { at: NOON + day * DAY };
  const api = new Game({ seed, now: () => clock.at, questions: BANK, ...rest });
  return { api, clock, later: (days) => { clock.at += days * DAY; } };
}

/** Peeks at the answer the way only a test can. */
function answerOf(api, runId, lane) {
  const run = api.find(runId);
  const wagon = run.lastStop ?? run.yard.lanes[lane][0];
  return run.seats[wagon.id].order.indexOf(0);
}

async function reply(api, run, state, lane, right, elapsedMs = READ) {
  const answer = answerOf(api, run.runId, lane);
  const { hidden } = (state.lastStop ?? state.lanes[lane][0]).question;
  const option = right ? answer : [1, 2, 3].map((i) => (answer + i) % 4).find((i) => !hidden.includes(i));
  return api.answer(run.runId, { step: state.step, lane, option, elapsedMs });
}

/** Plays a yard with a rule: `play(state)` gives the siding and whether to be right. */
async function playYard(api, run, play) {
  let { state } = run;
  let last;
  while (state.status === 'active') {
    const { lane, right, elapsedMs } = play(state);
    last = await reply(api, run, state, state.lastStop ? -1 : lane, right, elapsedMs);
    state = last.state;
  }
  return last;
}

/** The siding whose front wagon helps the order most. */
function useful(state) {
  const score = (lane) => {
    const w = lane[0];
    if (!w) return -1;
    const open = (kind) => state.order.some((s) => !s.full && s.kind === kind);
    const tail = state.train.at(-1);
    return (open('chest') ? (w.chest ? 9 : lane.findIndex((x) => x.chest) > 0 ? 5 - lane.findIndex((x) => x.chest) : 0) : 0)
      + (open(w.topic) ? 4 : open('any') ? 2 : 0) + (tail && !tail.gold && tail.topic === w.topic ? 3 : 0) + (w.double ? 1 : 0);
  };
  const values = state.lanes.map(score);
  return values.indexOf(Math.max(...values));
}

async function pass(api, number) {
  const run = await api.start({ kind: 'level', level: number });
  if (run.type === 'yard') return playYard(api, run, (state) => ({ lane: useful(state), right: true }));
  if (run.type !== 'boss') return api.finish(run.runId, { right: 20, wrong: 0 });
  let { state } = run;
  let last;
  while (state.status === 'active') {
    const { said, big } = api.find(run.runId);
    last = await api.judge(run.runId, state.step, big ? said.findIndex((c) => c.lie) : said[0].lie ? 0 : 1);
    state = last.state;
  }
  return last;
}

test('the client never gets the right option before answering', async () => {
  const { api } = game();
  const run = await api.start({ kind: 'level', level: 1 });
  const text = JSON.stringify(run);
  assert.doesNotMatch(text, /"(why|order":\[\d|seats|answer|correct)/);
  const { question } = run.state.lanes[0][0];
  assert.equal(question.options.length, 4);
  assert.equal(run.state.lanes[0][1].question, undefined, 'what waits behind only shows its topic');
});

test('the same step sent twice gives the same reply and burns one coal', async () => {
  const { api } = game();
  const run = await api.start({ kind: 'level', level: 1 });
  const body = { step: 0, lane: 0, option: answerOf(api, run.runId, 0), elapsedMs: READ };
  const [a, b] = [await api.answer(run.runId, body), await api.answer(run.runId, body)];
  assert.deepEqual(a, b);
  assert.equal(b.state.coal, run.state.coal - 1);
  await assert.rejects(api.answer(run.runId, { ...body, step: 3 }), { code: 'step_mismatch' });
});

test('a flawless first station gives three stars, coins and the next one', async () => {
  const { api } = game();
  const { result } = await pass(api, 1);
  assert.deepEqual([result.won, result.stars, result.firstWin, result.next], [true, 3, true, 2]);
  assert.equal(result.coins, 10 + 3 * 5);
  assert.equal(result.gold, 1, 'the first golden wagon is in the first station');
  assert.equal(result.profile.today.learned, 3);
  assert.equal((await api.journey()).current, 2);
});

test('the whole world can be travelled, and a repeated win pays nothing new', async () => {
  const { api } = game();
  for (const s of STATIONS) {
    const { result } = await pass(api, s.number);
    assert.equal(result.won, true, s.title);
  }
  const { current, levels, free } = await api.journey();
  assert.deepEqual([current, free.title], [13, 'Tramo 1']);
  assert.ok(levels.every((l) => l.stars >= 2), levels.map((l) => l.stars).join());
  assert.equal((await pass(api, 1)).result.coins, 0);
});

test('a missed wagon goes with a rival and comes back two questions later with the same question', async () => {
  const { api } = game();
  await pass(api, 1);
  const run = await api.start({ kind: 'level', level: 2 });
  const asked = run.state.lanes[0][0].question;
  let feedback = await reply(api, run, run.state, 0, false);
  assert.equal(feedback.rival, 'laguna');
  assert.equal(feedback.right, api.byKey.get(asked.id).options[0]);
  assert.deepEqual(feedback.state.away.map((a) => [a.lane, a.turns, a.wagon.rival]), [[0, 2, 'laguna']]);
  feedback = await reply(api, run, feedback.state, 1, true);
  feedback = await reply(api, run, feedback.state, 1, true);
  const back = feedback.state.lanes[0][0];
  assert.deepEqual([back.question.id, back.rival, back.again], [asked.id, 'laguna', true]);
  feedback = await reply(api, run, feedback.state, 0, true);
  assert.deepEqual([feedback.repaired, feedback.recovered, feedback.from], [true, false, 'laguna'], 'the same day it only repairs the ride');
  assert.equal(api.player.facts[asked.id].wins, 0);
});

test('answering faster than anybody reads brings La Prisa', async () => {
  const { api } = game();
  const run = await api.start({ kind: 'level', level: 1 });
  assert.equal((await reply(api, run, run.state, 0, false, 700)).rival, 'prisa');
});

test('tomorrow the rival brings the wagon back, on its other side and without burning coal', async () => {
  const { api, later } = game();
  await pass(api, 1);
  const run = await api.start({ kind: 'level', level: 2 });
  const { id } = run.state.lanes[0][0].question;
  await playYard(api, run, (state) => ({ lane: 0, right: state.step > 0 }));
  assert.equal((await api.journey()).profile.due, 0);
  const { back: side = false } = api.player.facts[id];
  later(1);
  assert.equal((await api.journey()).profile.due, 1);
  const next = await api.start({ kind: 'level', level: 3 });
  const lane = next.state.lanes.findIndex(([w]) => w.free);
  assert.ok(lane >= 0, 'it waits in the front row');
  const wagon = next.state.lanes[lane][0];
  assert.deepEqual([wagon.question.id, wagon.since, wagon.wins, wagon.need], [id, 1, 0, 2]);
  const { text, back } = api.byKey.get(id);
  assert.equal(wagon.question.text, back && !side ? back.text : text);
  const feedback = await reply(api, next, next.state, lane, true);
  assert.deepEqual([feedback.freed, feedback.recovered, feedback.repaired, feedback.wins], [true, true, false, 1]);
  assert.equal(feedback.state.coal, next.state.coal);
});

test('a week later the rematch turns the wagon into steel', async () => {
  const { api, later } = game();
  const first = await api.start({ kind: 'level', level: 1 });
  await playYard(api, first, (state) => ({ lane: 0, right: state.step > 0 }));
  later(1);
  let run = await api.start({ kind: 'rematch' });
  assert.equal(run.state.lanes[0].length, 1);
  let feedback = await reply(api, run, run.state, 0, true);
  assert.equal(feedback.result.won, true);
  assert.equal(feedback.steel, false);
  later(3);
  await assert.rejects(api.start({ kind: 'rematch' }), { code: 'nothing_due' });
  later(3);
  run = await api.start({ kind: 'rematch' });
  feedback = await reply(api, run, run.state, 0, true);
  assert.equal(feedback.steel, true);
  assert.deepEqual([feedback.result.profile.steel, feedback.result.profile.held], [1, 0]);
});

test('whoever leaves a run halfway keeps the coins of the steel won in it, once', async () => {
  const { api } = game();
  const keys = api.bank.filter((q) => q.topic === 'sabor').slice(0, 2).map((q) => q.key);
  for (const key of keys) api.player.facts[key] = { ...lose(api.day() - 8, 'laguna'), wins: 1, dueDay: api.day() };
  const run = await api.start({ kind: 'rematch' });
  const { state, steel } = await reply(api, run, run.state, 0, true);
  assert.equal(steel, true);
  const { profile } = await api.abandon(run.runId);
  assert.deepEqual([profile.coins, profile.steel, profile.today.recovered], [10, 1, 1]);

  api.find(run.runId).status = 'active';
  const { result } = await reply(api, run, state, 0, true);
  assert.deepEqual([result.coins, result.recovered, result.profile.coins, result.profile.today.recovered], [20, 2, 20, 2]);
});

test('out of coal and one piece short, the question just learned is the last chance', async () => {
  for (const right of [true, false]) {
    const { api } = game();
    await pass(api, 1);
    const run = await api.start({ kind: 'level', level: 2 });
    // 6 coal for 4 pieces: three right and three wrong leave one missing.
    let { state } = run;
    for (const good of [true, true, true, false, false, false]) state = (await reply(api, run, state, state.lanes[0].length ? 0 : 1, good)).state;
    assert.deepEqual([state.status, state.ahead], ['active', 1]);
    assert.ok(state.lastStop.question);
    const { result, state: end } = await reply(api, run, state, -1, right);
    assert.deepEqual([result.won, result.stars, end.ahead], right ? [true, 1, 1] : [false, 0, 0]);
    assert.equal(Boolean(result.saved), right);
  }
});

test('whoever knew everything and still fell short is told what the order was missing', async () => {
  const { api } = game();
  for (let n = 1; n < 7; n++) await pass(api, n);
  const run = await api.start({ kind: 'level', level: 7 });
  // Always right, never two of the same topic in a row while there is another one: no golden wagon.
  const { result } = await playYard(api, run, ({ lanes, train }) => ({ lane: Math.max(0, lanes.findIndex(([w]) => w && w.topic !== train.at(-1)?.topic)), right: true }));
  assert.deepEqual([result.won, result.wrong, result.open], [false, 0, ['gold']]);
});

test('losing costs nothing: the same station waits with what was missed at the front, and later with more coal', async () => {
  const { api } = game();
  await pass(api, 1);
  const lost = async () => playYard(api, await api.start({ kind: 'level', level: 2 }), () => ({ lane: 0, right: false }));
  const { result } = await lost();
  assert.deepEqual([result.won, result.stars, result.short], [false, 0, 4]);
  const again = await api.start({ kind: 'level', level: 2 });
  assert.ok(again.state.lanes.some(([w]) => w.again && w.rival));
  assert.equal(again.state.coal, 6);
  await api.abandon(again.runId);
  await lost();
  const third = await api.start({ kind: 'level', level: 2 });
  assert.deepEqual([third.state.coal, third.level.gift], [7, 1]);
});

/** A question with two forms that do not read the same. */
const twofold = (api, topic) => api.bank.find((q) => q.topic === topic && q.back && q.back.text !== q.text);

/** The ride is one piece and one coal from its end. */
function nearlyOut(api, { runId }) {
  const run = api.find(runId);
  run.yard.order.forEach((slot, i) => { slot.full = i > 0; });
  run.yard.coal = 1;
  return run;
}

test('the last chance asks for the other side of what the player has just read', async () => {
  const { api } = game();
  reach(api, 5);
  const debt = twofold(api, 'ciencia');
  api.player.facts[debt.key] = lose(api.day() - 3, 'laguna');
  const run = await api.start({ kind: 'level', level: 5 });
  const lane = run.state.lanes.findIndex(([w]) => w.question.id === debt.key);
  assert.equal(run.state.lanes[lane][0].question.text, debt.back.text);
  nearlyOut(api, run);
  const { state } = await reply(api, run, run.state, lane, false);
  assert.deepEqual([state.lastStop.question.text, state.lastStop.turned], [debt.text, true]);
});

test('whoever does not want to be told keeps thinking: the same question without what they tried, and the answer on the platform', async () => {
  const { api } = game();
  await pass(api, 1);
  api.set({ answers: false });
  const run = await api.start({ kind: 'level', level: 2 });
  const { question: asked } = run.state.lanes[0][0];
  const tried = asked.options[[1, 2, 3].map((i) => (answerOf(api, run.runId, 0) + i) % 4)[0]];
  let feedback = await reply(api, run, run.state, 0, false);
  const { options, why } = api.byKey.get(asked.id);
  assert.equal(feedback.told, false);
  assert.ok(!['correctOption', 'right', 'why'].some((name) => name in feedback) && !JSON.stringify(feedback).includes(why), 'nothing in the reply gives it away');
  feedback = await reply(api, run, feedback.state, 1, true);
  assert.equal(feedback.told, true, 'whoever gets it right is told why');
  feedback = await reply(api, run, feedback.state, 1, true);
  const wagon = feedback.state.lanes[0][0];
  assert.deepEqual([wagon.question.id, wagon.question.text, wagon.tried, wagon.turned], [asked.id, asked.text, true, false]);
  assert.deepEqual(wagon.question.hidden.map((i) => wagon.question.options[i]), [tried]);
  const { result } = await playYard(api, { ...run, state: feedback.state }, () => ({ lane: 0, right: false }));
  assert.equal(result.facts.find((fact) => fact.right === options[0])?.why, why, 'the platform tells it');
});

test('the switches go with the progress, and broken ones start again', () => {
  let copy = null;
  const store = { load: () => copy, save: (text) => { copy = text; } };
  game({ store }).api.set({ music: false });
  assert.deepEqual(game({ store }).api.settings(), { music: false, effects: true, answers: true });
  copy = JSON.stringify({ ...JSON.parse(copy), settings: 'loud' });
  assert.deepEqual(game({ store }).api.settings(), { music: true, effects: true, answers: true });
});

test('the last chance is about this ride, not about what the ride before left on a siding', async () => {
  const { api } = game();
  reach(api, 5);
  const [old, now] = api.bank.filter((q) => q.topic === 'sabor').map((q) => q.key);
  api.player.facts[old] = lose(api.day() - 5, 'laguna');
  api.player.levels[5] = { stars: 0, tries: 1, missed: [{ key: old, back: false }] };
  const run = await api.start({ kind: 'level', level: 5 });
  assert.ok(run.state.lanes[0][0].again && run.state.lanes[2][0].topic === 'sabor');
  // Missed and taken back already.
  const { log, yard } = nearlyOut(api, run);
  log.push(...[false, true].map((right) => ({ key: now, back: false, right, recovered: false })));
  yard.missed = 1;
  const { state } = await reply(api, run, run.state, 2, true);
  assert.equal(state.lastStop.question.id, now);
});

test('the first two stations ask everybody the same, once, and nobody arrives without a trap', async () => {
  const [a, b] = [game({ seed: 1 }), game({ seed: 99 })];
  const seated = (api, run) => api.find(run.runId).yard.lanes.map((lane) => lane.map((w) => api.find(run.runId).seats[w.id]?.key));
  for (const { api } of [a, b]) assert.deepEqual(seated(api, await api.start({ kind: 'level', level: 1 }))[0].slice(0, 3), OPENING[1]);
  for (const key of [...OPENING[1], ...OPENING[2]]) assert.ok(a.api.byKey.has(key), key);
  reach(a.api, 2);
  const run = await a.api.start({ kind: 'level', level: 2 });
  assert.ok(seated(a.api, run).every((lane) => OPENING[2].includes(lane[1])), 'the second wagon of each siding');
  assert.ok(!JSON.stringify(run.state).includes(OPENING[2][3]), 'the screen does not know it yet');
  await a.api.abandon(run.runId);
  a.api.player.levels[2] = { stars: 0, tries: 1, missed: [] };
  assert.ok(!seated(a.api, await a.api.start({ kind: 'level', level: 2 })).flat().includes(OPENING[2][3]), 'only the first time');
});

test('the opening asks nothing twice, whatever was promised, known or missed before', async () => {
  for (const [name, set] of Object.entries({
    promised: ({ player: p }, key, day) => { p.teaser = { key, day: day - 1 }; },
    known: ({ player: p }, key, day) => { p.facts[key] = meet(day - 4); },
    missed: ({ player: p }, key, day) => { p.facts[key] = lose(day - 1, 'laguna'); },
  })) {
    for (const key of OPENING[2]) {
      const { api } = game();
      reach(api, 2);
      set(api, key, api.day());
      const { runId, state } = await api.start({ kind: 'level', level: 2 });
      assert.equal(Object.values(api.find(runId).seats).filter((seat) => seat.key === key).length, 1, `${key}, ${name}`);
      assert.ok(state.lanes.some(([w]) => w.wild && w.question.id === key), `${key}, ${name}: it goes first and says why`);
    }
  }
});

test('at the first station, with its single siding, all that was missed comes again', async () => {
  for (const right of [0, 1, 2]) {
    const { api } = game({ seed: right + 1 });
    let answers = 0;
    await playYard(api, await api.start({ kind: 'level', level: 1 }), () => ({ lane: 0, right: answers++ < right }));
    const missed = api.player.levels[1].missed.map(({ key }) => key);
    const { runId, state } = await api.start({ kind: 'level', level: 1 });
    const { seats, yard: { lanes: [siding] } } = api.find(runId);
    assert.deepEqual(missed.filter((key) => !Object.values(seats).some((seat) => seat.key === key)), [], `after ${right} right`);
    assert.ok(state.lanes[0][0].again && siding.filter((w) => w.wild).length <= 2);
  }
});

test('what was missed takes the wagons of its topics before anybody brings one more', async () => {
  for (const level of [10, 13, 17, 18]) {
    const { api } = game();
    reach(api, level);
    const { runId, state: { lanes } } = await api.start({ kind: 'level', level });
    await api.abandon(runId);
    const count = (topic) => lanes.flat().filter((w) => w.topic === topic).length;
    const deep = lanes.map((lane) => lane[2]).filter((w) => w && !w.double && !w.chest && count(w.topic) === 1).slice(0, 2).map((w) => w.topic);
    const away = Object.values(TOPICS).filter((topic) => !count(topic)).slice(0, 3);
    assert.ok(deep.length && away.length === 3);
    for (const topics of [[away[0], ...deep], away]) {
      const missed = topics.map((topic) => api.bank.find((q) => q.topic === topic).key);
      for (const key of missed) api.player.facts[key] = lose(api.day(), 'laguna');
      api.player.levels[level] = { stars: 0, tries: 1, missed: missed.map((key) => ({ key, back: false })) };
      const run = api.find((await api.start({ kind: 'level', level })).runId);
      const back = run.yard.lanes.flat().filter((w) => w.again);
      assert.deepEqual(back.map((w) => run.seats[w.id].key).sort(), [...missed].sort(), `station ${level}`);
      assert.deepEqual(back.filter((w) => w.wild).map((w) => w.topic).sort(), topics.filter((topic) => away.includes(topic)).sort(), `station ${level}: only what has no wagon there brings its own`);
      await api.abandon(run.id);
    }
  }
});

/** Every station before this one, won with two stars. */
function reach(api, number) {
  for (let n = 1; n < number; n++) api.player.levels[n] = { stars: 2 };
}

test('what the screen receives is enough to count the coal, also with wagons on their way back', async () => {
  let away = 0;
  for (const number of [1, 2, 3, 5, 7, 8, 10, 11, 13, 14]) {
    for (let seed = 1; seed <= 4; seed++) {
      const { api } = game({ seed });
      api.player.levels = Object.fromEntries(Array.from({ length: 14 }, (_, i) => [i + 1, { stars: 1 }]));
      const run = await api.start({ kind: 'level', level: number });
      const chance = seeded(seed * 31);
      await playYard(api, run, (state) => {
        assert.equal(coalAtBest(state), coalAtBest(api.find(run.runId).yard), `station ${number}, seed ${seed}, step ${state.step}`);
        away += state.away.length;
        assert.ok(!JSON.stringify(state.away).includes('question'), 'what comes back does not show its question');
        const lanes = [0, 1, 2].filter((i) => state.lanes[i]?.length);
        return { lane: lanes[Math.floor(chance() * lanes.length)], right: chance() < 0.55 };
      });
    }
  }
  assert.ok(away > 80, `${away} wagons on their way back`);
});

test('nobody is left at a station for good: from the second loss on, each kind gives way a little', async () => {
  const { api } = game();
  const see = async (n) => (await api.journey()).levels[n - 1];
  const lose = async (n) => {
    const run = await api.start({ kind: 'level', level: n });
    if (run.type === 'yard') return (await playYard(api, run, ({ lanes }) => ({ lane: lanes.findIndex((l) => l.length), right: false }))).result;
    if (run.type !== 'boss') return (await api.finish(run.runId, { right: 0, wrong: 9 })).result;
    let last = { state: run.state };
    while (last.state.status === 'active') {
      const { said, big } = api.find(run.runId);
      const answer = big ? said.findIndex((c) => c.lie) : said[0].lie ? 0 : 1;
      last = await api.judge(run.runId, last.state.step, big ? (answer + 1) % 4 : 1 - answer);
    }
    return last.result;
  };
  const kinder = { 3: ['coal', 1], 4: ['picks', 1], 6: ['seconds', 15], 9: ['seconds', 15], 12: ['pull', -1] };
  for (let n = 1; n <= 12; n++) {
    if (kinder[n]) {
      const [what, step] = kinder[n];
      const first = (await see(n))[what];
      const steps = [];
      for (let i = 0; i < 4; i++) { const { gift } = await lose(n); steps.push([gift, (await see(n))[what] - first]); }
      assert.deepEqual(steps, [[0, 0], [1, step], [2, 2 * step], [2, 2 * step]], `station ${n}`);
    }
    assert.ok((await pass(api, n)).result.won, `station ${n}`);
  }
  assert.equal((await see(6)).seconds, 60, 'a station that was won is itself again');

  api.player.levels[4] = { stars: 0, tries: 2 };
  const { runId } = await api.start({ kind: 'level', level: 4 });
  assert.ok((await api.finish(runId, { right: 12, wrong: 3 })).result.won, 'the extra pick counts');
});

test('each tool arrives as a gift at the station that needs it, and only three can be used in one ride', async () => {
  const { api } = game();
  assert.deepEqual((await api.start({ kind: 'level', level: 1 })).level.tools, []);
  reach(api, 2);
  const [, second] = (await api.journey()).levels;
  assert.deepEqual([second.tools, second.news], [['whistle'], { tool: 'whistle', gift: 3 }]);
  const run = await api.start({ kind: 'level', level: 2 });
  assert.equal(run.profile.tools.whistle, 3);
  await api.abandon(run.runId);
  assert.equal((await api.start({ kind: 'level', level: 2 })).profile.tools.whistle, 3, 'once');

  reach(api, 10);
  let { state, runId } = await api.start({ kind: 'level', level: 10 });
  const shown = { runId };
  assert.equal(state.toolsLeft, 3);
  const front = state.lanes[0][0];
  for (let n = 1; n <= 2; n++) await api.whistle(runId, 0, 0);
  ({ state } = await reply(api, shown, state, 0, true));
  assert.equal(api.player.facts[front.question.id].known, false, 'with help nobody knows whether it was known');
  const moved = await api.shunt(runId, 1, 1);
  assert.equal(moved.state.coal, state.coal);
  assert.equal(moved.state.lanes[1][0].id, state.lanes[1][1].id);
  assert.ok(moved.state.lanes[1][0].question);
  assert.equal(moved.state.toolsLeft, 0);
  assert.equal(moved.profile.tools.whistle, 1);
  await assert.rejects(api.whistle(runId, 1, 0), { code: 'not_allowed' });
});

test('a joker removes one wrong option, and another one can follow it while there is something to choose from', async () => {
  for (let seed = 1; seed <= 12; seed++) {
    const { api } = game({ seed });
    reach(api, 10);
    Object.assign(api.player, { given: ['whistle', 'brake', 'shunt'], tools: { whistle: 3, brake: 1, shunt: 0 } });
    const { runId } = await api.start({ kind: 'level', level: 10 });
    const { hidden: first } = await api.whistle(runId, 0, 0);
    await assert.rejects(api.brake(runId, 0, 0), { code: 'not_allowed' }, 'one kind of help for each question');
    const { hidden, profile } = await api.whistle(runId, 0, 0);
    assert.deepEqual([first.length, new Set(hidden).size, hidden[0], profile.tools.whistle], [1, 2, first[0], 1]);
    assert.ok(!hidden.includes(answerOf(api, runId, 0)), `seed ${seed}`);
    await assert.rejects(api.whistle(runId, 0, 0), { code: 'not_allowed' });
    assert.equal(api.player.tools.whistle, 1, 'what is refused is not spent');

    // What was tried before does not come back.
    const { seats, yard } = api.find(runId);
    const good = answerOf(api, runId, 2);
    const tried = (good + 1) % 4;
    seats[yard.lanes[2][0].id].hidden = [tried];
    const { hidden: more } = await api.whistle(runId, 0, 2);
    assert.deepEqual([more.length, more[0], more.includes(good)], [2, tried, false]);
  }
});

test('whoever was already past the station of the joker finds it at the next yard, and a ride of the first versions goes on', async () => {
  const { api } = game();
  reach(api, 4);
  assert.deepEqual((await api.journey()).levels.slice(0, 5).map(({ news }) => news?.tool ?? null), [null, 'whistle', 'whistle', null, 'whistle']);
  await api.start({ kind: 'level', level: 4 });
  assert.equal(api.player.tools.whistle, 0, 'a landslide has no questions to help with');
  reach(api, 5);
  const { runId } = await api.start({ kind: 'level', level: 5 });
  assert.equal(api.player.tools.whistle, 3);
  assert.ok((await api.journey()).levels.every(({ number, news }) => number >= 8 || !news), 'once');
  // Their whistle removed two options, and their brake left one less. Neither said what it was.
  const seat = api.find(runId).seats[api.find(runId).yard.lanes[0][0].id];
  const [a, b] = [0, 1, 2, 3].filter((i) => seat.order[i] !== 0);
  for (const hidden of [[a, b], [a]]) {
    Object.assign(seat, { helped: true, hidden });
    await assert.rejects(api.whistle(runId, 0, 0), { code: 'not_allowed' });
  }
});

test('the brake forgives one miss', async () => {
  const { api } = game();
  reach(api, 8);
  const run = await api.start({ kind: 'level', level: 8 });
  await api.brake(run.runId, 0, 0);
  const saved = await reply(api, run, run.state, 0, false);
  assert.deepEqual([saved.resolved, saved.state.coal, saved.state.step], [false, run.state.coal, 0]);
  const { hidden } = saved.state.lanes[0][0].question;
  assert.equal(hidden.length, 1);
  const twice = await api.answer(run.runId, { step: 0, lane: 0, option: hidden[0], elapsedMs: READ });
  assert.deepEqual([twice.resolved, twice.state.coal], [false, run.state.coal], 'an option that is gone cannot be missed');
  assert.equal((await reply(api, run, saved.state, 0, true)).wasCorrect, true);
});

test('help belongs to its question: it stays there if the ride is left, and a wagon that comes back has its four options again', async () => {
  for (let seed = 1; seed <= 8; seed++) {
    const { api } = game({ seed });
    reach(api, 8);
    api.player.tools = { whistle: 1, brake: 1, shunt: 0 };
    const run = await api.start({ kind: 'level', level: 8 });
    const [first, second] = run.state.lanes.map(([w]) => w.question.id);
    await api.whistle(run.runId, 0, 0);
    let { state } = await api.start({ kind: 'level', level: 8 });
    assert.deepEqual(state.lanes.map(([w]) => [w.question.helped, w.question.hidden.length]), [['whistle', 1], [false, 0], [false, 0]]);
    ({ state } = await reply(api, run, state, 1, true));
    assert.equal(api.player.facts[second].known, true, 'nobody helped with this one');

    ({ state } = await reply(api, run, state, 0, false));
    for (let i = 0; i < 2; i++) ({ state } = await reply(api, run, state, 2, true));
    const [back] = state.lanes[0];
    assert.deepEqual([back.question.id, back.question.helped, back.question.hidden], [first, false, []], `seed ${seed}`);

    await api.brake(run.runId, state.step, 0);
    const options = [0, 1, 2, 3].filter((i) => i !== answerOf(api, run.runId, 0));
    for (const option of options.slice(0, 2)) ({ state } = await api.answer(run.runId, { step: state.step, lane: 0, option, elapsedMs: READ }));
    if (state.status !== 'active' || state.lastStop) continue;
    for (let i = 0; i < 2; i++) ({ state } = await reply(api, run, state, 1, true));
    if (state.status === 'active' && !state.lastStop) assert.deepEqual(state.lanes[0][0].question.hidden, [], `seed ${seed}`);
  }
});

test('the daily express is the same for everybody, once a day, and one wagon counts as two', async () => {
  const [a, b] = [game({ seed: 1 }), game({ seed: 99 })];
  const topics = (run) => run.state.lanes[0].map((w) => w.topic);
  const [mine, theirs] = [await a.api.start({ kind: 'daily' }), await b.api.start({ kind: 'daily' })];
  assert.deepEqual(topics(mine), topics(theirs));
  assert.equal(mine.state.lanes[0][0].question.id, theirs.state.lanes[0][0].question.id);
  const result = await playLine(a.api, mine, { doubled: 1, wrong: [2] });
  assert.deepEqual([result.marks, result.doubleAt, result.points, result.best], [[true, true, false, true, true], 1, 5, 6]);
  assert.equal(result.coins, 0);
  const lazy = await playLine(b.api, theirs, { wrong: [0] });
  assert.deepEqual([lazy.doubleAt, lazy.points], [4, 5], 'unused, it goes to the last one');
  await assert.rejects(a.api.start({ kind: 'daily' }), { code: 'already_played' });
  assert.deepEqual((await a.api.journey()).daily.result.marks, result.marks);
  a.later(1);
  assert.notEqual((await a.api.start({ kind: 'daily' })).state.lanes[0][0].question.id, mine.state.lanes[0][0].question.id);
});

/** Plays the five of a line. @param wrong steps to miss @param doubled the step that counts as two */
async function playLine(api, run, { wrong = [], doubled = null } = {}) {
  let { state } = run;
  let last;
  while (state.status === 'active') {
    const answer = answerOf(api, run.runId, 0);
    last = await api.answer(run.runId, { step: state.step, lane: 0, option: wrong.includes(state.step) ? (answer + 1) % 4 : answer, elapsedMs: READ, double: state.step === doubled });
    state = last.state;
  }
  return last.result;
}

test('a challenge travels in its link: the same five, even with another bank, and both trains at the end', async () => {
  const { api: ana } = game({ seed: 1 });
  const sent = await playLine(ana, await ana.start({ kind: 'daily' }), { wrong: [2], doubled: 1 });
  assert.match(sent.dare, /^reto-[0-9a-z]+-11011-1-[0-9a-z]{20}$/);

  const luis = new Game({ seed: 9, now: () => NOON, questions: ana.bank.filter((q) => !ana.dailyKeys().includes(q.key) || sent.dare.includes(tagOf(q.key))).slice().reverse() });
  const dare = await luis.dare(`#${sent.dare}`);
  assert.deepEqual([dare.kind, dare.start, dare.points, dare.mine, dare.topics], ['line', 'daily', 5, null, sent.topics]);
  const run = await luis.start({ kind: dare.start, rival: dare });
  assert.ok(!JSON.stringify(run).includes('"versus"'), 'nobody sees what the other one missed before playing');
  const result = await playLine(luis, run);
  assert.deepEqual([result.points, result.versus.points, result.versus.marks], [6, 5, [true, true, false, true, true]]);
  assert.equal((await luis.journey()).daily.result.points, 6, 'it was the express of the day');
  assert.equal((await luis.dare(sent.dare)).mine.points, 6, 'the same link again only compares');
});

test('a link of another day still plays, apart from the express of the day', async () => {
  const { api: ana } = game();
  const sent = await playLine(ana, await ana.start({ kind: 'daily' }));
  const { api: luis } = game({ seed: 3, day: 4 });
  const dare = await luis.dare(sent.dare);
  assert.equal(dare.start, 'duel');
  const result = await playLine(luis, await luis.start({ kind: 'duel', rival: dare }), { wrong: [0] });
  assert.deepEqual([result.points, result.versus.points, result.day], [5, 6, ana.day()]);
  assert.equal((await luis.journey()).daily.result, null);
  assert.equal((await luis.dare(result.dare)).start, 'duel', 'the answer to an old challenge is still that challenge');

  const again = await luis.dare(sent.dare);
  assert.deepEqual([again.mine?.points, again.mine?.marks], [5, result.marks], 'the same link again only compares');
  await assert.rejects(luis.start({ kind: 'duel', rival: again }), { code: 'already_played' });
  assert.equal((await luis.journey()).profile.today.rides, 1);
});

test('the link of an express already done compares on any day, however it was played', async () => {
  const { api: ana } = game({ seed: 1, day: 1 }); // in Madrid it is already tomorrow
  const sent = await playLine(ana, await ana.start({ kind: 'daily' }), { wrong: [2] });

  const { api: luis, later } = game({ seed: 3 });
  const today = await playLine(luis, await luis.start({ kind: 'daily' }), { wrong: [0] });
  const dare = await luis.dare(sent.dare);
  assert.deepEqual([dare.start, dare.mine], ['duel', null]);
  const early = await playLine(luis, await luis.start({ kind: 'duel', rival: dare }), { wrong: [0, 1, 3] });

  later(1);
  assert.equal((await luis.journey()).daily.result?.points, early.points, 'they were the questions of this express');
  await assert.rejects(luis.start({ kind: 'daily' }), { code: 'already_played' });
  assert.equal((await luis.dare(today.dare)).mine?.points, today.points, 'the express of yesterday');
});

test('a challenge read before midnight and played after it leaves the express of the new day alone', async () => {
  const { api: ana } = game({ seed: 1 });
  const sent = await playLine(ana, await ana.start({ kind: 'daily' }), { wrong: [2] });
  const { api: luis, later } = game({ seed: 3 });
  const dare = await luis.dare(sent.dare);
  assert.equal(dare.start, 'daily');
  later(1);
  const result = await playLine(luis, await luis.start({ kind: dare.start, rival: dare }));
  assert.deepEqual([result.day, result.versus.points], [ana.day(), 5]);
  assert.equal((await luis.journey()).daily.result, null);
  assert.equal((await playLine(luis, await luis.start({ kind: 'daily' }))).day, luis.day());

  // «Tu viaje te espera», left open until the next day: that ride is over, and it is said.
  const { api: eva, later: sleep } = game({ seed: 4, day: 2 });
  const old = await eva.start({ kind: 'duel', rival: await eva.dare(sent.dare) });
  await reply(eva, old, old.state, 0, true);
  await eva.start({ kind: 'one', key: eva.bank[0].key });
  sleep(1);
  assert.equal((await eva.journey()).sent, null, 'yesterday is over');
  await assert.rejects(eva.start({ kind: 'duel' }), { code: 'not_found' });
  await assert.rejects(eva.start({ kind: 'one' }), { code: 'not_found' });
});

test('two friends sent the same five: the one to beat is the last link opened', async () => {
  const [{ api: ana }, { api: eva }, { api: luis, later }] = [game({ seed: 1 }), game({ seed: 2 }), game({ seed: 3 })];
  const first = await playLine(ana, await ana.start({ kind: 'daily' }));
  const second = await playLine(eva, await eva.start({ kind: 'daily' }), { wrong: [0, 1, 2, 3, 4] });
  for (const kind of ['daily', 'duel']) {
    const run = await luis.start({ kind, rival: await luis.dare(first.dare) });
    await reply(luis, run, run.state, 0, true);
    const result = await playLine(luis, await luis.start({ kind, rival: await luis.dare(second.dare) }));
    assert.deepEqual([result.points, result.versus.points], [6, 0], kind);
    luis.player.lines = {};
    later(1);
  }
});

test('«Esta me ganó» carries one question, and what is not a link of ours is nothing', async () => {
  const { api } = game();
  assert.equal(new Set(api.bank.map((q) => tagOf(q.key))).size, api.bank.length, 'every tag finds one question');
  const run = await api.start({ kind: 'level', level: 1 });
  await reply(api, run, run.state, 0, false);
  const { result } = await playYard(api, run, () => ({ lane: 0, right: true }));
  const [missed] = result.facts;
  assert.ok(missed.missed && !missed.dare.includes('sabor'), 'the link does not tell what it is about');

  const { api: luis } = game({ seed: 4 });
  const { kind, key } = await luis.dare(`#${missed.dare}`);
  const one = await luis.start({ kind, key });
  assert.equal(one.state.lanes[0][0].question.text, missed.text);
  const end = await reply(luis, one, one.state, 0, true);
  assert.deepEqual([end.result.kind, end.result.profile.today.rides, end.result.coins], ['one', 0, 0]);
  for (const text of ['', '#', '#reto-', '#esta-zzzz', '#reto-fz8-11011-1-aaaaaaaaaaaaaaaaaaaa', '#esta-<img>', `#${missed.dare}x`]) assert.equal(await luis.dare(text), null, text);
});

test('Don Embuste begins with what was missed, goes on with what was met, and leaves with what he makes you believe', async () => {
  const { api, later } = game();
  const keys = BANK.filter((q) => q.difficulty > 3).slice(0, 40).map((q) => q.key);
  const missed = keys.slice(0, 3);
  api.player.facts = Object.fromEntries(keys.map((key) => [key, missed.includes(key) ? lose(api.day(), 'laguna') : meet(api.day())]));
  api.player.levels = Object.fromEntries(STATIONS.slice(0, -1).map((s) => [s.number, { stars: 1 }]));

  const run = await api.start({ kind: 'level', level: STATIONS.length });
  let { state } = run;
  const said = [];
  let last;
  while (state.status === 'active') {
    const now = api.find(run.runId);
    said.push(...now.said.map((c) => c.key));
    const answer = now.big ? now.said.findIndex((c) => c.lie) : now.said[0].lie ? 0 : 1;
    const wrong = state.step === 1;
    last = await api.judge(run.runId, state.step, wrong ? 1 - answer : answer);
    if (wrong) { assert.match(last.truth, /^Es verdad/); said.believed = now.said[0].key; }
    state = last.state;
  }
  assert.deepEqual([...said.slice(0, 3)].sort(), [...missed].sort(), 'what was missed goes first');
  assert.ok(said.every((key) => keys.includes(key)), 'nothing that the player has not met');
  const [fact] = last.result.facts;
  assert.deepEqual([last.result.won, last.result.facts.length, fact.rival], [true, 1, 'embuste']);
  later(1);
  assert.ok(api.dueKeys().includes(said.believed), 'and it is in the next rematch');
});

test('a hundred fights against Don Embuste: never without a lie to tell, never one that is all truths', async () => {
  const { api } = game({ seed: 5 });
  api.player.levels = Object.fromEntries(STATIONS.map((s) => [s.number, { stars: 1 }]));
  api.player.facts = Object.fromEntries(BANK.slice(0, 30).map((q) => [q.key, meet(api.day())]));
  for (let fight = 0; fight < 100; fight++) {
    const run = await api.start({ kind: 'level', level: STATIONS.length });
    let { state } = run;
    let lies = 0;
    while (state.status === 'active') {
      const { said, big } = api.find(run.runId);
      assert.equal(said.filter((c) => c.lie).length, big ? 1 : Number(said[0].lie));
      lies += said.filter((c) => c.lie).length;
      ({ state } = await api.judge(run.runId, state.step, big ? said.findIndex((c) => c.lie) : said[0].lie ? 0 : 1));
    }
    assert.ok(lies >= 1);
  }
});

test('Don Embuste never gives away the question that opens tomorrow', async () => {
  const { api } = game();
  const [one, ...rest] = BANK.filter((q) => q.difficulty < 4);
  api.player.teaser = { key: one.key, day: api.day() };
  api.bank = [one, ...rest.slice(0, 30)];
  for (let i = 0; i < 40; i++) {
    const run = api.nextClaims({ step: i % 10, used: [] });
    assert.ok(!run.said.some(({ key }) => key === one.key));
  }
});

test('new questions in the bank change few daily rides', () => {
  const { api } = game();
  const small = new Game({ now: api.clock, questions: api.bank.filter((q, i) => i % 40 !== 0) });
  let same = 0;
  for (let d = 0; d < 60; d++) {
    same += Number(small.dailyKeys().join() === api.dailyKeys().join());
    for (const g of [small, api]) g.skipDays();
  }
  assert.ok(same > 40, `${same} of 60`);
});

test('a run left halfway is still there', async () => {
  const { api } = game();
  const run = await api.start({ kind: 'level', level: 1 });
  const { state } = await reply(api, run, run.state, 0, true);
  assert.deepEqual((await api.journey()).active, { kind: 'level', level: 1, title: 'Boca de Coco' });
  const again = await api.start({ kind: 'level', level: 1 });
  assert.equal(again.runId, run.runId);
  assert.deepEqual(again.state, state);
});

test('the first ride makes the day, won or lost, the third a great one, and the fifth offers once to leave it here', async () => {
  const { api, later } = game();
  const lose = async () => (await api.finish((await api.start({ kind: 'level', level: 4 })).runId, { right: 0, wrong: 9 })).result;
  reach(api, 4);
  const told = async (rides) => {
    const said = { dayMet: [], greatDay: [], closing: [] };
    for (let n = 1; n <= rides; n++) { const result = await lose(); for (const key of Object.keys(said)) if (result[key]) said[key].push(n); }
    return said;
  };
  assert.deepEqual(await told(13), { dayMet: [1], greatDay: [3], closing: [10] }, 'the first day has more to discover');
  let { profile } = await api.journey();
  assert.deepEqual([profile.today.rides, profile.days, profile.week.filter(Boolean).length, profile.week[profile.weekday]], [13, 1, 1, true]);
  later(1);
  assert.equal((await api.journey()).profile.today.rides, 0);
  assert.deepEqual(await told(9), { dayMet: [1], greatDay: [3], closing: [5] });
  ({ profile } = await api.journey());
  assert.equal(profile.days, 2);
});

test('after the goodbye the map rests until the next ride', async () => {
  const { api, later } = game();
  await pass(api, 1);
  assert.equal((await api.rest()).profile.today.resting, true);
  await api.start({ kind: 'level', level: 2 });
  assert.equal((await api.journey()).profile.today.resting, false);
  await api.rest();
  later(1);
  assert.equal((await api.journey()).profile.today.resting, false);
});

test('the first ride leaves a question for tomorrow, and tomorrow starts with it, alone', async () => {
  for (let seed = 1; seed <= 20; seed++) {
    const { api, later } = game({ seed });
    assert.equal((await api.journey()).teaser, null);
    const { result } = await pass(api, 1);
    const { teaser, suggest } = await api.journey();
    assert.ok(teaser && !/\b(est[aeo]s?)\b/i.test(teaser), teaser);
    assert.deepEqual([result.teaser, suggest], [teaser, 'level']);
    await assert.rejects(api.start({ kind: 'promise' }), { code: 'nothing_due' }, 'not before');
    for (const n of [2, 3]) await pass(api, n);
    assert.equal((await api.journey()).teaser, teaser, 'one a day');
    assert.ok(!api.player.facts[api.player.teaser.key], 'and nobody meets it before');

    later(seed % 3 + 1);
    assert.deepEqual([(await api.journey()).suggest, (await api.journey()).teaser], ['promise', null]);
    const run = await api.start({ kind: 'promise' });
    assert.deepEqual([run.type, run.state.lanes[0].length, run.state.lanes[0][0].promised, run.state.lanes[0][0].question.text], ['line', 1, true, teaser]);
    const last = await reply(api, run, run.state, 0, seed % 2 === 0);
    assert.deepEqual([last.result.kind, last.result.facts[0].text, last.result.dayMet, last.result.profile.today.rides], ['promise', teaser, false, 0]);
    assert.equal((await api.journey()).suggest, 'level');
    assert.equal(api.player.teaser, null);
    await pass(api, 4);
    assert.notEqual((await api.journey()).teaser, teaser);
  }
});

test('whoever goes straight to a station finds the promise there, however many rides come before', async () => {
  for (let seed = 1; seed <= 5; seed++) {
    const { api, later } = game({ seed });
    for (const n of [1, 2, 3]) await pass(api, n);
    const { teaser } = await api.journey();
    assert.ok(teaser);
    later(1);
    api.bank.slice(0, 5).forEach((q) => { api.player.facts[q.key] = lose(api.day() - 1, 'laguna'); });
    api.player.lines[api.day()] = null;
    await playYard(api, await api.start({ kind: 'rematch' }), () => ({ lane: 0, right: true }));
    await pass(api, 4);
    const station = async () => (await api.start({ kind: 'level', level: 5 })).state;
    const { id, question } = (await station()).lanes.flat().find((w) => w.promised);
    assert.equal(question.text, teaser, `seed ${seed}`);
    assert.equal((await api.journey()).suggest, 'promise', 'until it is answered');

    await playYard(api, await api.start({ kind: 'promise' }), () => ({ lane: 0, right: true }));
    const state = await station();
    const wagon = state.lanes.flat().find((w) => w.id === id);
    assert.deepEqual([wagon.promised, wagon.wild, wagon.free], [false, true, true], 'its wagon stays, with nothing left to keep');
    assert.ok(state.lanes.every(([w]) => w.question.text !== teaser), 'and asks something else');
    assert.deepEqual(await station(), state, 'once');
  }
});

test('what one ride asks leaves the station that waits, whatever its place in the siding', async () => {
  const { api } = game();
  reach(api, 5);
  const run = api.find((await api.start({ kind: 'level', level: 5 })).runId);
  for (const wagon of run.yard.lanes[0].slice(0, 3)) {
    const { key } = api.bank.find((q) => q.topic === wagon.topic && Object.values(run.seats).every((seat) => seat.key !== q.key) && !api.player.facts[q.key]);
    api.seat(run, wagon, key);
    await playYard(api, await api.start({ kind: 'one', key }), () => ({ lane: 0, right: true }));
    assert.ok(Object.values(run.seats).every((seat) => seat.key !== key));
  }
});

test('help that was paid for stays with its question, also when another ride asks it', async () => {
  const { api, later } = game();
  for (const n of [1, 2, 3, 4]) await pass(api, n);
  later(1);
  api.player.tools = { whistle: 1, brake: 0, shunt: 0 };
  const station = () => api.start({ kind: 'level', level: 5 });
  const { runId, state: { lanes } } = await station();
  const lane = lanes.findIndex(([w]) => w.promised);
  await api.whistle(runId, 0, lane);
  const front = async () => (await station()).state.lanes[lane][0];
  const before = await front();
  assert.deepEqual([before.promised, before.question.hidden.length], [true, 1]);
  await playYard(api, await api.start({ kind: 'promise' }), () => ({ lane: 0, right: true }));
  assert.deepEqual(await front(), before);
});

test('what a ride that waits has on board is not promised for tomorrow', async () => {
  const { api } = game();
  reach(api, 5);
  const { runId } = await api.start({ kind: 'level', level: 5 });
  const held = api.promise().key;
  api.player.facts[held] = meet(api.day());
  const other = api.promise().key;
  api.player.facts = Object.fromEntries(api.bank.filter(({ key }) => ![held, other].includes(key)).map(({ key }) => [key, meet(api.day())]));
  assert.ok(Array.from({ length: 20 }, () => api.promise().key).includes(held));
  Object.values(api.find(runId).seats)[0].key = held;
  assert.deepEqual(Array.from({ length: 20 }, () => api.promise().key), Array(20).fill(other));
});

test('the rematch is never what the day opens with, and it is offered once a day', async () => {
  const { api, later } = game();
  reach(api, 5);
  api.bank.slice(0, 40).forEach((q) => { api.player.facts[q.key] = lose(api.day() - 1, 'laguna'); });
  const offered = async () => (await api.journey()).suggest;
  const rematch = async () => (await playYard(api, await api.start({ kind: 'rematch' }), () => ({ lane: 0, right: true }))).result;
  assert.equal((await api.journey()).profile.due, 7, 'never more than fit in one');
  assert.equal(await offered(), 'level');
  await pass(api, 1);
  assert.equal(await offered(), 'rematch');
  const { recovered, profile } = await rematch();
  assert.deepEqual([recovered, profile.today.rides, profile.due], [7, 2, 7]);
  assert.equal(await offered(), 'level');
  assert.equal((await rematch()).recovered, 7, 'whoever wants more has it');
  later(1);
  api.player.teaser = null;
  await pass(api, 1);
  assert.equal(await offered(), 'rematch');
  assert.equal((await api.later()).suggest, 'level', '«Ahora no» is until tomorrow');
  await pass(api, 1);
  assert.equal(await offered(), 'level');
});

test('whoever comes back after some days finds the train as it was, and the stations easier until they go to sleep', async () => {
  const { api, later } = game();
  for (const n of [1, 2, 3, 4]) await pass(api, n);
  const coalOf = async () => { const { runId, state, level } = await api.start({ kind: 'level', level: 5 }); await api.abandon(runId); return [state.coal, level.gift, level.hints]; };
  assert.deepEqual(await coalOf(), [8, 0, false]);
  later(2);
  assert.deepEqual(await coalOf(), [8, 0, false], 'one day without playing is nothing');
  await pass(api, 1);
  later(3);
  const { profile, levels, suggest } = await api.journey();
  assert.deepEqual([profile.today.back, levels[4].coal, suggest], [true, 9, 'promise']);
  assert.deepEqual(await coalOf(), [9, 1, true]);
  await pass(api, 5);
  assert.equal((await api.journey()).profile.today.back, true);
  later(1);
  assert.deepEqual([(await api.journey()).profile.today.back, (await api.journey()).levels[6].coal], [false, 7]);
});

test('a ride taken up on another day is told with the coal that it left with', async () => {
  const { api, later } = game();
  reach(api, 5);
  api.player.days = [api.day() - 9];
  const run = await api.start({ kind: 'level', level: 5 });
  assert.deepEqual([run.level.gift, run.level.coal], [1, 9]);
  await reply(api, run, run.state, 0, true);
  api.player.days = [api.day()];
  later(1);
  const { level } = await api.start({ kind: 'level', level: 5 });
  assert.deepEqual([level.gift, level.coal, (await api.journey()).levels[4].coal], [1, 9, 8]);
});

test('whether the coal is enough depends on the wagons of the ride, not on what its station has today', async () => {
  const { api } = game();
  reach(api, 5);
  const { runId } = await api.start({ kind: 'level', level: 5 });
  const run = api.find(runId);
  const [front] = run.yard.lanes[0];
  const over = async (double) => {
    const behind = ['another', 'another', front.topic].map((topic, i) => ({ ...front, id: 90 + i, topic, double: double && i === 2 }));
    Object.assign(run.yard, { coal: 2, lanes: [[front, ...behind]], order: [1, 2, 3].map(() => ({ kind: front.topic, full: false })) });
    return (await api.start({ kind: 'level', level: 5 })).state.over;
  };
  assert.deepEqual([await over(true), await over(false)], [false, true]);
});

test('midnight in the middle of a ride takes nothing away of what was given at its start', async () => {
  const { api, later } = game();
  await pass(api, 1);
  reach(api, 4);
  later(3);
  const { runId, level } = await api.start({ kind: 'level', level: 4 });
  assert.deepEqual([level.picks, level.gift], [4, 1]);
  later(1);
  assert.equal((await api.finish(runId, { right: 12, wrong: 3 })).result.won, true);
});

test('against the clock there is a mark to beat, the same for every station of its kind', async () => {
  const { api } = game();
  reach(api, 9);
  const run = async (level, right) => (await api.finish((await api.start({ kind: 'level', level })).runId, { right, wrong: 0 })).result.record;
  assert.deepEqual(await run(6, 12), { before: 0, now: 12 });
  assert.equal(await run(6, 12), null);
  assert.deepEqual(await run(6, 14), { before: 12, now: 14 });
  assert.deepEqual(await run(9, 5), { before: 0, now: 5 }, 'also in a ride that is lost');
  assert.deepEqual((await api.journey()).levels.map((l) => l.record).filter(Boolean), [14, 5]);
});

test('the screen knows how many stars the ride is heading for, and the hinted sidings lead there', async () => {
  let drops = 0;
  for (const number of [1, 2, 3, 5, 7, 8, 10, 11]) {
    for (let seed = 1; seed <= 6; seed++) {
      const { api } = game({ seed });
      reach(api, 12);
      api.player.levels[number] = { stars: 0, tries: 3 };
      const wise = await api.start({ kind: 'level', level: number });
      const { ahead } = wise.state;
      assert.ok(ahead >= 1 && wise.state.good.length, `station ${number}`);
      let least = ahead;
      const last = await playYard(api, wise, (state) => { assert.ok(state.ahead >= least, `station ${number}: ${state.ahead} after ${least}`); least = state.ahead; return { lane: state.good[0], right: true }; });
      assert.ok(last.result.stars >= ahead && last.result.stars === last.state.ahead, `station ${number}`);

      api.player.levels[number] = { stars: 0, tries: 0 };
      const clumsy = await api.start({ kind: 'level', level: number });
      const { result, state } = await playYard(api, clumsy, ({ step, lanes, ...now }) => { drops += Number(now.ahead < 3); return { lane: lanes.findIndex((l) => l.length), right: step % 3 > 0 }; });
      assert.equal(state.ahead, result.stars);
      if (number > 4) assert.equal(clumsy.state.good, null, 'where choosing is the game nobody tells');
    }
  }
  assert.ok(drops > 40, `${drops}`);
});

test('the first yard of the day starts with something already known, in its other form', async () => {
  const { api, later } = game();
  const first = await pass(api, 1);
  assert.equal(first.result.won, true);
  later(1);
  const soon = await api.start({ kind: 'level', level: 2 });
  assert.ok(!soon.state.lanes.flat().some((w) => w.warm), 'not the day after');
  await api.abandon(soon.runId);
  later(3);
  api.player.teaser = null;
  const run = await api.start({ kind: 'level', level: 2 });
  const lane = run.state.lanes.findIndex(([w]) => w.warm);
  const wagon = run.state.lanes[lane][0];
  assert.ok(api.player.facts[wagon.question.id].known);
  const { back } = api.byKey.get(wagon.question.id);
  if (back) assert.equal(wagon.question.text, back.text);
  const feedback = await reply(api, run, run.state, lane, false);
  assert.equal(feedback.rival, 'olvido');
  assert.ok(!(await api.start({ kind: 'level', level: 1 })).state.lanes.flat().some((w) => w.warm), 'once a day');
});

test('steel is never lost: a miss clouds it, and two wins clear it', async () => {
  const { api, later } = game();
  const { key } = api.bank[0];
  api.player.facts[key] = { ...meet(api.day()), steelDay: api.day() };
  later(30);
  const today = api.day();
  api.player.facts[key] = learn(api.player.facts[key], { right: false, day: today, rival: 'olvido' });
  const { profile, steel } = await api.train();
  assert.deepEqual([profile.steel, profile.cloudy, steel[0].cloudy], [1, 1, true]);
  for (const wait of [1, 6]) {
    later(wait);
    const run = await api.start({ kind: 'rematch' });
    await reply(api, run, run.state, 0, true);
  }
  assert.deepEqual([(await api.train()).profile.steel, (await api.train()).profile.cloudy], [1, 0]);
});

test('Don Soleno only asks about what happened, and never the same kind twice in a row', async () => {
  const { api } = game();
  reach(api, 5);
  const kinds = [];
  for (let n = 0; n < 24; n++) {
    const run = await api.start({ kind: 'level', level: 5 });
    let { state } = run;
    const taken = [];
    while (!state.visit) { taken.push(state.lanes[0][0].topic); ({ state } = await reply(api, run, state, 0, true)); }
    const { visit } = api.find(run.runId);
    assert.equal(state.step, 3);
    assert.equal(new Set(state.visit.options).size, 4);
    assert.ok(!JSON.stringify(state.visit).includes('right'));
    const seen = run.shows.map((s) => ({ 'balloon-red': 'Rojo', 'balloon-blue': 'Azul', 'balloon-green': 'Verde', 'balloon-yellow': 'Amarillo' }[s.sight]));
    assert.ok(run.shows.every((s) => s.step < state.step), 'everything has crossed before he comes');
    const expected = { colour: seen[0], first: seen[0], count: String(seen.length), wagon: FLAVORS[taken[0]].name }[visit.kind];
    const { wasCorrect, coins, state: after } = await api.inspect(run.runId, state.visit.options.indexOf(expected));
    assert.deepEqual([wasCorrect, coins, after.visit], [true, n ? 0 : 5, null], `${visit.kind}: he pays once at a station, however many times it is started`);
    kinds.push(visit.kind);
    await api.abandon(run.runId);
  }
  assert.ok(kinds.every((k, i) => k !== kinds[i - 1]));
  assert.equal(new Set(kinds).size, 4);
});

test('Don Soleno pays the first time at each station, and nothing at the ones already won', async () => {
  const { api } = game();
  reach(api, 11);
  const paid = [];
  for (const number of [7, 5, 10, 11, 7, 11]) {
    const run = await api.start({ kind: 'level', level: number });
    let { state } = run;
    while (!state.visit) ({ state } = await reply(api, run, state, state.lanes.findIndex((lane) => lane.length), true));
    const { visit } = api.find(run.runId);
    paid.push((await api.inspect(run.runId, visit.options.indexOf(visit.right))).coins);
    await api.abandon(run.runId);
  }
  assert.deepEqual(paid, [0, 0, 0, 5, 0, 0]);
});

test('Don Embuste has something to say with the questions as they are', async () => {
  for (let seed = 1; seed <= 10; seed++) {
    const api = new Game({ seed, now: () => NOON });
    reach(api, STATIONS.length);
    assert.equal((await pass(api, STATIONS.length)).result.won, true);
  }
});

test('Don Embuste keeps his lies new for as long as he can, and never runs out of words', async () => {
  const { api } = game();
  reach(api, 12);
  const lies = [];
  for (let i = 0; i < 40; i++) {
    const run = await api.start({ kind: 'level', level: 12 });
    let { state } = run;
    while (state.status === 'active') {
      const { said, big } = api.find(run.runId);
      assert.equal(said.length, big ? 4 : 1);
      if (big) assert.equal(said.filter((c) => c.lie).length, 1);
      lies.push(...said.filter((c) => c.lie).map((c) => c.text));
      assert.ok(!JSON.stringify(state).includes('"lie"'));
      state = (await api.judge(run.runId, state.step, 9)).state;
    }
    assert.equal(state.status, 'lost');
  }
  const fresh = new Set(lies).size;
  assert.ok(fresh >= 30, `${fresh} lies`);
  assert.equal(new Set(lies.slice(0, fresh - 4)).size, fresh - 4, 'the new ones go first');
});

test('the days of travel never stop counting, and what is kept of them does not grow for ever', async () => {
  const { api, later } = game();
  let days;
  for (let n = 0; n < 450; n++) {
    ({ profile: { days } } = await playLine(api, await api.start({ kind: 'daily' })));
    later(1);
  }
  assert.equal(days, 450);
  const size = JSON.stringify(api.player).length;
  for (let n = 0; n < 50; n++) { await playLine(api, await api.start({ kind: 'daily' })); later(1); }
  assert.ok(JSON.stringify(api.player).length < size * 1.02, 'fifty days more take no more room');
});

test('a flight to the west, or a clock put right, does not count one day twice', async () => {
  const { api, later } = game();
  reach(api, 4);
  let days;
  for (const step of [1, -1, 1, 0]) {
    ({ result: { profile: { days } } } = await api.finish((await api.start({ kind: 'level', level: 4 })).runId, { right: 0, wrong: 9 }));
    later(step);
  }
  assert.equal(days, 2);

  // A ride with the clock a month ahead leaves its question for a day that is a month away.
  api.player.teaser = null;
  later(30);
  await pass(api, 1);
  const { teaser } = await api.journey();
  assert.ok(teaser);
  later(-30);
  assert.equal((await api.journey()).teaser, teaser, 'it waits for tomorrow, whatever the clock said');
  later(1);
  assert.equal((await api.journey()).suggest, 'promise');

  const run = await api.start({ kind: 'level', level: 4 });
  later(-1);
  await api.finish(run.runId, { right: 0, wrong: 9 });
  assert.equal((await api.diary()).trips.at(-1).seconds, 0);
});

test('the map that went to sleep wakes up with a ride, also with one that was left halfway, and not with one that cannot leave', async () => {
  const { api } = game();
  await pass(api, 1);
  await api.rest();
  await assert.rejects(api.start({ kind: 'level', level: 9 }), { code: 'level_locked' });
  assert.equal((await api.journey()).profile.today.resting, true);
  const run = await api.start({ kind: 'level', level: 2 });
  await reply(api, run, run.state, 0, true);
  assert.equal((await api.rest()).profile.today.resting, true);
  assert.equal((await api.start({ kind: 'level', level: 2 })).profile.today.resting, false);
});

test('the diary keeps a line for each ride that ends, and for each rematch put away', async () => {
  const { api, clock } = game();
  const run = await api.start({ kind: 'level', level: 1 });
  clock.at += 95000;
  await playYard(api, run, (state) => ({ lane: useful(state), right: true }));
  await api.later();
  await api.start({ kind: 'level', level: 2 });
  const { trips, current, stations } = await api.diary();
  assert.deepEqual([current, stations], [2, 12]);
  assert.deepEqual(trips.map(({ kind, number, won, stars, seconds }) => [kind, number, won, stars, seconds]), [['level', 1, true, 3, 95], ['later', 0, false, 0, 0]], 'a ride left halfway is not in it');
});

test('what a friend sent and was left halfway has a door on the map until it is over', async () => {
  const [{ api: ana }, { api: luis, later }] = [game({ seed: 1 }), game({ seed: 3 })];
  const { dare } = await playLine(ana, await ana.start({ kind: 'daily' }), { wrong: [1] });
  assert.equal((await luis.journey()).sent, null);
  later(1);
  const run = await luis.start({ kind: 'duel', rival: await luis.dare(dare) });
  // The pause says that the ride waits, also before the first answer.
  assert.deepEqual((await luis.journey()).sent, { kind: 'duel', title: 'el reto' });
  const back = await luis.start({ kind: 'duel' });
  assert.equal(back.runId, run.runId);
  later(0.01);
  const one = await luis.start({ kind: 'one', key: luis.bank[0].key });
  assert.deepEqual((await luis.journey()).sent, { kind: 'one', title: 'la pregunta que te mandaron' }, 'the last one that was opened');
  await playLine(luis, one);
  assert.equal((await luis.journey()).sent.kind, 'duel');
  assert.equal((await playLine(luis, back)).versus.day, ana.day(), 'still against the same friend');
  assert.equal((await luis.journey()).sent, null);
});

test('coins buy tools and paint, never the way on', async () => {
  const { api } = game();
  assert.deepEqual(Object.keys((await api.journey()).shop), ['whistle', 'brake', 'shunt', 'paints']);
  await assert.rejects(api.buy({ item: 'whistle' }), { code: 'not_found' }, 'not before it is needed');
  reach(api, 10);
  await assert.rejects(api.buy({ item: 'whistle' }), { code: 'no_coins' });
  api.player.coins = 50;
  const { profile } = await api.buy({ item: 'shunt' });
  assert.deepEqual([profile.coins, profile.tools.shunt], [0, 1]);
  await assert.rejects(api.buy({ item: 'coal' }), { code: 'not_found' });
});

test('the progress is saved after every step and read again', async () => {
  let copy = null;
  const store = { load: () => copy, save: (text) => { copy = text; } };
  const { api } = game({ store });
  const run = await api.start({ kind: 'level', level: 1 });
  const { state } = await reply(api, run, run.state, 0, true);
  const { api: later } = game({ store, seed: 3 });
  const again = await later.start({ kind: 'level', level: 1 });
  assert.deepEqual(again.state, state);
  assert.equal(later.player.saves, 3);
  copy = '{"broken';
  assert.equal(game({ store }).api.player.rides, 0);
});

test('after the last station the line goes on, one order after another', async () => {
  const { api } = game();
  for (const { number } of STATIONS) api.player.levels[number] = { stars: 1 };
  let { free, current, levels } = await api.journey();
  assert.deepEqual([current, levels.length, free.number, free.free, free.title], [13, 12, 13, 1, 'Tramo 1']);
  await assert.rejects(api.start({ kind: 'level', level: 14 }), { code: 'level_locked' });
  const { result } = await pass(api, 13);
  assert.deepEqual([result.won, result.firstWin, result.next, result.coins], [true, true, 14, 10 + result.stars * 5]);
  assert.equal(result.profile.today.rides, 1);
  ({ free, current } = await api.journey());
  assert.deepEqual([current, free.free], [14, 2]);

  const run = await api.start({ kind: 'level', level: 14 });
  await reply(api, run, run.state, 0, true);
  assert.deepEqual((await api.journey()).active, { kind: 'level', level: 14, title: 'la Vía libre' });
});

test('every stretch of the open line has somebody who asks for it, and nobody asks twice in a row', () => {
  let last = null;
  const yards = [];
  for (let n = 1; n <= BOARDS.length * 3; n++) {
    const { number, title, says, need, inspector, type, lanes } = freeStation(STATIONS.length + n);
    const [who, ask, thanks] = says;
    assert.deepEqual([number, title], [STATIONS.length + n, `Tramo ${n}`]);
    assert.ok(figure(who).startsWith('<svg'));
    assert.notEqual(who, last, `stretch ${n}`);
    assert.ok(!/[{}]|undefined/.test(ask + thanks), ask);
    assert.ok(ask.length <= 110 && thanks.length <= 70, `${ask.length} ${ask}`);
    assert.equal(type === 'yard', n % 4 > 0);
    if (type === 'yard') { assert.equal(Boolean(inspector), yards.length % 2 === 1); assert.ok(Object.keys(need).length); yards.push(lanes); }
    last = who;
  }
  assert.deepEqual(yards.slice(0, BOARDS.length), BOARDS.map((b) => b.lanes), 'no board is left out');
  assert.deepEqual(yards.slice(BOARDS.length, 2 * BOARDS.length), yards.slice(0, BOARDS.length), 'and they start over');
});

test('on the open line the cards come in and what the map taught comes back, with Don Embuste every twelve', async () => {
  const { api } = game();
  reach(api, 13);
  const types = [];
  for (let n = 1; n <= 24; n++) {
    const { free } = await api.journey();
    types.push(free.type);
    if (free.type === 'yard') { api.player.levels[12 + n] = { stars: 1 }; continue; }
    const { result } = await pass(api, 12 + n);
    assert.deepEqual([result.won, result.type, result.next], [true, free.type, 13 + n]);
  }
  assert.deepEqual(types.filter((type) => type !== 'yard'), ['cards', 'rocks', 'boss', 'till', 'pairs', 'boss']);
  assert.ok(types.every((type, i) => (type === 'yard') === ((i + 1) % 4 > 0)));
});

test('the calendar of the express: five topics from easy to hard, and no question again in two months', () => {
  const { api } = game();
  const days = EXPRESS.days.map((tags) => keysOf(tags, (tag) => api.byTag.get(tag)));
  assert.ok(days.length >= 300);
  const last = new Map();
  days.forEach((keys, day) => {
    const five = keys.map((key) => api.byKey.get(key));
    assert.ok(five.every(Boolean), `day ${day}`);
    assert.equal(new Set(five.map((q) => q.topic)).size, 5);
    assert.ok(five.every((q, i) => q.difficulty <= 3 && (!i || q.difficulty >= five[i - 1].difficulty)), `day ${day}`);
    for (const key of keys) { assert.ok(day - (last.get(key) ?? -Infinity) > 60, `${key} after ${day - last.get(key)} days`); last.set(key, day); }
  });
  assert.deepEqual(api.dailyKeys(), days[api.day() - EXPRESS.from]);
  assert.equal(new Set(api.dailyKeys(EXPRESS.from + days.length + 5)).size, 5, 'after the last page it still leaves');
});

test('a ride whose question is not in the bank any more is over, and the express of the day can start again', async () => {
  let copy = null;
  const store = { load: () => copy, save: (text) => { copy = text; } };
  const { api } = game({ store });
  const level = await api.start({ kind: 'level', level: 1 });
  const daily = await api.start({ kind: 'daily' });
  await reply(api, level, level.state, 0, true);
  const gone = [level.state.lanes[0][0].question.id, daily.state.lanes[0][0].question.id];
  const { api: later } = game({ store, seed: 3, questions: BANK.filter((q) => !gone.includes(q.key)) });
  assert.deepEqual(later.player.runs, {});
  assert.equal((await later.journey()).active, null);
  assert.equal((await later.start({ kind: 'level', level: 1 })).state.step, 0);
  assert.equal((await later.start({ kind: 'daily' })).state.step, 0);

  const { api: same } = game({ store });
  assert.equal(same.player.runs.level.id, later.player.runs.level.id, 'with its questions, a ride goes on');
});

test('a save that got broken opens, and only what is broken starts again', async () => {
  let copy = null;
  const store = { load: () => copy, save: (text) => { copy = text; } };
  const { api } = game({ store });
  for (const n of [1, 2, 3]) await pass(api, n);
  await playYard(api, await api.start({ kind: 'daily' }), (state) => ({ lane: 0, right: state.step < 3 }));
  await playYard(api, await api.start({ kind: 'level', level: 3 }), () => ({ lane: 0, right: false }));
  const left = await api.start({ kind: 'level', level: 2 });
  await reply(api, left, left.state, 0, false);
  const good = copy;
  const [fact] = Object.keys(api.player.facts);
  const lost = { levels: [1, api.player.coins], 'levels 3': [3, api.player.coins], coins: [4, 0] };
  const harms = [
    ...['runs', 'levels', 'facts', 'days', 'lines', 'trips', 'form', 'best', 'given', 'tools', 'paints', 'heard', 'today', 'offset', 'coins'].flatMap((name) => [null, 'x', name === 'days' ? {} : null].map((value) => [name, (p) => { p[name] = value; }])),
    ...[null, 'x', {}].map((value) => ['missed', (p) => { p.levels[3].missed = value; }]),
    ['levels 3', (p) => { p.levels[3] = null; }], ['a fact', (p) => { p.facts[fact] = null; }], ['a run', (p) => { p.runs.level = null; }], ['a run nowhere', (p) => { p.runs.level.number = null; }],
    ['a run without sidings', (p) => { p.runs.level.yard.lanes = 5; }], ['a run without a log', (p) => { p.runs.level.log = 7; }],
    ['a run without questions', (p) => { delete p.runs.level.seats; }], ['a run with one question less', (p) => { delete p.runs.level.seats[p.runs.level.yard.lanes[0][0].id]; }],
  ];
  for (const [name, harm] of harms) {
    const save = JSON.parse(good);
    harm(save);
    copy = JSON.stringify(save);
    const { api: opened } = game({ store, seed: 5 });
    const { current, active, profile } = await opened.journey();
    assert.deepEqual([current, profile.coins], lost[name] ?? [4, api.player.coins], name);
    await opened.train();
    await opened.diary();
    const run = await opened.start({ kind: 'level', level: active?.level ?? current });
    if (run.type === 'yard') await playYard(opened, run, (state) => ({ lane: useful(state), right: true })); else await opened.finish(run.runId, { right: 20, wrong: 0 });
  }
});

test('whoever closes the game at any moment of any ride finds it as it was', async () => {
  const random = seeded(3);
  const seen = { active: 0, last: 0, over: 0 };
  const same = (api, where) => {
    const text = JSON.stringify(api.player);
    assert.deepEqual(new Game({ store: { load: () => text, save: () => {} } }).player, JSON.parse(text), where);
  };
  for (let seed = 1; seed <= 6; seed++) {
    const { api, later } = player(seed, 14);
    for (let day = 0; day < 2; day++, later(2)) {
      for (const what of [{ kind: 'daily' }, ...[2, 3, 5, 8, 10, 11, 12, 14].map((level) => ({ kind: 'level', level })), { kind: 'rematch' }]) {
        if (what.kind === 'rematch' && !api.dueKeys().length) continue;
        await ride(api, what, random, 0.6, (state) => { seen[state.lastStop ? 'last' : 'active'] += 1; same(api, `${JSON.stringify(what)}, step ${state.step}`); });
        seen.over += 1;
        same(api, `${JSON.stringify(what)}, at its end`);
      }
    }
  }
  assert.ok(seen.active > 300 && seen.last > 3 && seen.over > 80, JSON.stringify(seen));
});

test('what cannot be opened at all stays aside, and the game starts again', async () => {
  class Worse extends Game { tidy() { throw new TypeError('a mistake of a new version'); } }
  for (const [opened, text, count] of [[Game, '{"coins":4,"saves":90', 1], [Worse, '{"coins":4}', 1], [Worse, '{"coins":4,"saves":90}', 91]]) {
    const kept = [];
    let copy;
    const store = { load: () => text, save: (now) => { copy = now; }, aside: (broken) => kept.push(broken) };
    const { current, profile } = await new opened({ store, now: () => NOON, questions: BANK }).journey();
    assert.deepEqual([kept, current, profile.coins], [[text], 1, 0]);
    assert.equal(JSON.parse(copy).saves, count, 'of two copies the app keeps the one that was written more times: the new game goes on counting');
  }
});

test('a copy brings back everything on another phone, and what is no copy brings nothing', async () => {
  const { api: old } = game({ seed: 9 });
  reach(old, 5);
  await pass(old, 5);
  old.player.coins = 340;
  old.set({ music: false });
  const text = old.copy();
  const sums = { stations: 5, stars: old.sums().stars, coins: 340, day: old.day() };
  assert.ok(sums.stars > 5);

  let kept = null;
  const { api } = game({ seed: 2, store: { load: () => kept, save: (all) => { kept = all; } } });
  await pass(api, 1);
  api.player.saves = 5000;
  assert.deepEqual(api.readCopy(text), sums);
  assert.equal(api.sums().stations, 1, 'reading it changes nothing');
  const { profile } = await api.bringCopy(text);
  assert.deepEqual([profile.coins, api.sums(), api.settings().music], [340, sums, false]);
  assert.ok(JSON.parse(kept).saves > 5000, 'the app keeps the copy with more saves');
  assert.deepEqual({ ...JSON.parse(kept), saves: 0 }, { ...JSON.parse(text), saves: 0, today: JSON.parse(kept).today });
  assert.equal((await game({ store: { load: () => kept, save() {} } }).api.journey()).current, 6);

  for (const wrong of ['', 'hello', '7', '[]', 'null', '{}', '{"saves":4}', '{"saves":4,"levels":[]}', '{"name":"another game","levels":{}}', text.slice(0, -40)]) {
    assert.equal(api.readCopy(wrong), null, wrong.slice(0, 40));
    await assert.rejects(api.bringCopy(wrong), { code: 'bad_copy' });
  }
  assert.deepEqual(api.sums(), sums);
});

test('the age said on a phone stays there, whatever copy comes', async () => {
  const { api: grown } = game({ seed: 9 });
  await pass(grown, 1);
  await grown.tellAge({ year: 1980, month: 3 });
  const { api: child } = game({ seed: 2 });
  await child.tellAge({ year: 2020, month: 5 });
  assert.equal((await child.bringCopy(grown.copy())).profile.age, 'child');
  const { api: fresh } = game({ seed: 3 });
  assert.equal((await fresh.bringCopy(grown.copy())).profile.age, 'adult', 'on a new phone it comes with the rest');
});

test('a save of another version opens: what was missed may be gone, and a station may be something else', async () => {
  let copy = null;
  const store = { load: () => copy, save: (text) => { copy = text; } };
  const { api } = game({ store });
  await pass(api, 1);
  const lost = await api.start({ kind: 'level', level: 2 });
  await playYard(api, lost, () => ({ lane: 0, right: false }));
  const missed = api.player.levels[2].missed.map(({ key }) => key);
  assert.equal(missed.length, 3);
  const { api: later } = game({ store, seed: 3, questions: BANK.filter((q) => !missed.includes(q.key)) });
  const { profile } = await later.journey();
  const held = Object.entries(api.player.facts).filter(([key, fact]) => fact.rival && !missed.includes(key)).length;
  assert.deepEqual([profile.held, Object.values(profile.rivals).reduce((sum, n) => sum + n)], [held, held], 'a rival holds nothing that is not there');
  assert.equal((await later.start({ kind: 'level', level: 2 })).state.step, 0);

  reach(later, 16);
  const yard = await later.start({ kind: 'level', level: 15 });
  await reply(later, yard, yard.state, 0, true);
  later.player.runs.level.number = 16;
  later.save();
  const { api: now } = game({ store, seed: 4 });
  assert.equal((await now.journey()).active, null);
  assert.equal((await now.start({ kind: 'level', level: 16 })).type, 'cards');

  // A ride may have asked for the other form of a question that has only one in a newer bank.
  const { key, text } = twofold(now, 'ciencia');
  now.player.facts = { [key]: lose(now.day() - 3, 'laguna') };
  await now.start({ kind: 'rematch' });
  const { api: poorer } = game({ store, questions: BANK.map((q) => (q.key === key ? { ...q, back: undefined } : q)) });
  assert.equal((await poorer.start({ kind: 'rematch' })).state.lanes[0][0].question.text, text);

  now.player.today = { day: now.day(), rides: 2 };
  now.save();
  assert.deepEqual((await game({ store, seed: 5 }).api.journey()).profile.today, { rides: 2, learned: 0, recovered: 0, back: false, resting: false, great: 3 });
});
