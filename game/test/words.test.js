// What the player reads, written with the numbers of real rides: thousands of sentences, and none may have a hole, a
// plural that does not agree or advice that is not true.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { TOOLS } from '../js/art/yard.js';
import { lose, meet } from '../js/core/memory.js';
import { seeded } from '../js/core/random.js';
import { LEVELS, WORLDS } from '../js/engine/cards.js';
import { STATIONS } from '../js/engine/world.js';
import { lack } from '../js/ui/order.js';
import { RIVALS } from '../js/ui/rivals.js';
import { heldText, lineTitle, lostText, reached, rematchText, wonText } from '../js/ui/verdict.js';
import { YardScreen } from '../js/ui/yard-screen.js';
import { wordsOf } from './page.mjs';
import { player, read, ride, said } from './play.mjs';

test('the platform says what is true of any ride, in good Spanish', async () => {
  const random = seeded(11);
  const kinds = new Set();
  const view = Object.create(YardScreen.prototype);
  const look = (state, run) => {
    if (run.type === 'boss') return;
    Object.assign(view, { state, run });
    state.lanes.forEach((lane, i) => {
      if (state.lastStop || !lane.length) return;
      const [plate, note] = [view.reason(lane, i)[0], view.noteFor(lane[0])];
      if (plate) read(plate, 'plate');
      if (note) read(wordsOf(note).join(' '), 'note');
    });
  };
  const hear = async (api, what, chance) => {
    const { run, state, result } = await ride(api, what, random, chance, look);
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
  // The car of games says the same things without a station to name.
  const { api } = player(7);
  for (const { key } of WORLDS) api.player.cards[key] = Array(LEVELS).fill(1);
  for (const chance of [0, 0.7, 0.9, 1]) {
    for (const game of ['rocks', 'till', 'pairs', 'cards', 'boss']) await hear(api, { kind: 'game', game }, chance);
    for (const { key } of WORLDS) for (let level = 1; level <= LEVELS; level++) await hear(api, { kind: 'game', game: 'cards', world: key, level }, chance);
  }
  assert.ok(![...said.get('reached')].some((text) => /undefined|Tramo|¡Llegaste a (Paso|Cayo|Punta)/.test(text) && !STATIONS.some(({ title }) => text.includes(title))));
  for (const type of ['yard', 'rocks', 'till', 'pairs', 'cards', 'boss']) for (const won of [true, false]) assert.ok(kinds.has(`level ${type} ${won}`), `${type} ${won}`);
  assert.ok(kinds.has('rematch line true') && said.get('held').size > 20 && said.get('lost yard').size > 20, 'enough to read');
});

test('the yard tells its state and gives advice that is true', async () => {
  const random = seeded(5);
  let [advised, silent, plain, skies] = [0, 0, 0, 0];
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
        if (state.step && run.shows.some((s) => s.step === state.step)) { assert.match(view.advise(), /^Mira el cielo/, 'nobody misses what will be asked'); skies += 1; }
        const words = state.lanes.map((lane, i) => (lane.length ? view.reason(lane, i)[0] : ''));
        words.forEach((text) => text && read(text, 'plate'));
        if (!state.good || state.lanes.length === 1) return;
        // A plate marks what helps. About the rest it is silent, instead of saying that it is not needed.
        const wanted = state.order.filter((slot) => !slot.full).map((slot) => slot.kind);
        state.lanes.forEach((wagons, lane) => {
          const [front] = wagons;
          assert.doesNotMatch(words[lane], /\bno\b/);
          if (!front || front.wild || front.again || front.promised || front.rival || front.chest || front.double) return;
          if (wagons.some((w) => wanted.includes(w.topic) || (w.chest && wanted.includes('chest')))) return;
          if (words[lane]) assert.ok(/oro/.test(words[lane]) && state.train.at(-1).topic === front.topic, `station ${number}: ${words[lane]}`); else plain += 1;
        });
        if (state.good.some((lane) => words[lane])) advised += 1; else silent += 1;
      };
      const { run } = await ride(api, { kind: 'level', level: number }, random, 0.8, look);
      if (run.type !== 'yard') break;
    }
  }
  assert.ok(advised > 4 * silent, `the best siding says why ${advised} times and is silent ${silent}`);
  assert.ok(plain > 20, `${plain} sidings that are not needed`);
  assert.ok(skies > 10, `${skies} balloons`);
});

test('a tool rests just when the rules would refuse it, and it says the true reason', async () => {
  const reasons = {};
  for (let seed = 1; seed <= 40; seed++) {
    const { api } = player(seed, 12);
    const random = seeded(seed);
    api.player.given = ['whistle', 'brake', 'shunt'];
    api.player.tools = { whistle: Math.floor(random() * 3), brake: Math.floor(random() * 3), shunt: Math.floor(random() * 3) };
    const run = await api.start({ kind: 'level', level: 10 });
    const view = Object.assign(Object.create(YardScreen.prototype), { run, state: run.state });
    for (let step = 0; step < 3; step++) {
      view.question = view.state.lanes[0][0].question;
      for (const tool of ['brake', 'whistle', 'whistle', 'whistle', 'shunt', 'brake'].slice(step % 2)) {
        const why = view.rests(tool);
        const { question } = view;
        const { tools } = api.player;
        let refused = null;
        try {
          const reply = await api[tool](run.runId, view.state.step, 0);
          run.profile = reply.profile;
          view.state = reply.state ?? { ...view.state, toolsLeft: view.state.toolsLeft - 1 };
          view.question = tool === 'shunt' ? view.state.lanes[0][0].question : { ...question, helped: tool, hidden: reply.hidden ?? question.hidden };
        } catch ({ code }) { refused = code; }
        assert.equal(Boolean(why), Boolean(refused), `${tool}: ${why} and ${refused}`);
        if (/acabaron/.test(why)) assert.deepEqual([refused, tools[tool]], ['no_tool', 0]);
        if (/ tres /.test(why)) assert.equal(api.find(run.runId).toolsUsed, 3);
        if (/ dos$/.test(why)) assert.equal(question.options.length - question.hidden.length, 2);
        reasons[why ?? 'works'] = (reasons[why ?? 'works'] ?? 0) + 1;
      }
      view.state = (await api.answer(run.runId, { step: view.state.step, lane: 0, option: 0, elapsedMs: 9000 })).state;
      if (view.state.status !== 'active') break;
    }
  }
  assert.ok(Object.keys(reasons).length === 5 && Object.values(reasons).every((n) => n > 10), JSON.stringify(reasons));
});

test('a wagon of another day that is missed again comes back as one more, whatever it was before', async () => {
  const view = Object.create(YardScreen.prototype);
  const said = async (seed, dress) => {
    const { api } = player(seed, 4);
    const day = api.day();
    const key = api.bank[seed * 31].key;
    api.today().warmed = true;
    dress(api, key, day);
    const run = await api.start({ kind: 'level', level: 5 });
    let { state } = run;
    const words = (lane) => { Object.assign(view, { state, run }); return [view.reason(state.lanes[lane], lane)[0], wordsOf(view.noteFor(state.lanes[lane][0])).join(), key]; };
    const riddle = !api.byKey.get(key).back;
    const at = () => state.lanes.findIndex(([w]) => w?.question.id === key);
    const answer = async (lane, right) => { const good = api.find(run.runId).seats[state.lanes[lane][0].id].order.indexOf(0); ({ state } = await api.answer(run.runId, { step: state.step, lane, option: right ? good : (good + 1) % 4, elapsedMs: 9000 })); };
    const before = words(at());
    await answer(at(), false);
    while (at() < 0) await answer(state.lanes.findIndex((lane) => lane.length), true);
    const [plate, note] = words(at());
    assert.match(plate, /^(gratis si aciertas|todavía hace falta)$/);
    return [before, note === (riddle ? 'Ya viste la respuesta: recupéralo.' : 'La de antes, con otra cara. ¡Recupérala!')];
  };
  for (let seed = 1; seed <= 5; seed++) {
    const [promised, back] = await said(seed, (api, key, day) => { api.player.teaser = { key, day: day - 1 }; });
    assert.deepEqual([...promised.slice(0, 2), back], ['la que te prometí: vale por cualquiera', 'La pregunta que te prometí', true]);
    const [[, debt], again] = await said(seed, (api, key, day) => { api.player.facts[key] = { ...lose(day - 9, 'laguna'), wins: 1, dueDay: day - 2 }; });
    assert.match(debt, /La Laguna se la llevó hace 9 días\. Con esta es tuya\./);
    assert.ok(again);
    const [[, warm], cold] = await said(seed, (api, key, day) => { api.player.facts[key] = meet(day - 6); api.today().warmed = false; });
    assert.match(warm, /La acertaste hace 6 días\. ¿Sigue ahí\?/);
    assert.ok(cold);
  }
});

test('a ride of one siding says of no wagon that it stands for another: there is no order to fill', async () => {
  const view = Object.create(YardScreen.prototype);
  const plates = async (api, what) => {
    const heard = [];
    await ride(api, what, seeded(3), 0.5, (state, run) => { Object.assign(view, { state, run }); heard.push(view.reason(state.lanes[0], 0)[0]); });
    heard.forEach((text) => text && read(text, `plate of ${what.kind}`));
    return heard;
  };
  const { api, later } = player(4, 3);
  await ride(api, { kind: 'daily' }, seeded(1), 0);
  later(1);
  assert.deepEqual(await plates(api, { kind: 'promise' }), ['la que te prometí']);
  const back = await plates(api, { kind: 'rematch' });
  assert.equal(back.length, 5);
  for (const text of back) assert.match(text, /^la trae (La|El|Don) /);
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

test('what is promised after a loss is what the next ride has more than this one', async () => {
  const has = {
    yard: ({ level }) => level.coal, till: ({ level }) => level.seconds, pairs: ({ level }) => level.seconds, rocks: ({ level }) => level.picks, boss: ({ state }) => -state.pull,
  };
  const number = (text) => Number(text.match(/\d+/)?.[0] ?? (/ dos /.test(text) ? 2 : 1));
  for (const level of [4, 6, 9, 11, 12]) {
    const { api } = player(5);
    let before = null;
    for (let loss = 1; loss <= 5; loss++) {
      const { run, state, result } = await ride(api, { kind: 'level', level }, seeded(loss), 0);
      const now = has[run.type](run);
      if (before) assert.equal(now - before.had, before.promised, `station ${level}, loss ${loss}`);
      if (result.won) break;
      const [, promise] = lostText(result, run.level, state)[1].split('Además, ');
      before = { had: now, promised: promise ? number(promise) : 0 };
    }
  }
});

/** The questions that were missed, the last one first. */
const lastMissed = (api, run) => [...new Set(api.find(run.runId).log.filter((a) => !a.right).map((a) => a.key).reverse())];

test('what was missed in a lost ride comes in the next one, also what another day had brought', async () => {
  const random = seeded(8);
  let whole = 0;
  for (let seed = 1; seed <= 24; seed++) {
    const level = [3, 5, 7, 8, 10, 11][seed % 6];
    const { api, later } = player(seed, level - 1);
    for (let day = 0; day < 2; day++) { for (const old of [1, 2]) await ride(api, { kind: 'level', level: old }, random, 0.6); later(1); }
    const { run, state, result } = await ride(api, { kind: 'level', level }, random, 0.7);
    if (result.won || !result.wrong) continue;
    const missed = lastMissed(api, run);
    const text = lostText(result, run.level, state)[1];
    assert.match(text, missed.length > 3 ? /Lo último que fallaste te sale otra vez/ : /Lo que fallaste te sale otra vez/);
    // Tomorrow there is a promise too, and something to warm up.
    later(whole % 2);
    const next = await api.start({ kind: 'level', level });
    const seated = Object.values(api.find(next.runId).seats).map((seat) => seat.key);
    for (const key of missed.slice(0, 3)) assert.ok(seated.includes(key), `seed ${seed}, station ${level}: ${key}`);
    whole += 1;
  }
  assert.ok(whole >= 8, `only ${whole} rides were lost`);
});

test('a question missed twice in a ride counts from the last time', async () => {
  let moved = 0;
  for (let seed = 1; seed <= 12; seed++) {
    const { api } = player(seed, 4);
    const { run } = await ride(api, { kind: 'level', level: 5 }, seeded(seed), 0.15);
    const missed = lastMissed(api, run);
    const first = [...new Set(api.find(run.runId).log.filter((a) => !a.right).map((a) => a.key))];
    if (first.slice(-3).some((key) => !missed.slice(0, 3).includes(key))) moved += 1;
    const next = await api.start({ kind: 'level', level: 5 });
    const seated = Object.values(api.find(next.runId).seats).map((seat) => seat.key);
    for (const key of missed.slice(0, 3)) assert.ok(seated.includes(key), `seed ${seed}: ${key}`);
  }
  assert.ok(moved > 2, `it made a difference in ${moved}`);
});

test('a question never comes twice in a row in the same words, but for the riddles that have no other side', async () => {
  const random = seeded(2);
  let again = 0;
  for (let seed = 1; seed <= 12; seed++) {
    const { api, later } = player(seed, 11);
    const words = new Map();
    const { answer } = api;
    api.answer = (runId, body) => {
      const run = api.find(runId);
      const { id, text, options } = api.openWagon(run, api.front(run, body.step, body.lane), true).question;
      const form = JSON.stringify([text, [...options].sort()]);
      if (words.has(id) && api.byKey.get(id).back) { assert.notEqual(form, words.get(id), `seed ${seed}: ${id}`); again += 1; }
      words.set(id, form);
      return answer.call(api, runId, body);
    };
    for (let day = 1; day <= 5; day++, later(day)) {
      for (const level of [1, 2, 3, 5, 7, 8, 10, 11]) await ride(api, { kind: 'level', level }, random, 0.6);
      if (api.dueKeys().length) await ride(api, { kind: 'rematch' }, random, 0.6);
    }
  }
  assert.ok(again > 500, `only ${again} came again`);
});

test('every right answer is seen to count: it takes a place, it burns no coal or it is told why not', async () => {
  const random = seeded(4);
  const view = Object.assign(Object.create(YardScreen.prototype), { slots: [] });
  const seen = { back: 0, idle: 0 };
  for (let seed = 1; seed <= 20; seed++) {
    const { api } = player(seed, 44);
    for (const level of [2, 3, 5, 7, 8, 10, 11, 13, 14, 17]) {
      let before = null;
      await ride(api, { kind: 'level', level }, random, 0.6, (state, run, last) => {
        if (last?.wasCorrect && !before.lastStop) {
          const wagon = before.lanes[last.lane][0];
          const took = state.order.some((slot, i) => slot.full && !before.order[i].full);
          const extra = Object.assign(view, { state, run, lane: last.lane }).unneeded(before, last.freed);
          assert.equal(Boolean(extra), !took, `seed ${seed}, station ${level}: ${extra}`);
          if (extra) read(extra, 'not needed');
          if (wagon.again) { seen.back += 1; assert.ok(took || last.freed, `seed ${seed}, station ${level}: what comes back counts`); }
          if (!took) seen.idle += 1;
        }
        before = state;
      });
    }
  }
  assert.ok(seen.back > 60 && seen.idle > 100, JSON.stringify(seen));
});

test('what was missed and won back since does not come again at that station', async () => {
  const { api, later } = player(5, 7);
  const [key] = api.bank.filter((q) => q.topic === 'ciencia').map((q) => q.key);
  api.player.facts[key] = lose(api.day(), 'laguna');
  api.player.levels[8] = { stars: 0, tries: 1, missed: [{ key, back: false }] };
  const held = await api.start({ kind: 'level', level: 8 });
  assert.ok(held.state.lanes.some(([w]) => w.question.id === key && w.again));

  // The rematch takes it back while the station waits.
  later(1);
  const { result } = await ride(api, { kind: 'rematch' }, seeded(1), 1);
  assert.equal(result.facts.filter((f) => f.recovered).length, 1);
  for (const which of ['the ride that waits', 'a new one']) {
    const next = await api.start({ kind: 'level', level: 8 });
    assert.ok(!Object.values(api.find(next.runId).seats).some((seat) => seat.key === key), which);
    assert.ok(next.state.lanes.every(([w]) => w.question && !w.again && !w.rival), which);
    await api.abandon(next.runId);
  }

  later(8);
  api.player.facts[key] = { ...meet(api.day() - 4), steelDay: api.day() - 4 };
  const { runId, state } = await api.start({ kind: 'level', level: 8 });
  assert.ok(!state.lanes.flat().some((w) => w.again));
  assert.equal(Object.values(api.find(runId).seats).filter((seat) => seat.key === key).length, 1, 'only once, to warm up');
});

test('what is missing is counted as people count', () => {
  const need = (kinds) => lack(kinds.split(' ').map((kind) => ({ kind, full: false }))).text;
  assert.equal(need('gold'), 'el vagón de oro');
  assert.equal(need('gold gold'), '2 vagones de oro');
  assert.equal(need('musica musica gold gold'), '2 de Música y 2 vagones de oro');
  assert.equal(need('chest gold'), '1 cofre y 1 vagón de oro');
  assert.equal(need('musica any chest chest gold'), '1 de Música, 2 cofres, 1 más y 1 vagón de oro');
});

test('nobody promises for tomorrow what comes back in two questions, and no text claims what the game cannot do', () => {
  for (const { name, takes, gives } of Object.values(RIVALS)) for (const text of [...takes, ...gives]) assert.doesNotMatch(text, /mañana/i, `${name}: ${text}`);
  for (const { name, hint } of Object.values(TOOLS)) assert.doesNotMatch(`${name} ${hint}`, /inteligen|memoria|adicti|candy|crush|saga/i);
});
