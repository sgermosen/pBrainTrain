import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FLAVORS } from '../js/art/sprites.js';
import { learn, lose, meet } from '../js/core/memory.js';
import { seeded } from '../js/core/random.js';
import { coalAtBest } from '../js/core/yard.js';
import { tagOf } from '../js/engine/dare.js';
import { Game } from '../js/engine/game.js';
import { OPENING } from '../js/engine/opening.js';
import { figure } from '../js/art/cast.js';
import { BOARDS } from '../js/engine/boards.js';
import { freeStation } from '../js/engine/free.js';
import { STATIONS } from '../js/engine/world.js';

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
  return api.answer(run.runId, { step: state.step, lane, option: right ? answer : (answer + 1) % 4, elapsedMs });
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

test('tomorrow the rival brings the wagon back, in another form and without burning coal', async () => {
  const { api, later } = game();
  await pass(api, 1);
  const run = await api.start({ kind: 'level', level: 2 });
  const { id } = run.state.lanes[0][0].question;
  await playYard(api, run, (state) => ({ lane: 0, right: state.step > 0 }));
  assert.equal((await api.journey()).profile.due, 0);
  later(1);
  assert.equal((await api.journey()).profile.due, 1);
  const next = await api.start({ kind: 'level', level: 3 });
  const lane = next.state.lanes.findIndex(([w]) => w.free);
  assert.ok(lane >= 0, 'it waits in the front row');
  const wagon = next.state.lanes[lane][0];
  assert.deepEqual([wagon.question.id, wagon.since, wagon.wins, wagon.need], [id, 1, 0, 2]);
  const { back } = api.byKey.get(id);
  if (back) assert.equal(wagon.question.text, back.text);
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
  const { api } = game();
  await pass(api, 1);
  const run = await api.start({ kind: 'level', level: 2 });
  // 6 coal for 4 pieces: three right and three wrong leave one missing.
  let { state } = run;
  for (const right of [true, true, true, false, false, false]) state = (await reply(api, run, state, state.lanes[0].length ? 0 : 1, right)).state;
  assert.equal(state.status, 'active');
  assert.ok(state.lastStop.question);
  const { result } = await reply(api, run, state, -1, true);
  assert.deepEqual([result.won, result.stars, result.saved], [true, 1, true]);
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

test('each tool arrives as a gift at the station that needs it, and only two can be used in one ride', async () => {
  const { api } = game();
  assert.deepEqual((await api.start({ kind: 'level', level: 1 })).level.tools, []);
  reach(api, 5);
  const [fifth] = (await api.journey()).levels.slice(4);
  assert.deepEqual([fifth.tools, fifth.news], [['whistle'], { tool: 'whistle', gift: 3 }]);
  const run = await api.start({ kind: 'level', level: 5 });
  assert.equal(run.profile.tools.whistle, 3);
  await api.abandon(run.runId);
  assert.equal((await api.start({ kind: 'level', level: 5 })).profile.tools.whistle, 3, 'once');

  reach(api, 10);
  let { state, runId } = await api.start({ kind: 'level', level: 10 });
  const shown = { runId };
  assert.equal(state.toolsLeft, 2);
  const front = state.lanes[0][0];
  const { hidden } = await api.whistle(runId, 0, 0);
  assert.equal(hidden.length, 2);
  assert.ok(!hidden.includes(answerOf(api, runId, 0)));
  await assert.rejects(api.whistle(runId, 0, 0), { code: 'not_allowed' }, 'one for each question');
  ({ state } = await reply(api, shown, state, 0, true));
  assert.equal(api.player.facts[front.question.id].known, false, 'with help nobody knows whether it was known');
  const moved = await api.shunt(runId, 1, 1);
  assert.equal(moved.state.coal, state.coal);
  assert.equal(moved.state.lanes[1][0].id, state.lanes[1][1].id);
  assert.ok(moved.state.lanes[1][0].question);
  assert.equal(moved.state.toolsLeft, 0);
  await assert.rejects(api.whistle(runId, 1, 0), { code: 'not_allowed' });
});

test('the brake forgives one miss', async () => {
  const { api } = game();
  reach(api, 8);
  const run = await api.start({ kind: 'level', level: 8 });
  await api.brake(run.runId, 0, 0);
  const saved = await reply(api, run, run.state, 0, false);
  assert.deepEqual([saved.resolved, saved.state.coal, saved.state.step], [false, run.state.coal, 0]);
  assert.equal(saved.state.lanes[0][0].question.hidden.length, 1);
  assert.equal((await reply(api, run, saved.state, 0, true)).wasCorrect, true);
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
  assert.match(sent.dare, /^reto=[0-9a-z]+\.11011\.1\.[0-9a-z]{20}$/);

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
  for (const text of ['', '#', '#reto=', '#esta=zzzz', '#reto=fz8.11011.1.aaaaaaaaaaaaaaaaaaaa', '#esta=<img>', `#${missed.dare}x`]) assert.equal(await luis.dare(text), null, text);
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

test('the day has a goal, an end and a question for tomorrow', async () => {
  const { api, later } = game();
  const results = [];
  for (let n = 1; n <= 5; n++) results.push((await pass(api, n)).result);
  assert.deepEqual(results.map((r) => r.dayMet), [false, false, true, false, false]);
  assert.deepEqual(results.map((r) => r.closing), [false, false, false, false, true]);
  assert.equal(results[4].profile.today.rides, 5);
  const { teaser, profile } = await api.journey();
  assert.ok(teaser);
  assert.equal((await api.start({ kind: 'level', level: 7 }).catch((e) => e)).code, 'level_locked');
  assert.deepEqual([profile.week.filter(Boolean).length, profile.week[profile.weekday], profile.days], [1, true, 1]);
  later(1);
  await pass(api, 6);
  const run = await api.start({ kind: 'level', level: 7 });
  assert.equal(run.state.lanes.flat().find((w) => w.promised).question.text, teaser);
});

test('a rematch counts for the day, closes it like any other ride, and is suggested every other one', async () => {
  const { api } = game();
  const owe = () => { const day = api.day(); api.bank.slice(0, 40).forEach((q) => { api.player.facts[q.key] = { ...lose(day - 1, 'laguna') }; }); };
  owe();
  const rematch = async () => { const run = await api.start({ kind: 'rematch' }); return (await playYard(api, run, () => ({ lane: 0, right: true }))).result; };
  const results = [];
  for (let n = 0; n < 5; n++) {
    assert.equal((await api.journey()).suggest, n % 2 ? 'level' : 'rematch');
    results.push(n % 2 ? (await pass(api, (n + 1) / 2)).result : await rematch());
  }
  assert.deepEqual(results.map((r) => r.profile.today.rides), [1, 2, 3, 4, 5]);
  assert.equal(results[2].dayMet, true);
  assert.equal(results[4].closing, true);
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
    assert.deepEqual([wasCorrect, coins, after.visit], [true, 5, null], visit.kind);
    kinds.push(visit.kind);
    await api.abandon(run.runId);
  }
  assert.ok(kinds.every((k, i) => k !== kinds[i - 1]));
  assert.equal(new Set(kinds).size, 4);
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
  for (let n = 1; n <= BOARDS.length * 2; n++) {
    const { number, says, need, inspector } = freeStation(STATIONS.length + n);
    const [who, ask, thanks] = says;
    assert.equal(number, STATIONS.length + n);
    assert.ok(figure(who).startsWith('<svg'));
    if (n % BOARDS.length !== 1) assert.notEqual(who, last, `stretch ${n}`);
    assert.ok(!/[{}]|undefined/.test(ask + thanks), ask);
    assert.ok(ask.length <= 110 && thanks.length <= 70, `${ask.length} ${ask}`);
    assert.equal(inspector, n % 2 === 0);
    assert.ok(Object.keys(need).length);
    last = who;
  }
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
