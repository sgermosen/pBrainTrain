// Money: what a purchase and a video give, to whom they are offered, and that nobody pays twice nor is left without it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Booth } from '../js/booth.js';
import { seeded } from '../js/core/random.js';
import { coalAtBest } from '../js/core/yard.js';
import { Game } from '../js/engine/game.js';
import { HELP_COINS, HELPS_PER_DAY, PRODUCTS, RESCUE } from '../js/engine/world.js';
import { giveBack } from '../js/pretend.js';
import { ageSheet, boothSheet, doubleUp, fundingSheet, rescueCard, waitSheet } from '../js/ui/booth-sheets.js';
import { diaryText } from '../js/ui/diary.js';
import { covered, h, redraw, uncover, uncovered } from '../js/ui/dom.js';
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
    assert.deepEqual([api.player.levels[level] ?? null, api.player.trips], [before.level, before.trips], 'as if it had not been lost');
    await refuses(api.refuel(run.runId), 'not_allowed');
    const best = coalAtBest(api.find(run.runId).yard);
    assert.ok(best >= RESCUE.spare, `the best way leaves ${best}`);

    const end = await goOn(api, level, seed % 3 ? 1 : 0.5, seed);
    assert.equal(end.run.runId, run.runId, 'the same ride');
    assert.equal(end.result.rescue, null, 'once in a ride');
    assert.equal(end.result.fuel, price ? 'coins' : 'gift');
    assert.deepEqual([api.player.trips.length, api.today().rides], [1, before.rides + 1], 'it ended twice and counts once');
    if (!end.result.won) { assert.equal(api.player.levels[level].tries, 1); continue; }
    arrived += 1;
    assert.equal(end.result.stars, 1);
    read(wonText(end.result, run.level), 'won with more coal');
    read(diaryText(await api.diary()), 'diary', { zero: true });
  }
  assert.ok(arrived > 8, `only ${arrived} arrived`);
});

test('a ride that went on with more coal and is left halfway was lost: whoever paid has what the platform had promised', async () => {
  for (const leave of [(api, run) => api.abandon(run.runId), (api) => api.start({ kind: 'level', level: 1 })]) {
    const { api, run, level, before } = await lost(5, { coins: RESCUE.price });
    const after = structuredClone(api.player.levels[level]);
    await api.refuel(run.runId);
    await leave(api, run);
    assert.deepEqual([api.player.levels[level], api.player.trips.length, api.today().rides], [after, 1, before.rides + 1]);
    assert.equal(api.player.trips[0].fuel, 'coins');
    assert.ok(after.tries === 1 && after.missed.length > 0);
  }
  // The day of the loss is already counted, and the one when it is dropped has done nothing.
  const { api: next, run: old, later } = await lost(5, { coins: RESCUE.price });
  await next.refuel(old.runId);
  const before = [next.player.days.length, next.player.travelled];
  later(1);
  await next.abandon(old.runId);
  assert.deepEqual([next.today().rides, next.player.days.length, next.player.travelled, next.player.trips.length], [0, ...before, 1]);
  // And one that never was lost is only left.
  const { api } = player(3, 4);
  const run = await api.start({ kind: 'level', level: 5 });
  await api.abandon(run.runId);
  assert.deepEqual([api.player.levels[5], api.player.trips, api.today().rides], [undefined, [], 0]);
});

test('what was asked elsewhere meanwhile is not asked again when the lost ride goes on', async () => {
  let let_go = 0;
  for (let seed = 1; seed <= 12; seed++) {
    const { api, run } = await lost(seed, { coins: RESCUE.price });
    const { yard, seats } = api.find(run.runId);
    const waits = yard.lanes.map(([front]) => front).find((wagon) => wagon && seats[wagon.id] && !seats[wagon.id].helped);
    if (!waits) continue;
    const { key } = seats[waits.id];
    api.letGo(null, key);
    const { state } = await api.refuel(run.runId);
    assert.ok(state.lanes.every(([front]) => !front || front.question), 'every siding asks something');
    assert.ok(!Object.values(api.find(run.runId).seats).some((seat) => seat.key === key), `seed ${seed}`);
    let_go += 1;
  }
  assert.ok(let_go > 6);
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
  assert.ok(profile.ticket && profile.paints.includes('dorada') && profile.paint === 'dorada', 'and the train wears it');
  await api.buy({ item: 'paint', paint: 'uva' });
  assert.ok((await api.journey()).shop.paints.some(({ key }) => key === 'dorada'));
  // On another phone the store tells the same purchase with another receipt.
  await api.grant({ product: 'golden_ticket', receipt: 'four' });
  assert.deepEqual([api.player.paints.filter((key) => key === 'dorada').length, api.player.paint], [1, 'uva'], 'told again, it does not paint the train again');
  // A save that lost the ticket and not its receipt gets it back.
  api.player.ticket = false;
  assert.equal((await api.grant({ product: 'golden_ticket', receipt: 'three' })).profile.ticket, true);
  for (const wrong of [{ product: 'lives', receipt: 'x' }, { product: 'toString', receipt: 'x' }, { product: 'coins_300' }]) await refuses(api.grant(wrong), 'not_found');
  assert.equal(api.player.coins, 1300);
});

test('whoever stops pretending gives back what nobody paid for, and only that', async () => {
  const { api } = player(1, 3);
  await api.grant({ product: 'golden_ticket', receipt: 'prueba-1' });
  await api.tellAge({ year: 2018, month: 5 });
  await api.askedAge();
  giveBack(api);
  assert.deepEqual([api.player.ticket, api.player.paint, api.player.paints, api.player.receipts], [false, 'uva', ['uva'], []]);
  assert.deepEqual([api.profile().age, api.profile().ageAsked], ['unknown', false], 'and can say another age the next time');
  await api.grant({ product: 'golden_ticket', receipt: 'GPA.1' });
  giveBack(api);
  assert.deepEqual([api.player.ticket, api.player.paints, api.player.receipts], [true, ['uva', 'dorada'], ['GPA.1']]);
  assert.deepEqual(api.player.unsaid, []);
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
function open({ stations = 4, age = null, videos = true, products = Object.keys(PRODUCTS), answers = {}, settled } = {}) {
  const { api, later } = player(1, stations);
  const heard = [];
  const told = { grants: [], late: [], asked: 0, changes: 0, covers: [] };
  const shell = {
    settled, funding: { ads: videos, shop: products.length > 0 },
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
    onWait: (type, giveUp) => { const cover = { type, giveUp, on: true }; told.covers.push(cover); return () => { cover.on = false; }; },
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
    assert.deepEqual(told.covers.map(({ type, on }) => [type, on]), [['video', false], ['video', false]], 'and the page was covered meanwhile');
    heard.length = 0;
    await booth.open();
    assert.deepEqual(heard.map(({ type }) => type), ['stock', 'age'], 'and it is told in every session');
  }
});

test('nothing is asked for before this page is sure to have the good copy of the progress', async () => {
  let settle;
  const { booth, types } = open({ settled: new Promise((done) => { settle = done; }) });
  booth.open();
  await settled();
  assert.deepEqual(types(), []);
  settle();
  await settled();
  assert.deepEqual(types(), ['stock']);
});

test('the question about the age comes by itself once, where something is sold and before anything is offered', async () => {
  const closed = open({ videos: false, products: [] });
  await closed.booth.open();
  await settled();
  await closed.booth.meet();
  assert.deepEqual([closed.told.asked, closed.api.profile().ageAsked], [0, false], 'where nothing is sold nobody is asked');

  const shy = open();
  await shy.booth.open();
  await settled();
  assert.equal(shy.booth.pays(shy.api.profile()), null, 'nothing is offered to whoever has not said it');
  await shy.booth.meet();
  await shy.booth.meet();
  assert.equal(shy.told.asked, 1);
  assert.equal(await shy.booth.grown(), false);
  assert.equal(shy.told.asked, 2, 'and it is asked again at the door of the shop');

  const { booth, api, told } = open({ age: GROWN });
  await booth.open();
  await settled();
  await booth.meet();
  assert.deepEqual([told.asked, booth.pays(api.profile())], [1, 'video']);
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

test('the helps of the golden ticket need neither signal nor store', async () => {
  const { booth, api } = open({ videos: false, products: [] });
  await api.tellAge(GROWN);
  assert.ok(!booth.sells(api.profile()));
  await api.grant({ product: 'golden_ticket', receipt: 'one' });
  assert.ok(booth.sells(api.profile()));
  assert.equal((await booth.help({ what: 'coins' })).coins, HELP_COINS);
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

test('an app that does not answer leaves nobody waiting, and what it brings later is not lost', async () => {
  const { booth, api, told, shell, types } = open({ age: GROWN });
  const first = booth.help({ what: 'coins' });
  await settled();
  const [cover] = told.covers;
  assert.ok(cover.on);
  cover.giveUp();
  assert.deepEqual([await first, cover.on, api.player.coins], [null, false, 0]);
  shell.onMoney(SEEN.video);
  await settled();
  assert.deepEqual([told.late.length, api.player.coins], [1, HELP_COINS], 'whoever watched it has it');

  for (const [act, end] of [[() => booth.buy('coins_300'), 'left'], [() => booth.restore(), null]]) {
    const waits = act();
    await settled();
    told.covers.at(-1).giveUp();
    assert.equal(await waits, end);
  }
  const again = booth.help({ what: 'coins' });
  await settled();
  shell.onMoney(SEEN.video);
  assert.equal((await again).coins, HELP_COINS);
  assert.deepEqual(types(), ['age', 'video', 'drop', 'buy', 'restore', 'video'], 'and the app is told that nobody waits for the video');
});

test('a purchase that nobody has just asked for stays written until the player is told', async () => {
  const { api, booth, shell, told } = open({ age: GROWN });
  const bought = (product, receipt) => shell.onMoney({ t: 'bought', product, receipt });
  bought('coins_300', 'paid in cash two days ago');
  const buying = booth.buy('coins_1000');
  await settled();
  bought('coins_1000', 'now');
  bought('coins_300', 'another day');
  await settled();
  shell.onMoney({ t: 'sold', product: 'coins_1000', why: 'done' });
  await buying;
  const back = booth.restore();
  await settled();
  bought('golden_ticket', 'of the other phone');
  await settled();
  shell.onMoney({ t: 'restored', found: 1 });
  assert.equal(await back, 1);
  assert.deepEqual(told.grants.map(({ product }) => product), ['coins_300', 'coins_1000', 'coins_300', 'golden_ticket']);
  // Not even closing the app before is enough to lose it.
  const again = new Game({ seed: 1, store: { load: () => JSON.stringify(api.player), save() {} } });
  assert.deepEqual(again.profile().unsaid, ['coins_300', 'coins_300']);
  assert.deepEqual([(await again.said()).products, again.profile().unsaid], [['coins_300', 'coins_300'], []]);
});

test('what the store says of another purchase is not the answer to this one', async () => {
  const { booth, shell } = open({ age: GROWN });
  const waits = booth.buy('golden_ticket');
  await settled();
  let end = null;
  waits.then((why) => { end = why; });
  shell.onMoney({ t: 'sold', product: 'coins_300', why: 'done' });
  await settled();
  assert.equal(end, null);
  shell.onMoney({ t: 'sold', product: 'golden_ticket', why: 'cancelled' });
  assert.equal(await waits, 'cancelled');
});

test('two taps ask for one video', async () => {
  const { booth, api, types, shell } = open({ age: GROWN });
  const first = booth.help({ what: 'coins' });
  await settled();
  const second = booth.help({ what: 'double', runId: 'another' });
  await settled();
  assert.equal(api.player.wanted.what, 'coins', 'what the first one is for is still written down');
  shell.onMoney(SEEN.video);
  assert.deepEqual([(await first).coins, await second, api.player.coins], [HELP_COINS, null, HELP_COINS]);
  assert.equal(types().filter((type) => type === 'video').length, 1);
});

/* ---------- What is seen ---------- */

const look = (sheet, where) => { const words = wordsOf(sheet); words.forEach((text) => read(text, where, { zero: true })); return words.join('\n'); };
const button = (el, text) => el.querySelectorAll('button').find((one) => wordsOf(one).join(' ').includes(text));

test('the game says how it is paid for, today and the day it has each thing', () => {
  for (const [ads, shop, words] of [[false, false, /Hoy no hay anuncios ni compras\.\s+Se financia con fondos personales de su creador\./], [true, true, /Se financia con anuncios y compras\.[^]*Lo que se vende da /],
    [true, false, /Se financia con anuncios\./], [false, true, /Se financia con compras\.[^]*Lo que se vende da /]]) {
    const root = emptyRoot();
    fundingSheet(root, { ads, shop });
    const text = look(root.querySelector('.sheet'), 'funding');
    assert.match(text, /Jugar es gratis/);
    assert.match(text, words);
    assert.doesNotMatch(text, /\p{L}+(rá|rán)(?!\p{L})/u, 'nothing of what may come one day');
    assert.doesNotMatch(text, /[Dd]ona|PayPal|contribui|ayud/, 'only an app that can open the page about helping speaks of it');
    if (!ads && shop) assert.doesNotMatch(text, /anuncio/);
    if (ads && !shop) assert.doesNotMatch(text, /[Cc]ompra|vende/);
    assert.doesNotMatch(text, /niñ|menor|años|privacidad/i, 'what a child does not get is not told before the question');
  }
  const root = emptyRoot();
  let opened = 0;
  fundingSheet(root, { ads: false, shop: false, onPolicy: () => { opened += 1; } });
  button(root, 'Política de privacidad').click();
  assert.equal(opened, 1);
  const asks = emptyRoot();
  fundingSheet(asks, { ads: false, shop: false, onContribute: () => { opened += 1; } });
  assert.match(look(asks.querySelector('.sheet'), 'funding'), /¿Te gusta el juego\?[^]*con dinero o sin él/);
  button(asks, 'Ver cómo contribuir').click();
  assert.equal(opened, 2);
  assert.ok(root.querySelector('.shade'), 'whoever comes back from reading it finds the game as it was');
});

test('the page is covered while the app looks for a video, and there is a way out only if it takes long', (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'setInterval'] });
  for (const type of ['video', 'buy', 'restore']) {
    const root = emptyRoot();
    let left = 0;
    const uncover = waitSheet(root, { type, onLeave: () => { left += 1; } });
    const sheet = root.querySelector('.sheet');
    look(sheet, type);
    assert.deepEqual([sheet.querySelectorAll('button').length, left], [0, 0]);
    root.querySelector('.shade').click();
    assert.ok(root.querySelector('.shade'), 'a tap outside does not close it');
    t.mock.timers.tick(12000);
    look(sheet, type);
    button(sheet, 'Dejarlo').click();
    assert.equal(left, 1);
    uncover();
    assert.deepEqual([left, root.querySelector('.shade')], [1, null]);
  }
  const root = emptyRoot();
  waitSheet(root, { type: 'video', onLeave() {} })();
  t.mock.timers.tick(20000);
  assert.equal(root.querySelector('.sheet'), null);
  // Behind the video that has already begun nobody is waiting.
  let begun = true;
  waitSheet(root, { type: 'video', onLeave() {}, away: () => begun });
  t.mock.timers.tick(30000);
  assert.equal(button(root, 'Dejarlo'), undefined);
  begun = false;
  // Nor under something else that has opened over it.
  fundingSheet(root, { ads: false, shop: false });
  t.mock.timers.tick(30000);
  assert.equal(button(root, 'Dejarlo'), undefined);
  button(root, 'Entendido').click();
  t.mock.timers.tick(12000);
  button(root, 'Dejarlo').click();
});

test('a link that takes away what covers the map leaves nobody waiting', (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'setInterval'] });
  const root = emptyRoot();
  const closed = [];
  ageSheet(root, { onAge() {}, onClose: () => closed.push('age') });
  waitSheet(root, { type: 'video', onLeave: () => closed.push('video') });
  uncover();
  uncover();
  assert.deepEqual([closed, root.querySelector('.shade')], [['video', 'age'], null]);
});

test('what has to be told waits until nothing covers the screen', async () => {
  const root = emptyRoot();
  const told = [];
  await uncovered();
  fundingSheet(root, { ads: false, shop: false });
  ageSheet(root, { onAge() {} });
  uncovered().then(() => told.push('free'));
  button(root, 'Ahora no').click();
  await settled();
  assert.deepEqual([told, covered()], [[], true], 'one of the two is still there');
  button(root, 'Entendido').click();
  await settled();
  assert.deepEqual([told, covered()], [['free'], false]);
});

test('what is drawn again keeps the focus, the same button or the one in its place', () => {
  const root = emptyRoot();
  const [play, purse] = [h('button', {}, '¡Súbete!'), h('button', {}, '180')];
  root.append(play, purse);
  play.focus();
  redraw(root, [h('p', {}, 'Mañana'), play]);
  assert.equal(document.activeElement, play);
  const [again, more] = [h('button', {}, '¡Súbete!'), h('button', {}, '205')];
  redraw(root, [again, more]);
  assert.equal(document.activeElement, more, 'it was the second one');
  redraw(h('div', {}), [h('button', {}, 'Mi tren')]);
  assert.equal(document.activeElement, more, 'and nobody else takes it');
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
  const { api, booth } = open();
  await api.tellAge(GROWN);
  booth.open();
  await settled();
  const root = emptyRoot();
  const calls = [];
  let answer;
  const slow = (name) => (what) => { calls.push(what ? `${name} ${what}` : name); return new Promise((done) => { answer = done; }); };
  const shop = boothSheet(root, { booth, look: () => api.profile(), onHelp: slow('help'), onBuy: slow('buy'), onRestore: slow('restore'), onFunding: () => calls.push('funding') });
  const { sheet } = shop;
  const text = look(sheet, 'shop');
  for (const words of [/300 monedas/, /1,000 monedas/, /Boleto dorado/, /US\$0\.99/, /25 monedas/, /Viendo un anuncio\. Hoy te quedan 3 ayudas/, /Nada de esto hace falta para avanzar/, /se recupera en otro teléfono con la misma cuenta de la tienda; las monedas, no/]) assert.match(text, words);
  assert.doesNotMatch(text, /oferta|última|solo hoy|descuento|gratis|apóyanos|minutos/i);
  for (const [used, words] of [[1, /Hoy te quedan 2 ayudas/], [2, /Hoy te queda 1 ayuda\./], [3, /Mañana hay más/]]) {
    api.today().helps = used;
    shop.refresh();
    assert.match(look(sheet, 'shop'), words);
  }
  api.today().helps = 0;
  shop.refresh();
  button(sheet, 'Boleto dorado').click();
  await settled();
  button(sheet, '300 monedas').click();
  await settled();
  assert.deepEqual(calls, ['buy golden_ticket'], 'while the store thinks, nothing else can be bought');
  await api.grant({ product: 'golden_ticket', receipt: 'x' });
  answer('done');
  await settled();
  assert.match(look(sheet, 'shop'), /¡Gracias! Tu locomotora ya es dorada[^]*Ya lo tienes/);
  assert.match(wordsOf(document.activeElement).join(' '), /¡Gracias!/, 'the focus goes to how it ended');
  for (const [end, words] of [['done', /¡Gracias! Ya son tuyas/], ['pending', /todavía no confirma/], ['left', /Si llegaste a pagar/], ['failed', /no se hizo/]]) {
    button(sheet, '300 monedas').click();
    await settled();
    answer(end);
    await settled();
    assert.match(look(sheet, 'shop'), words);
  }
  for (const [given, words] of [[{ coins: 25 }, /¡25 monedas más!/], [null, /^(?![^]*monedas más)/]]) {
    button(sheet, '25 monedas').click();
    await settled();
    answer(given);
    await settled();
    assert.match(look(sheet, 'shop'), words);
  }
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
  // One that was paid in cash arrives while another waits.
  button(sheet, '300 monedas').click();
  await settled();
  shop.tell('Llegó tu compra. Aquí están 300 monedas.');
  answer('cancelled');
  await settled();
  assert.match(look(sheet, 'shop'), /Llegó tu compra/);
  // Whoever changes their mind is left where they were, and not on the video.
  button(sheet, 'Boleto dorado')?.focus();
  button(sheet, '1,000 monedas').focus();
  button(sheet, '1,000 monedas').click();
  await settled();
  answer('cancelled');
  await settled();
  assert.match(wordsOf(document.activeElement).join(' '), /1,000 monedas/);
  // Without signal and with the three helps used, the ticket still says when they come back.
  Object.assign(booth, { videos: false, products: [] });
  api.today().helps = 3;
  shop.refresh();
  assert.match(look(sheet, 'shop'), /25 monedas\nMañana hay más/);
});

test('where there are only ads the shop says nothing of purchases', async () => {
  const { api, booth } = open({ products: [] });
  await api.tellAge(GROWN);
  booth.open();
  await settled();
  const root = emptyRoot();
  boothSheet(root, { booth, look: () => api.profile() });
  const text = look(root.querySelector('.sheet'), 'shop');
  assert.match(text, /25 monedas/);
  assert.doesNotMatch(text, /[Cc]ompra|[Bb]oleto|teléfono/);
});

test('where there are only purchases the shop says nothing of ads', async () => {
  const { api, booth } = open({ videos: false });
  await api.tellAge(GROWN);
  booth.open();
  await settled();
  const root = emptyRoot();
  const shop = boothSheet(root, { booth, look: () => api.profile() });
  const text = look(shop.sheet, 'shop');
  for (const words of [/300 monedas/, /1,000 monedas/, /Boleto dorado\nTres ayudas cada día, monedas o carbón\. Y la locomotora dorada\./, /Recuperar mis compras/]) assert.match(text, words);
  assert.doesNotMatch(text, /anuncio|video|25 monedas/);
  await api.grant({ product: 'golden_ticket', receipt: 'x' });
  shop.refresh();
  const mine = look(shop.sheet, 'shop');
  assert.match(mine, /25 monedas\nCon tu boleto dorado\. Hoy te quedan 3 ayudas\./);
  assert.doesNotMatch(mine, /anuncio|video/);
});

test('a lost ride offers the coal that can be paid, and an arrival its coins twice', async () => {
  const { booth, api } = open({ age: GROWN });
  booth.open();
  await settled();
  const words = (card) => (card ? look(card, 'offer') : null);
  const offer = (rescue, more) => { Object.assign(api.player, more); return rescueCard({ rescue, profile: api.profile() }, { booth, api, onRefuel: async (by) => { taken.push(by); return false; } }); };
  const taken = [];
  assert.equal(offer(null, {}), null);
  // Whoever has not said their age sees only what their own coins pay.
  assert.match(words(offer({ coal: 4, price: 60 }, { coins: 60 })), /60/);
  assert.doesNotMatch(words(offer({ coal: 4, price: 60 }, { coins: 60 })), /anuncio/);
  assert.equal(offer({ coal: 4, price: 60 }, { coins: 59 }), null);
  await api.tellAge(GROWN);
  const both = offer({ coal: 4, price: 60 }, { coins: 60 });
  assert.match(words(both), /Con 4 de carbón más todavía puedes completar el pedido y ganar una estrella[^]*60[^]*Ver un anuncio y seguir/);
  const place = emptyRoot();
  place.append(both);
  for (const one of both.querySelectorAll('button')) await one.click();
  assert.deepEqual(taken, ['coins'], 'after a tap the whole offer waits');
  assert.equal(document.activeElement, place.querySelector('button'), 'and made again, it keeps the focus');
  await place.querySelectorAll('button')[1].click();
  assert.match(wordsOf(document.activeElement).join(' '), /Ver un anuncio y seguir/, 'on what was pressed: the next key pays no coins');
  assert.doesNotMatch(words(offer({ coal: 4, price: 60 }, { coins: 59 })), /60/);
  const gift = offer({ coal: 5, price: 0 }, { coins: 0 });
  assert.equal(gift.querySelectorAll('button').length, 1);
  assert.match(words(gift), /Quien las acierta todas/);
  await api.grant({ product: 'golden_ticket', receipt: 'x' });
  assert.match(words(offer({ coal: 4, price: 60 }, { coins: 0 })), /Seguir con tu boleto/);

  const root = emptyRoot();
  const twice = doubleUp({ coins: 45, profile: api.profile() }, { booth, api, onDouble: async () => ({ coins: 45, profile: { coins: 90 } }) });
  root.append(twice);
  assert.match(words(twice), /45 monedas más con tu boleto/);
  await twice.querySelector('button').click();
  assert.match(words(root), /¡45 monedas más! Ya tienes 90/);
  assert.equal(doubleUp({ coins: 0, profile: api.profile() }, { booth, api, onDouble() {} }), null);
});
