// Every sheet opens with what the engine really gives, says something true to read and does one thing for each button.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { seeded } from '../js/core/random.js';
import { packLine, packOne } from '../js/engine/dare.js';
import { STATIONS, TOOLS_FROM } from '../js/engine/world.js';
import { diaryText } from '../js/ui/diary.js';
import * as gameSheets from '../js/ui/games-sheets.js';
import * as sheets from '../js/ui/sheets.js';
import { emptyRoot, wordsOf } from './page.mjs';
import { player, read, ride } from './play.mjs';

const deps = { sound: { tap() {}, tick() {} }, haptics: { light() {} }, share: async () => 'shared', framed: false, link: 'https://example.org/jugar' };
const DEMO = { sound: { music: true, effects: false, tap() {} } };

/** Opens a sheet and reads it whole. */
function open(name, options) {
  const root = emptyRoot();
  ({ ...sheets, ...gameSheets })[name](root, options);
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
  let shops = 0;
  for (let number = 1; number <= STATIONS.length + 8; number++) {
    const { api } = player(number, Math.max(number - 1, 4));
    api.player.coins = 140;
    api.player.given = Object.keys(TOOLS_FROM).filter((key) => TOOLS_FROM[key].station < number);
    const left = await api.start({ kind: 'level', level: 2 });
    await api.answer(left.runId, { step: 0, lane: 0, option: 0, elapsedMs: 9000 });
    const journey = await api.journey();
    const level = journey.levels[number - 1] ?? journey.free;
    let [rides, bought] = [0, 0];
    const { text, sheet, press } = open('ticketSheet', { ...journey, level, deps, onRide: () => { rides += 1; }, onBuy: async (item) => { bought += 1; return (await api.buy({ item })).profile; } });
    assert.ok(text.includes(level.title) && (number === 2) !== /Dejaste un viaje a medias/.test(text), text);
    if (sheet.querySelector('.kit')) {
      // The coins are enough for four jokers. Asked for one more, it says what is missing and buys nothing.
      for (let n = 0; n < 6; n++) await press('.kit');
      assert.deepEqual([bought, api.player.coins, sheet.querySelector('.kit').querySelector('small').textContent], [4, 20, 'Faltan10']);
      shops += 1;
    }
    await press('.sun');
    await press('.sun');
    assert.equal(rides, 1);
  }
  assert.ok(shops > 10, `${shops} tickets sell tools`);
});

test('the day, the week, the train and the goodbyes', async () => {
  const { api, later } = player(5);
  const daily = async () => open('dailySheet', { daily: (await api.journey()).daily, deps, onRide() {} }).text;
  assert.match(await daily(), /Un solo intento/);
  await ride(api, { kind: 'daily' }, seeded(4), 0);
  assert.match(await daily(), /Ya hiciste el de hoy/);
  open('trainSheet', { journey: await api.journey(), steel: [], diary: null, deps, onPaint() {}, onSkip: null });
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
  const train = open('trainSheet', { journey: await api.journey(), steel: (await api.train()).steel, diary: diaryText(await api.diary()), deps, onPaint: async (paint) => (await api.buy({ item: 'paint', paint })).profile, onSkip() {}, onKeep: async () => 'Copia guardada.', onBring: async () => null });
  const [keep, bring] = train.sheet.querySelector('.copies').children;
  await bring.click();
  assert.doesNotMatch(wordsOf(train.sheet).join('\n'), /Copia guardada/, 'whoever chose no file is told nothing');
  await keep.click();
  assert.match(wordsOf(train.sheet).join('\n'), /Tu progreso\nCopia guardada\./);
  const copy = (theirs, mine) => open('copySheet', { copy: theirs, mine, onYes() {} }).text;
  const none = { stations: 0, stars: 0, coins: 0, day: null };
  assert.match(copy({ stations: 12, stars: 30, coins: 1240, day: api.day() }, { ...none, stations: 1, coins: 1 }), /Es del \d+ de \p{L}+\. Tiene 12 estaciones, 30 estrellas y 1,240 monedas\. Borra lo que hay aquí: 1 estación y 1 moneda\./u);
  assert.match(copy({ ...none, coins: 5 }, none), /¿Traer esta copia\?\nTiene 5 monedas\.\n/);
  assert.match(copy(none, none), /Está vacía\.\n/);
  assert.match(train.text, /Vagones de acero/);
  assert.match(train.text, /Tu progreso\nSe guarda en este teléfono/);
  const paid = [];
  for (const [i, { key, name, price }] of journey.shop.paints.entries()) {
    const { coins, paint } = api.player;
    const tap = () => train.sheet.querySelectorAll('.paint')[i].click();
    await tap();
    await tap();
    if (key === 'uva') continue;
    assert.deepEqual([api.player.coins, api.player.paint], [coins, paint], `${name} is only tried on`);
    const till = train.sheet.querySelector('.try-on');
    const [words, way] = [wordsOf(till).join(' '), till.querySelector('.btn')];
    read(words, 'try-on');
    if (price > coins) { assert.ok(!way && words.includes(`Te faltan ${price - coins} monedas`), words); continue; }
    await way.click();
    assert.deepEqual([api.player.coins, api.player.paint, till.children.length], [coins - price, key, 0]);
    paid.push(key);
  }
  assert.deepEqual(paid, ['fresa', 'menta'], 'what 500 coins reach');
  await train.sheet.querySelectorAll('.paint')[0].click();
  assert.equal(api.player.paint, 'uva', 'what is owned is put on at once');
  assert.ok(train.sheet.querySelectorAll('.paint')[0].classList.contains('on'));
  assert.equal(train.sheet.querySelectorAll('.paint.on').length, 1);
  for (const teaser of [journey.teaser, null, '¿Qué capital de América está más alta?']) {
    open('weekSheet', { profile: journey.profile, teaser });
    const chosen = [];
    const goodbye = () => open('closingSheet', { profile: journey.profile, teaser, onDone: () => chosen.push('done'), onStay: () => chosen.push('stay') });
    assert.match(goodbye().text, /Puedes seguir todo lo que quieras/);
    await goodbye().press('.sun');
    await goodbye().press('.quiet');
    assert.deepEqual(chosen, ['stay', 'done'], 'the main button goes on');
  }
});

test('the car of games names every kind of challenge, and the worlds of the cards say what opens them', async () => {
  const { api } = player(4);
  const asked = [];
  const see = async (name, more = {}) => open(name, { games: await api.games(), deps, onPlay: (what) => asked.push(what), onCards: () => asked.push('cards'), onBack: () => asked.push('back'), ...more });
  const all = await see('gamesSheet');
  for (const kind of ['Memoria', 'Atención', 'Cálculo', 'Rapidez', 'Olfato']) assert.ok(all.text.includes(kind), kind);
  assert.match(all.text, /4 mundos, 24 niveles/);
  await all.press('.main');
  const others = await see('gamesSheet');
  for (const row of others.sheet.querySelectorAll('.game-row').slice(1)) { const { sheet } = await see('gamesSheet'); await sheet.querySelectorAll('.game-row')[others.sheet.querySelectorAll('.game-row').indexOf(row)].click(); }
  assert.deepEqual(asked.splice(0), ['cards', { game: 'rocks' }, { game: 'till' }, { game: 'pairs' }, { game: 'boss' }]);

  const fresh = await see('cardsSheet');
  assert.match(fresh.text, /La Playa\nVoltea dos/);
  assert.match(fresh.text, /Los Gemelos\nSe abre con 3 niveles de La Playa\./);
  assert.equal(fresh.sheet.querySelectorAll('.level').length, 6, 'a closed world shows no doors');
  await fresh.press('.level.rest');
  assert.match(wordsOf(fresh.sheet).join('\n'), /El 2 se abre con el 1\./, 'and a closed level says why');
  assert.deepEqual(asked, []);
  await fresh.press('[data-focus]');
  assert.deepEqual(asked.splice(0), [{ game: 'cards', world: 'playa', level: 1 }]);

  api.player.cards = { playa: [3, 1, 2], gemelos: [1] };
  api.player.best.cards = 14;
  const later = await see('cardsSheet', { last: { game: 'cards', world: 'gemelos', level: 1 } });
  assert.match(later.text, /Récord: 14/);
  await later.press('[data-focus]');
  assert.deepEqual(asked.splice(0), [{ game: 'cards', world: 'gemelos', level: 2 }], 'it goes on where it was left');
  await (await see('cardsSheet')).press('.quiet');
  assert.deepEqual(asked, ['back']);
  assert.match((await see('gamesSheet')).text, /7 de 72 estrellas/);
});

test('the music, the effects and the answers have their switches also on the map', async () => {
  const told = [];
  const sound = { music: true, effects: true, tap() {} };
  const { sheet, press } = open('settingsSheet', { sound, answers: true, onSettings: (change) => told.push(change) });
  for (const one of sheet.querySelectorAll('.switch')) await one.click();
  assert.deepEqual([told, sound.music, sound.effects], [[{ music: false }, { effects: false }, { answers: false }], false, false]);
  await press('.is-music');
  assert.deepEqual([told.at(-1), sound.music], [{ music: true }, true]);
});

test('«Ajustes» leads to what the game is, who makes it and where its code is', async () => {
  let opened = 0;
  const count = () => { opened += 1; };
  await open('settingsSheet', { ...DEMO, onSettings() {}, onAbout: count }).press('.quiet');
  assert.equal(opened, 1);
  const about = open('aboutSheet', { version: '1.3.0 (4)', onSource: count, onPolicy: count });
  assert.match(about.text, /Versión 1\.3\.0 \(4\)[^]*Starling Germosen[^]*código abierto[^]*GitHub\nPrivacidad y contacto/);
  await about.press('.soft');
  await about.press('.quiet');
  assert.equal(opened, 3);
  assert.doesNotMatch(open('aboutSheet', {}).text, /GitHub|Privacidad|undefined/, 'a browser has neither');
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
