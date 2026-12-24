// What the player reads, written with the numbers of real rides: thousands of sentences, and none may have a hole, a
// plural that does not agree or advice that is not true.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { TOOLS } from '../js/art/yard.js';
import { lose, meet } from '../js/core/memory.js';
import { seeded } from '../js/core/random.js';
import { Game } from '../js/engine/game.js';
import { STATIONS } from '../js/engine/world.js';
import { lack } from '../js/ui/order.js';
import { RIVALS } from '../js/ui/rivals.js';
import { heldText, lineTitle, lostText, reached, rematchText, wonText } from '../js/ui/verdict.js';
import { YardScreen } from '../js/ui/yard-screen.js';

const NOON = new Date(2026, 11, 23, 12).getTime();
const WRONG = [
  /null|undefined|NaN|\[object|\{|\}/,
  /\b1 (vagones|estrellas|cofres|aciertos|fallos|preguntas|clientes|pasos|días|monedas|veces|turnos)\b/i,
  /\b([2-9]|\d\d) (vagón|estrella|cofre|acierto|fallo|pregunta|cliente|paso|día|moneda|vez|turno)\b/i,
  /\b0\b(?! de \d)/,
  /\b(faltan|faltaron|sobraron|quedan) (el|la|un|una|uno|1)\b(?![^.]* y )/i,
  /\b(falta|faltó|sobró|queda) ([2-9]|los|las)\b/i,
  /  | \.|\.\.(?!\.)|,,/,
];
const said = new Map();
function read(text, where) {
  for (const wrong of WRONG) assert.doesNotMatch(text, wrong, `${where}: ${text}`);
  said.set(where, (said.get(where) ?? new Set()).add(text));
}

function player(seed, stations = STATIONS.length) {
  const clock = { at: NOON };
  const api = new Game({ seed, now: () => clock.at });
  for (let n = 1; n <= stations; n++) api.player.levels[n] = { stars: 1 };
  return { api, later: (days) => { clock.at += days * 24 * 60 * 60 * 1000; } };
}

/** Plays any kind of ride to its end, any siding and right as often as `chance`: 0 always loses, 1 never misses. `look` sees every state on the way. */
async function ride(api, what, random, chance, look = () => {}) {
  const run = await api.start(what);
  if (run.rounds) {
    const [right, wrong] = [0, 1].includes(chance) ? [20 * chance, 4 * (1 - chance)] : [Math.floor(random() * 20), Math.floor(random() * 5)];
    return { run, state: run.state, result: (await api.finish(run.runId, { right, wrong })).result };
  }
  let { state } = run;
  let last;
  while (state.status === 'active') {
    look(state, run);
    const { said: claims, big, seats, lastStop } = api.find(run.runId);
    const right = random() < chance;
    if (run.type === 'boss') {
      const answer = big ? claims.findIndex((c) => c.lie) : claims[0].lie ? 0 : 1;
      last = await api.judge(run.runId, state.step, right ? answer : (answer + 1) % (big ? 4 : 2));
    } else {
      const open = state.lanes.flatMap((lane, i) => (lane.length ? [i] : []));
      const lane = lastStop ? -1 : open[Math.floor(random() * open.length)];
      const answer = seats[(state.lastStop ?? state.lanes[lane][0]).id].order.indexOf(0);
      last = await api.answer(run.runId, { step: state.step, lane, option: right ? answer : (answer + 1) % 4, elapsedMs: random() < 0.2 ? 700 : 9000 });
      if (last.steel) assert.ok(last.since >= 7, `steel after ${last.since} days`);
    }
    state = last.state;
  }
  return { run, state, result: last.result };
}

test('the platform says what is true of any ride, in good Spanish', async () => {
  const random = seeded(11);
  const kinds = new Set();
  const hear = async (api, what, chance) => {
    const { run, state, result } = await ride(api, what, random, chance);
    kinds.add(`${result.kind} ${result.type} ${result.won}`);
    const held = heldText(result.facts);
    if (held) read(held.text, 'held');
    if (result.kind === 'daily') read(lineTitle(result), 'line');
    else if (result.kind === 'rematch') rematchText(result).forEach((text) => read(text, 'rematch'));
    else if (result.won) { read(reached(run.level), 'reached'); read(wonText(result, run.level), `won ${result.type}`); } else {
      lostText(result, run.level, state).forEach((text) => read(text, `lost ${result.type}`));
      if (result.type === 'boss') assert.equal(state.rope > -state.slack, /turnos/.test(lostText(result, run.level, state)[1]), 'whoever loses by the turns is told');
    }
    if (run.level.free && result.won) assert.equal(/Pedido/.test(reached(run.level)), result.type === 'yard', `${reached(run.level)} after ${result.type}`);
    if (/perfecto/.test(result.won && result.type === 'yard' ? wonText(result, run.level) : '')) assert.equal(result.wrong, 0);
  };
  for (let level = 1; level <= STATIONS.length; level++) for (const chance of [0, 1]) await hear(player(level).api, { kind: 'level', level }, chance);
  for (let seed = 1; seed <= 5; seed++) {
    const { api, later } = player(seed, 40);
    for (let day = 0; day < 4; day++, later(3)) {
      const rides = [{ kind: 'daily' }, ...Array.from({ length: 13 }, () => ({ kind: 'level', level: 1 + Math.floor(random() * 41) }))];
      if (day) rides.push({ kind: 'rematch' });
      for (const what of rides) {
        if (what.kind === 'rematch' && !api.dueKeys().length) continue;
        await hear(api, what, [0.1, 0.5, 0.8, 0.95][Math.floor(random() * 4)]);
      }
    }
  }
  for (const type of ['yard', 'rocks', 'till', 'pairs', 'boss']) for (const won of [true, false]) assert.ok(kinds.has(`level ${type} ${won}`), `${type} ${won}`);
  assert.ok(kinds.has('rematch line true') && said.get('held').size > 20 && said.get('lost yard').size > 20, 'enough to read');
});

test('the yard tells its state and gives advice that is true', async () => {
  const random = seeded(5);
  let [advised, silent] = [0, 0];
  for (let number = 1; number <= 44; number++) {
    if ((STATIONS[number - 1]?.type ?? 'yard') !== 'yard') continue;
    for (let seed = 1; seed <= 3; seed++) {
      const { api } = player(seed, 44);
      api.player.levels[number] = { stars: 1, tries: 2 };
      const view = Object.create(YardScreen.prototype);
      const look = (state, run) => {
        Object.assign(view, { state, run });
        if (run.type !== 'yard' || state.lastStop) return;
        read(view.advise(), `foot of station ${Math.min(number, 13)}`);
        const words = state.lanes.map((lane, i) => (lane.length ? view.reason(lane, i)[0] : ''));
        words.forEach((text) => text && read(text, 'plate'));
        if (!state.good || state.lanes.length === 1) return;
        state.good.forEach((lane) => assert.notEqual(words[lane], 'no hace falta', `station ${number}: the best siding is of use`));
        state.lanes.forEach(([front, ...behind], lane) => {
          if (words[lane] !== 'no hace falta') return;
          const wanted = state.order.filter((slot) => !slot.full).map((slot) => slot.kind);
          assert.ok(!front.wild && ![front, ...behind].some((w) => wanted.includes(w.topic) || (w.chest && wanted.includes('chest'))), `station ${number}: something there is wanted`);
        });
        if (state.good.some((lane) => words[lane])) advised += 1; else silent += 1;
      };
      const { run } = await ride(api, { kind: 'level', level: number }, random, 0.8, look);
      if (run.type !== 'yard') break;
    }
  }
  assert.ok(advised > 4 * silent, `the best siding says why ${advised} times and is silent ${silent}`);
});

test('steel says how long it took, however the question came back', async () => {
  const { api } = player(3);
  for (const key of api.dailyKeys()) api.player.facts[key] = { ...lose(api.day() - 8, 'laguna'), wins: 1, dueDay: api.day() };
  const { state } = await ride(api, { kind: 'daily' }, seeded(1), 1);
  assert.equal(state.status, 'won');
  assert.equal(api.profile().steel, 5);

  const [one] = api.bank.filter((q) => !api.player.facts[q.key]);
  api.player.facts[one.key] = { ...lose(api.day() - 12, 'laguna'), wins: 1, dueDay: api.day() };
  const run = await api.start({ kind: 'one', key: one.key });
  const reply = await api.answer(run.runId, { step: 0, lane: 0, option: api.find(run.runId).seats[0].order.indexOf(0), elapsedMs: 9000 });
  assert.deepEqual([reply.steel, reply.since], [true, 12]);
  api.player.facts[one.key] = meet(api.day());
});

test('what is missing is counted as people count', () => {
  const need = (kinds) => lack(kinds.split(' ').map((kind) => ({ kind, full: false }))).text;
  assert.equal(need('gold'), 'el vagón de oro');
  assert.equal(need('gold gold'), '2 vagones de oro');
  assert.equal(need('musica musica gold gold'), '2 de Música y 2 de oro');
  assert.equal(need('chest gold'), '1 cofre y uno de oro');
  assert.equal(need('musica any chest chest gold'), '1 de Música, 2 cofres, 1 más y uno de oro');
});

test('nobody promises for tomorrow what comes back in two questions, and no text claims what the game cannot do', () => {
  for (const { name, takes, gives } of Object.values(RIVALS)) for (const text of [...takes, ...gives]) assert.doesNotMatch(text, /mañana/i, `${name}: ${text}`);
  for (const { name, hint } of Object.values(TOOLS)) assert.doesNotMatch(`${name} ${hint}`, /inteligen|memoria|adicti|candy|crush|saga/i);
});
