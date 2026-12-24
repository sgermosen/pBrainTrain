// Every sheet opens with what the engine really gives, says something true to read and does one thing for each button.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { seeded } from '../js/core/random.js';
import { packLine, packOne } from '../js/engine/dare.js';
import { STATIONS } from '../js/engine/world.js';
import { diaryText } from '../js/ui/diary.js';
import * as sheets from '../js/ui/sheets.js';
import { emptyRoot, wordsOf } from './page.mjs';
import { player, read, ride } from './play.mjs';

const deps = { sound: { tap() {} }, share: async () => 'shared', framed: false, link: 'https://example.org/jugar' };
const DEMO = { sound: { music: true, effects: false, tap() {} } };

/** Opens a sheet and reads it whole. */
function open(name, options) {
  const root = emptyRoot();
  sheets[name](root, options);
  const sheet = root.querySelector('.sheet');
  const words = wordsOf(sheet);
  words.forEach((text) => read(text, name, { zero: true }));
  return { root, sheet, text: words.join('\n'), press: (selector) => sheet.querySelector(selector).click() };
}

test('a link opens its sheet, whatever it asks for and whoever made it', async () => {
  const { api } = player(3);
  const marks = [true, false, true, true, true];
  const line = (side) => `#${packLine({ day: api.day(), marks, doubleAt: 3, ...side }, api.dailyKeys())}`;
  const see = async (hash) => {
    let rides = 0;
    const seen = open('dareSheet', { dare: await api.dare(hash), deps, onRide: () => { rides += 1; } });
    return { ...seen, go: async () => { await seen.press('.sun'); await seen.press('.sun'); return rides; } };
  };
  const one = await see(`#${packOne(api.bank[7].key)}`);
  assert.match(one.text, /Te mandaron una pregunta/);
  assert.equal(await one.go(), 1, 'one ride, however many times it is tapped');
  const fresh = await see(line());
  assert.match(fresh.text, /¡Te retaron!\nTrajo 5 de 6 vagones/);
  assert.equal(await fresh.go(), 1);

  const { result } = await ride(api, { kind: 'daily' }, seeded(2), 0.6);
  const [mine, other] = [result.marks, result.marks.map((ok) => !ok)];
  assert.match((await see(line({ marks: mine, doubleAt: result.doubleAt }))).text, /Este reto te suena/);
  const against = async (theirs, doubleAt = result.doubleAt) => (await see(line({ marks: theirs, doubleAt }))).text;
  assert.match(await against(other), result.points > 3 ? /¡Ganaste \d a \d!/ : /Te ganó \d a \d/);
  assert.match(await against([false, false, false, false, false]), /¡Ganaste \d a 0!/);
  assert.match(await against([true, true, true, true, true]), /Te ganó 6 a \d/);
});

test('the ticket of every station tells what it asks for, also with a ride left somewhere else', async () => {
  for (let number = 1; number <= STATIONS.length + 8; number++) {
    const { api } = player(number, Math.max(number - 1, 4));
    const left = await api.start({ kind: 'level', level: 2 });
    await api.answer(left.runId, { step: 0, lane: 0, option: 0, elapsedMs: 9000 });
    const journey = await api.journey();
    const level = journey.levels[number - 1] ?? journey.free;
    let [rides, bought] = [0, 0];
    api.player.coins = 500;
    const { text, sheet, press } = open('ticketSheet', { ...journey, level, onRide: () => { rides += 1; }, onBuy: async (item) => { bought += 1; return (await api.buy({ item })).profile; } });
    assert.ok(text.includes(level.title) && (number === 2) !== /Dejaste un viaje a medias/.test(text), text);
    const kit = sheet.querySelector('.kit');
    if (kit && !kit.disabled) { await press('.kit'); await press('.kit'); assert.equal(bought, 2); }
    await press('.sun');
    await press('.sun');
    assert.equal(rides, 1);
  }
});

test('the day, the week, the train and the goodbyes', async () => {
  const { api, later } = player(5);
  const daily = async () => open('dailySheet', { daily: (await api.journey()).daily, deps, onRide() {} }).text;
  assert.match(await daily(), /Un solo intento/);
  await ride(api, { kind: 'daily' }, seeded(4), 0);
  assert.match(await daily(), /Ya hiciste el de hoy/);
  open('trainSheet', { journey: await api.journey(), steel: [], diary: null, deps, onPaint() {}, onClassic: null, onSkip: null });
  later(2);
  for (let trip = 0; trip < 2; trip++, later(8)) {
    const journey = await api.journey();
    let [asked, put] = [0, 0];
    const rematch = open('rematchSheet', { profile: journey.profile, onRide: () => { asked += 1; }, onLater: () => { put += 1; } });
    await rematch.press('.quiet');
    await rematch.press('.sun');
    assert.deepEqual([asked, put], [0, 1], 'whoever says later does not get on');
    await ride(api, { kind: 'rematch' }, seeded(6), 1);
  }
  const journey = await api.journey();
  assert.ok(journey.profile.steel > 0);
  api.player.coins = 500;
  const train = open('trainSheet', { journey: await api.journey(), steel: (await api.train()).steel, diary: diaryText(await api.diary()), deps, onPaint: async (paint) => (await api.buy({ item: 'paint', paint })).profile, onClassic() {}, onSkip() {} });
  assert.match(train.text, /Vagones de acero/);
  for (const i of journey.shop.paints.keys()) await train.sheet.querySelectorAll('.paint')[i].click();
  assert.equal(train.sheet.querySelectorAll('.paint.on').length, 1);
  for (const teaser of [journey.teaser, null, '¿Qué capital de América está más alta?']) {
    open('weekSheet', { profile: journey.profile, teaser });
    open('closingSheet', { profile: journey.profile, teaser, onDone() {}, onStay() {} });
  }
});

test('the pause closes once and does what it was asked', async () => {
  const done = [];
  const pause = () => open('pauseSheet', { ...DEMO, keeps: true, onClose: () => done.push('close'), onRestart: () => done.push('restart'), onExit: () => done.push('exit'), onSettings: () => done.push('settings') });
  const one = pause();
  await one.press('.switch');
  await one.press('.sun');
  await one.press('.soft');
  await one.press('.quiet');
  assert.deepEqual(done.splice(0), ['settings', 'close']);
  await pause().press('.soft');
  assert.deepEqual(done.splice(0), ['close', 'restart']);
  const last = pause();
  await last.root.querySelector('.shade').click();
  await last.press('.quiet');
  assert.deepEqual(done, ['close'], 'a sheet that is leaving does nothing else');
  open('confirmSheet', { title: 'Tu viaje te espera', text: 'Tu tren sigue en el Expreso del día.', yes: 'Seguir el viaje', no: 'Ahora no', onYes() {} });
});
