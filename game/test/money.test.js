// Money: what a purchase and a video give, to whom they are offered, and that nobody pays twice nor is left without it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Booth } from '../js/booth.js';
import { seeded } from '../js/core/random.js';
import { coalAtBest } from '../js/core/yard.js';
import { Game } from '../js/engine/game.js';
import { HELP_COINS, HELPS_PER_DAY, PRODUCTS, RESCUE } from '../js/engine/world.js';
import { giveBack } from '../js/pretend.js';
import { ageSheet, boothSheet, doubleUp, fundingSheet, rescueCard } from '../js/ui/booth-sheets.js';
import { diaryText } from '../js/ui/diary.js';
import { wonText } from '../js/ui/verdict.js';
import { emptyRoot, wordsOf } from './page.mjs';
import { player, read, ride } from './play.mjs';

const refuses = (promise, code) => assert.rejects(promise, (error) => error.code === code);
const YARDS = [3, 5, 7, 8, 10, 11];

/** A player with their stations before `level` open, and a ride there that was lost and can go on. @param price null for whatever comes */
async function lost(seed, { price = RESCUE.price, coins = 0, chance = 0.6 } = {}) {
  for (let more = 0; more < 60; more++) {
    const level = YARDS[(seed + more) % YARDS.length];
    const { api, later } = player(seed + more * 100, level - 1);
    api.player.coins = coins;
    const before = structuredClone({ level: api.player.levels[level] ?? null, trips: api.player.trips, rides: api.today().rides });
    const { run, state, result } = await ride(api, { kind: 'level', level }, seeded(seed + more), chance);
    if (result.rescue && (price === null || result.rescue.price === price)) return { api, later, run, state, result, level, before };
  }
  throw new Error('no ride was lost');
}

/** Goes on with a ride that waits, right as often as `chance`. */
const goOn = (api, level, chance = 1, seed = 3) => ride(api, { kind: 'level', level }, seeded(seed), chance);

test('a lost ride goes on where it was, once, and arrives with one star', async () => {
  let arrived = 0;
  for (let seed = 1; seed <= 25; seed++) {
    const { api, run, state, result, level, before } = await lost(seed, { price: null, coins: 100 });
    const { coal, price } = result.rescue;
    assert.ok(coal > RESCUE.spare && coal <= RESCUE.reach + RESCUE.spare);
    assert.equal(price, result.wrong ? RESCUE.price : 0, 'only whoever missed pays');
    const fed = await api.refuel(run.runId);
    assert.deepEqual([fed.fed, fed.state.coal, fed.state.status, api.player.coins], [coal, coal, 'active', 100 - price]);
    assert.deepEqual(fed.state.order, state.order, 'nothing of what it had is gone');
    assert.deepEqual([api.player.levels[level] ?? null, api.player.trips, api.today().rides], [before.level, before.trips, before.rides], 'as if it had not been lost');
    await refuses(api.refuel(run.runId), 'not_allowed');
    const best = coalAtBest(api.find(run.runId).yard);
    assert.ok(best >= RESCUE.spare, `the best way leaves ${best}`);

    const end = await goOn(api, level, seed % 3 ? 1 : 0.5, seed);
    assert.equal(end.run.runId, run.runId, 'the same ride');
    assert.equal(end.result.rescue, null, 'once in a ride');
    assert.equal(end.result.fuel, price ? 'coins' : 'gift');
    assert.equal(api.player.trips.length, 1);
    if (!end.result.won) { assert.equal(api.player.levels[level].tries, 1); continue; }
    arrived += 1;
    assert.equal(end.result.stars, 1);
    read(wonText(end.result, run.level), 'won with more coal');
    read(diaryText(await api.diary()), 'diary', { zero: true });
  }
  assert.ok(arrived > 8, `only ${arrived} arrived`);
});

test('there is no more coal for whoever cannot pay it, has already arrived or plays something else', async () => {
  const poor = await lost(4, { coins: RESCUE.price - 1 });
  await refuses(poor.api.refuel(poor.run.runId), 'no_coins');
  assert.equal(poor.api.player.coins, RESCUE.price - 1);

  const { api } = player(6);
  for (const what of [{ kind: 'level', level: 5 }, { kind: 'level', level: 4 }, { kind: 'daily' }]) {
    const { run, result } = await ride(api, what, seeded(2), 0);
    assert.equal(result.rescue, null, JSON.stringify(what));
    await refuses(api.refuel(run.runId), 'not_allowed');
  }
  const boss = player(6, 11).api;
  assert.equal((await ride(boss, { kind: 'level', level: 12 }, seeded(2), 0)).result.rescue, null);
});

test('the last chance does not come back with the coal if it was already used', async () => {
  let [used, kept] = [0, 0];
  for (let seed = 1; seed <= 30; seed++) {
    const { api, run, level } = await lost(seed, { coins: 100, chance: 0.75 });
    const had = Boolean(api.find(run.runId).lastStop);
    await api.refuel(run.runId);
    let again = false;
    await ride(api, { kind: 'level', level }, seeded(seed), 0.6, (state) => { again ||= Boolean(state.lastStop); });
    if (had) { assert.ok(!again, `seed ${seed}`); used += 1; } else if (again) kept += 1;
  }
  assert.ok(used > 2 && kept > 0, `${used} had used it and ${kept} still had it`);
});

test('a video gives coal, twice the coins or some coins, so many times a day', async () => {
  const { api, later, run, result, level } = await lost(2);
  await api.want({ what: 'coal', runId: run.runId });
  const coal = await api.claim();
  assert.deepEqual([coal.what, coal.coins, coal.run.state.coal, coal.profile.helps], ['coal', 0, result.rescue.coal, HELPS_PER_DAY - 1]);
  const arrival = await goOn(api, level);
  assert.ok(arrival.result.won && arrival.result.fuel === 'help');

  const had = api.player.coins;
  await api.want({ what: 'double', runId: run.runId });
  assert.deepEqual([(await api.claim()).coins, api.player.coins], [arrival.result.coins, had + arrival.result.coins]);
  await api.want({ what: 'double', runId: run.runId });
  assert.deepEqual([(await api.claim()).coins, api.player.coins], [HELP_COINS, had + arrival.result.coins + HELP_COINS], 'an arrival is doubled once');

  assert.equal(api.profile().helps, 0);
  await refuses(api.want({ what: 'coins' }), 'no_helps');
  assert.equal((await api.claim()).what, null, 'nothing was wanted');
  later(1);
  assert.equal(api.profile().helps, HELPS_PER_DAY);
});

test('whoever watched a video has what they were promised, also if the page died behind it', async () => {
  const { api, run, level } = await lost(3);
  await api.want({ what: 'coal', runId: run.runId });
  let kept = JSON.stringify(api.player);
  const store = { load: () => kept, save: (text) => { kept = text; } };
  const open = () => new Game({ seed: 1, now: api.now, store });
  const back = open();
  const { what, run: again } = await back.claim();
  assert.deepEqual([what, again.runId, again.level.number], ['coal', run.runId, level]);

  // If the ride is not there any more, it is worth coins.
  const other = await lost(3);
  await other.api.want({ what: 'coal', runId: other.run.runId });
  await other.api.start({ kind: 'level', level: 1 });
  assert.deepEqual([(await other.api.claim()).what, other.api.player.coins], ['coins', HELP_COINS]);
});

test('a purchase is given once, however many times the store tells it', async () => {
  const { api } = player(1, 3);
  for (const news of [true, false, false]) assert.equal((await api.grant({ product: 'coins_300', receipt: 'one' })).news, news);
  assert.equal(api.player.coins, 300);
  await api.grant({ product: 'coins_1000', receipt: 'two' });
  assert.equal(api.player.coins, 1300);
  assert.ok(!(await api.journey()).shop.paints.some(({ key }) => key === 'dorada'), 'what only the ticket gives is not in the shop');
  const { profile } = await api.grant({ product: 'golden_ticket', receipt: 'three' });
  assert.ok(profile.ticket && profile.paints.includes('dorada'));
  assert.equal((await api.buy({ item: 'paint', paint: 'dorada' })).profile.paint, 'dorada');
  assert.ok((await api.journey()).shop.paints.some(({ key }) => key === 'dorada'));
  // On another phone the store tells the same purchase with another receipt.
  await api.grant({ product: 'golden_ticket', receipt: 'four' });
  assert.equal(api.player.paints.filter((key) => key === 'dorada').length, 1);
  for (const wrong of [{ product: 'lives', receipt: 'x' }, { product: 'toString', receipt: 'x' }, { product: 'coins_300' }]) await refuses(api.grant(wrong), 'not_found');
  assert.equal(api.player.coins, 1300);
});

test('whoever stops pretending gives back what nobody paid for, and only that', async () => {
  const { api } = player(1, 3);
  await api.grant({ product: 'golden_ticket', receipt: 'prueba-1' });
  await api.buy({ item: 'paint', paint: 'dorada' });
  giveBack(api);
  assert.deepEqual([api.player.ticket, api.player.paint, api.player.paints, api.player.receipts], [false, 'uva', ['uva'], []]);
  await api.grant({ product: 'golden_ticket', receipt: 'GPA.1' });
  giveBack(api);
  assert.deepEqual([api.player.ticket, api.player.paints, api.player.receipts], [true, ['uva', 'dorada'], ['GPA.1']]);
});

test('the golden paint cannot be bought with coins', async () => {
  const { api } = player(1, 3);
  api.player.coins = 5000;
  await assert.rejects(api.buy({ item: 'paint', paint: 'dorada' }));
  assert.deepEqual([api.player.coins, api.player.paint, api.player.paints], [5000, 'uva', ['uva']]);
});

test('the age is asked once and counts whole years', async () => {
  // The player of these tests lives in December of 2026.
  for (const [year, month, age] of [[2013, 11, 'teen'], [2013, 12, 'child'], [2014, 1, 'child'], [2008, 11, 'adult'], [2008, 12, 'teen'], [2026, 12, 'child'], [1950, 1, 'adult']]) {
    const { api } = player(1, 1);
    assert.equal(api.profile().age, 'unknown');
    assert.equal((await api.tellAge({ year, month })).profile.age, age, `${month}/${year}`);
    assert.equal((await api.tellAge({ year: 1980, month: 1 })).profile.age, age, 'and it cannot be changed');
  }
  const { api, later } = player(1, 1);
  for (const [year, month] of [[2027, 1], [1900, 1], [2000, 0], [2000, 13], [NaN, 4], [2000.5, 4]]) await refuses(api.tellAge({ year, month }), 'bad_date');
  assert.equal(api.profile().age, 'unknown');
  await api.tellAge({ year: 2013, month: 12 });
  later(9);
  assert.equal(api.profile().age, 'teen', 'and whoever grows, grows');
});

test('the games of before open, and what does not make sense in them is left out', () => {
  const open = (saved) => new Game({ seed: 1, store: { load: () => JSON.stringify({ coins: 40, saves: 3, levels: { 1: { stars: 2 } }, ...saved }), save() {} } });
  for (const saved of [{}, { born: 'yesterday', wanted: 'coal', receipts: {}, ticket: 'yes' }, { born: null, wanted: [], receipts: null, ticket: null }]) {
    const { ticket, helps, age, coins } = open(saved).profile();
    assert.deepEqual([ticket, helps, age, coins], [false, HELPS_PER_DAY, 'unknown', 40]);
  }
  const run = { id: 'old', kind: 'level', number: 3, status: 'lost', yard: { lanes: [[]], order: [], train: [], coal: 0 } };
  assert.equal(open({}).rescueOf(run), null, 'a ride lost before there was more coal does not have what it takes to go on');
});

/* ---------- The booth ---------- */

/** The booth with an app behind that notes what it hears and answers what it is told to. */
function open({ stations = 4, age = null, videos = true, products = Object.keys(PRODUCTS), answers = {} } = {}) {
  const { api, later } = player(1, stations);
  const heard = [];
  const told = { grants: [], late: [], asked: 0, changes: 0 };
  const shell = {
    send(type, rest) {
      heard.push(rest ? { type, ...rest } : { type });
      const answer = type === 'stock' ? { t: 'booth', videos, products: products.map((id) => ({ id, price: 'US$0.99' })) } : answers[type];
      if (answer) queueMicrotask(() => [answer].flat().forEach((one) => shell.onMoney(one)));
    },
    flush() { heard.push({ type: 'flush' }); },
  };
  const booth = new Booth(shell, api, {
    askAge: async () => { told.asked += 1; return age && (await api.tellAge(age)).profile; },
    onChange: () => { told.changes += 1; }, onGrant: (given) => told.grants.push(given), onLate: (given) => told.late.push(given),
  });
  return { api, later, booth, shell, heard, told, types: () => heard.map(({ type }) => type) };
}
const settled = () => new Promise((done) => { setTimeout(done, 5); });
const GROWN = { year: 1990, month: 5 };
const CHILD = { year: 2018, month: 5 };
const SEEN = { video: { t: 'video', seen: true, why: 'seen' } };

test('where nothing is sold the booth stays closed', async () => {
  const { booth, api } = open({ videos: false, products: [] });
  assert.ok(!booth.sells(api.profile()));
  booth.open();
  await settled();
  assert.ok(!booth.sells(api.profile()));
  assert.equal(booth.pays(api.profile()), null);
  assert.equal(rescueCard({ rescue: { coal: 4, price: 60 }, profile: { ...api.profile(), coins: 59 } }, { booth, api, onRefuel() {} }), null);
  assert.equal(doubleUp({ coins: 30, profile: api.profile() }, { booth, api, onDouble() {} }), null);
});

test('the app hears nothing about a child, and nothing is offered to them', async () => {
  const { booth, api, heard, told } = open({ age: CHILD });
  booth.open();
  await settled();
  assert.ok(booth.sells(api.profile()), 'until they say when they were born');
  heard.length = 0;
  assert.equal(await booth.help({ what: 'coins' }), null);
  assert.equal(await booth.buy('coins_300'), 'cancelled');
  assert.equal(await booth.restore(), 0);
  booth.open();
  await settled();
  assert.deepEqual([heard, told.asked], [[], 1]);
  assert.ok(!booth.sells(api.profile()) && booth.pays(api.profile()) === null);
  assert.equal(api.player.wanted, null);
});

test('the age is asked before the first video or purchase, the app is told only the band, and whoever does not say it gets nothing', async () => {
  const shy = open({ answers: SEEN });
  assert.equal(await shy.booth.help({ what: 'coins' }), null);
  assert.equal(await shy.booth.buy('coins_300'), 'cancelled');
  assert.deepEqual([shy.told.asked, shy.types()], [2, []]);

  for (const [born, band] of [[GROWN, 'adult'], [{ year: 2011, month: 1 }, 'teen']]) {
    const { booth, api, heard, told } = open({ age: born, answers: SEEN });
    assert.equal((await booth.help({ what: 'coins' })).coins, HELP_COINS);
    await booth.help({ what: 'coins' });
    assert.deepEqual([told.asked, api.player.coins], [1, 2 * HELP_COINS]);
    assert.deepEqual(heard, [{ type: 'age', band }, { type: 'video' }, { type: 'video' }]);
    heard.length = 0;
    booth.open();
    assert.deepEqual(heard.map(({ type }) => type), ['stock', 'age'], 'and it is told in every session');
  }
});

test('a video that was closed early or never came gives nothing and does not count', async () => {
  const closed = open({ age: GROWN, answers: { video: { t: 'video', seen: false, why: 'closed' } } });
  assert.equal(await closed.booth.help({ what: 'coins' }), null);
  const none = open({ age: GROWN, answers: { video: { t: 'video', seen: false, why: 'none' } } });
  await refuses(none.booth.help({ what: 'coins' }), 'no_video');
  for (const { api } of [closed, none]) assert.deepEqual([api.player.coins, api.profile().helps], [0, HELPS_PER_DAY]);
});

test('with the golden ticket there are no videos, and the helps of a day are the same', async () => {
  const { booth, api, types } = open({ videos: false });
  await api.grant({ product: 'golden_ticket', receipt: 'mine' });
  assert.equal(booth.pays(api.profile()), 'ticket');
  for (let n = 0; n < HELPS_PER_DAY; n++) await booth.help({ what: 'coins' });
  await refuses(booth.help({ what: 'coins' }), 'no_helps');
  assert.equal(booth.pays(api.profile()), null);
  assert.deepEqual([types(), api.player.coins], [[], HELPS_PER_DAY * HELP_COINS]);
});

test('the store hears that a purchase was given only after it is in the saved progress', async () => {
  const { booth, api, told, types, shell } = open({ age: GROWN, answers: { buy: [{ t: 'bought', product: 'coins_300', receipt: 'r1' }, { t: 'sold', product: 'coins_300', why: 'done' }] } });
  assert.equal(await booth.buy('coins_300'), 'done');
  await settled();
  assert.deepEqual([types(), api.player.coins, told.grants.map(({ news }) => news)], [['age', 'buy', 'flush', 'granted'], 300, [true]]);
  shell.onMoney({ t: 'bought', product: 'coins_300', receipt: 'r1' });
  await settled();
  assert.deepEqual([types().slice(4), api.player.coins], [['flush', 'granted'], 300], 'told again, it is closed again and not given again');
  shell.onMoney({ t: 'bought', product: 'of_another_version', receipt: 'r2' });
  await settled();
  assert.equal(types().length, 6, 'what this version does not know stays open in the store');
});

test('what comes from the app out of turn hurts nothing', async () => {
  const { booth, api, told, shell } = open({ age: GROWN });
  shell.onMoney({ t: 'video', seen: true, why: 'seen' });
  shell.onMoney({ t: 'sold', product: 'coins_300', why: 'done' });
  shell.onMoney({ t: 'restored', found: 1 });
  shell.onMoney({ t: 'booth', videos: true, products: [{ id: 'coins_300', price: '' }, { id: '__proto__', price: '1' }, { id: 'coins_1000', price: 'RD$180' }] });
  await settled();
  assert.deepEqual([told.late, api.player.coins, booth.products], [[], 0, [{ id: 'coins_1000', price: 'RD$180' }]]);

  // The page that asked is gone; the one that is here now finds what was promised written in the progress.
  await api.want({ what: 'coins' });
  shell.onMoney({ t: 'video', seen: true, why: 'seen' });
  await settled();
  assert.deepEqual([told.late.map(({ coins }) => coins), api.player.coins], [[HELP_COINS], HELP_COINS]);
});

test('two taps ask for one video', async () => {
  const { booth, api, types, shell } = open({ age: GROWN });
  const first = booth.help({ what: 'coins' });
  await settled();
  const second = booth.help({ what: 'coins' });
  await settled();
  shell.onMoney(SEEN.video);
  assert.deepEqual([(await first).coins, await second, api.player.coins], [HELP_COINS, null, HELP_COINS]);
  assert.equal(types().filter((type) => type === 'video').length, 1);
});

/* ---------- What is seen ---------- */

const look = (sheet, where) => { const words = wordsOf(sheet); words.forEach((text) => read(text, where, { zero: true })); return words.join('\n'); };
const button = (el, text) => el.querySelectorAll('button').find((one) => wordsOf(one).join(' ').includes(text));

test('the game says how it is paid for, today and when there are ads', () => {
  for (const on of [false, true]) {
    const root = emptyRoot();
    fundingSheet(root, { on });
    const text = look(root.querySelector('.sheet'), 'funding');
    assert.match(text, /Jugar es gratis/);
    assert.match(text, on ? /Se financia con anuncios/ : /Se financiará con anuncios.*\n?.*Hoy no hay ninguno/);
    assert.match(text, /Los niños no ven anuncios ni compras/);
  }
});

test('the question about the age hints at nothing, is read back and tells a date that cannot be', async () => {
  const root = emptyRoot();
  const given = [];
  let closed = 0;
  ageSheet(root, { onAge: async (date) => { if (date.year > 2026) throw new Error('bad'); given.push(date); }, onClose: () => { closed += 1; } });
  const sheet = root.querySelector('.sheet');
  const text = () => look(sheet, 'age');
  const year = async (digits) => { for (const digit of digits) await button(sheet, digit).click(); };
  assert.doesNotMatch(text(), /años|mayor|menor|edad|adulto|niñ|padre/i);
  await button(sheet, 'mayo').click();
  await year('2027');
  assert.match(text(), /mayo de 2027/);
  await button(sheet, 'Así es').click();
  assert.match(text(), /Esa fecha no puede ser/);
  await year('18');
  await button(sheet, 'Borrar').click();
  await year('990');
  assert.match(text(), /mayo de 1990/);
  await button(sheet, 'Corregir').click();
  await button(sheet, 'junio').click();
  await year('1990');
  await button(sheet, 'Así es').click();
  assert.deepEqual([given, closed], [[{ year: 1990, month: 6 }], 1]);
});

test('the shop shows the prices of the store and does one thing at a time', async () => {
  const { api, booth } = open({ age: GROWN });
  booth.open();
  await settled();
  const root = emptyRoot();
  const calls = [];
  let answer;
  const slow = (name) => (what) => { calls.push(what ? `${name} ${what}` : name); return new Promise((done) => { answer = done; }); };
  const shop = boothSheet(root, { booth, look: () => api.profile(), onHelp: slow('help'), onBuy: slow('buy'), onRestore: slow('restore'), onFunding: () => calls.push('funding') });
  const { sheet } = shop;
  const text = look(sheet, 'shop');
  for (const words of [/300 monedas/, /1,000 monedas/, /Boleto dorado/, /US\$0\.99/, /25 monedas/, /Hoy te quedan 3/, /Nada de esto hace falta para avanzar/]) assert.match(text, words);
  assert.doesNotMatch(text, /oferta|última|solo hoy|descuento|gratis|apóyanos|minutos/i);
  button(sheet, 'Boleto dorado').click();
  await settled();
  button(sheet, '300 monedas').click();
  await settled();
  assert.deepEqual(calls, ['buy golden_ticket'], 'while the store thinks, nothing else can be bought');
  await api.grant({ product: 'golden_ticket', receipt: 'x' });
  answer('done');
  await settled();
  assert.match(look(sheet, 'shop'), /¡Gracias! Ya es tuyo[^]*Ya lo tienes/);
  for (const [found, words] of [[1, /lo que compraste está aquí/], [0, /No hay compras que recuperar/], [null, /La tienda no contestó/]]) {
    button(sheet, 'Recuperar mis compras').click();
    await settled();
    answer(found);
    await settled();
    assert.match(look(sheet, 'shop'), words);
  }
  api.player.coins = 1234;
  shop.refresh();
  assert.match(look(sheet, 'shop'), /1,234/);
});

test('a lost ride offers the coal that can be paid, and an arrival its coins twice', async () => {
  const { booth, api } = open({ age: GROWN });
  booth.open();
  await settled();
  const words = (card) => (card ? look(card, 'offer') : null);
  const offer = (rescue, more) => { Object.assign(api.player, more); return rescueCard({ rescue, profile: api.profile() }, { booth, api, onRefuel: async (by) => { taken.push(by); return false; } }); };
  const taken = [];
  assert.equal(offer(null, {}), null);
  const both = offer({ coal: 4, price: 60 }, { coins: 60 });
  assert.match(words(both), /Con 4 de carbón más todavía llegas[^]*60[^]*Seguir con un video/);
  for (const one of both.querySelectorAll('button')) await one.click();
  assert.deepEqual(taken, ['coins'], 'after a tap the whole offer waits');
  assert.doesNotMatch(words(offer({ coal: 4, price: 60 }, { coins: 59 })), /60/);
  const gift = offer({ coal: 5, price: 0 }, { coins: 0 });
  assert.equal(gift.querySelectorAll('button').length, 1);
  assert.match(words(gift), /Quien las acierta todas/);
  await api.grant({ product: 'golden_ticket', receipt: 'x' });
  assert.match(words(offer({ coal: 4, price: 60 }, { coins: 0 })), /Seguir con tu boleto/);

  const root = emptyRoot();
  const twice = doubleUp({ coins: 45, profile: api.profile() }, { booth, api, onDouble: async () => ({ coins: 45, profile: { coins: 90 } }) });
  root.append(twice);
  assert.match(words(twice), /Otras 45 con tu boleto/);
  await twice.querySelector('button').click();
  assert.match(words(root), /¡45 más! Ya tienes 90/);
  assert.equal(doubleUp({ coins: 0, profile: api.profile() }, { booth, api, onDouble() {} }), null);
});
