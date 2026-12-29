// Nothing on the screen is dead: whatever is touched answers beside the finger, never with the same «no» twice, and what was
// one tap away still is. In a browser, because only there something covers something else, moves or goes away by itself.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, before, describe, test } from 'node:test';
import { serve } from '../dev/serve.mjs';
import { hasBrowser, openBrowser } from './browser.mjs';

const SLOW = 60000;
/** What moves, what falls and what is told to a screen reader, written down as it happens: a slow computer would miss it. */
const SPY = `
  Object.assign(window, { moved: [], fell: [], said: [] });
  const { animate } = Element.prototype;
  Element.prototype.animate = function (...how) { moved.push(this); return animate.apply(this, how); };
  new MutationObserver((all) => all.forEach(({ target, addedNodes }) => {
    if (target.id === 'live' && target.textContent) said.push(target.textContent);
    addedNodes.forEach((el) => { if (el.classList?.contains('fallen')) fell.push(el.textContent.trim()); });
  })).observe(document, { childList: true, subtree: true });`;
const RUN = 'game.api.find(game.screen.run.runId)';

let browser;
let plain;
let trial;

/** A phone with the map open and the stations before one already done. @param more what else to write in the player `p` */
async function phone({ level = 1, more = '', home = plain.url, query = '', calm = false, large = false, width = 360, height = 740 } = {}) {
  const page = await browser.page({ width, height, scale: 1 });
  if (calm) await page.call('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'reduce' }] });
  await page.call('Page.addScriptToEvaluateOnNewDocument', { source: SPY });
  await page.goto(`${home}?test=7&mute&map${query}`);
  await page.until('document.querySelector(".node.now")', SLOW);
  if (large) await page.evaluate('document.documentElement.style.setProperty("--text", "200%")');
  await page.evaluate(`(async () => { const p = game.api.player; for (let n = 1; n < ${level}; n++) p.levels[n] = { stars: 1 }; ${more}; await game.openMap(); })()`);
  await page.until('document.querySelectorAll(".map").length === 1', SLOW);
  return page;
}

/** The words of something, once it is there. */
const read = (page, selector) => page.until(`document.querySelector(${JSON.stringify(selector)})?.textContent.replace(/\\s+/g, ' ').trim()`);
/** It has arrived where it was going. */
const still = (page, selector) => page.until(`document.querySelector(${JSON.stringify(selector)})?.getAnimations().every((it) => it.playState !== 'running')`, SLOW);
const last = (page) => page.evaluate('said.at(-1)');
const count = (page, selector) => page.evaluate(`document.querySelectorAll(${JSON.stringify(selector)}).length`);
const state = (page, what) => page.evaluate(`game.screen.state.${what}`);
/** What has moved since the last time, by its class. */
const moved = (page) => page.evaluate('moved.splice(0).map((el) => el.getAttribute("class") ?? el.tagName)');
const middle = (page, selector) => page.evaluate(`(() => { const r = document.querySelector(${JSON.stringify(selector)}).getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; })()`);

async function board(page, level) {
  await page.evaluate(`void game.ride({ kind: 'level', level: ${level} })`); // Chrome may lose the promise of a ride that starts
  await page.until('game.screen.run && document.querySelector(".siding .plate, .rock") && !game.screen.busy', SLOW);
}

/** The table is there and its cards have stopped coming. */
const dealt = (page) => page.until('game.screen.cards && !game.screen.locked && !document.getAnimations().some((it) => it.effect.target?.classList.contains("memo"))', SLOW);

/** A wagon that waits behind one of another topic: where to touch it and what leaves before it. */
const waiting = (page) => page.evaluate(`(() => {
  for (const [lane, wagons] of game.screen.state.lanes.entries()) for (const [at, wagon] of wagons.entries()) {
    if (!at || wagon.topic === wagons[0].topic) continue;
    const { left, top, width, height } = game.screen.cars.get(wagon.id).getBoundingClientRect();
    return { lane, turns: wagons.map((_, i) => i + 1).join(), first: wagons[0].question.text, x: left + width * .55, y: top + height * .7 };
  }
})()`);

const opened = (page) => page.until('game.screen.card?.open', SLOW);
async function answer(page, wrong = false) {
  await opened(page);
  const right = await page.evaluate(`(() => { const run = ${RUN}; const wagon = run.lastStop ?? run.yard.lanes[game.screen.lane][0]; return run.seats[wagon.id].order.indexOf(0); })()`);
  await page.tap(`.option[data-i="${wrong ? (right + 1) % 4 : right}"]`);
  await page.until('document.querySelector(".fact, .why .btn")', SLOW);
}
/** From what the answer tells back to the yard. */
async function goOn(page) {
  await page.until('(() => { const next = document.querySelector(".skip, .why .btn"); if (next && !document.querySelector(".card.sink")) next.click(); return !document.querySelector(".fact, .why") && !game.screen.busy; })()', SLOW);
}

// The pipeline always has a browser.
describe('nothing on the screen is dead', { skip: hasBrowser() || process.env.CI ? false : 'there is no Chrome here', concurrency: 3 }, () => {
  before(async () => {
    const line = '<meta name="demo" content="yes">';
    [browser, plain, trial] = await Promise.all([openBrowser(), serve(0), serve(0, (page) => page.replace('<title>', `${line}<title>`))]);
  });
  after(async () => {
    await browser?.close();
    for (const it of [plain, trial]) { it?.server.closeAllConnections(); it?.server.close(); }
  });

  test('a wagon that is behind comes forward, the front one says that it goes first, and the next tap takes it', async () => {
    const page = await phone({ level: 3 });
    await board(page, 3);
    const foot = await read(page, '.tip');
    const one = await waiting(page);
    await page.touch(one);
    assert.equal(await read(page, '.called .tag'), '¡Yo primero!');
    assert.equal(await page.evaluate('[...document.querySelectorAll(".called .turn")].map((el) => el.textContent).join()'), one.turns, 'each one shows its turn');
    assert.ok((await moved(page)).includes('car'), 'it rolls');
    assert.match(await last(page), /^Primero sale [^.]+\. Después, [^.]+\.$/);
    assert.equal(await read(page, '.tip'), foot, 'the foot goes on with what it was saying');
    assert.equal(await count(page, '.card'), 0);
    // The same wagon again, once it is back in its place: whoever insists wants that siding.
    await still(page, '.called .car[data-at="1"]');
    await page.touch(one);
    await opened(page);
    assert.deepEqual([await state(page, 'step'), await page.evaluate('game.screen.lane'), await page.evaluate('game.screen.question.text')], [0, one.lane, one.first]);
    await answer(page);
    await goOn(page);

    const two = await waiting(page);
    await page.touch(two);
    await page.until('document.querySelector(".called")');
    await page.until('!document.querySelector(".called, .turn")', 15000);
    await page.touch(two);
    await opened(page);
    assert.equal(await page.evaluate('game.screen.lane'), two.lane, 'also when it has stopped calling');
    await answer(page);
    await goOn(page);

    // It has been told twice in this ride. From now on a tap is a tap.
    const three = await waiting(page);
    await page.evaluate('window.tags = 0; new MutationObserver(() => { tags += document.querySelectorAll(".called").length; }).observe(document.querySelector(".sidings"), { subtree: true, attributes: true })');
    await page.touch(three);
    await opened(page);
    assert.deepEqual([await page.evaluate('game.screen.lane'), await page.evaluate('tags')], [three.lane, 0]);
    assert.deepEqual(page.errors, []);
  });

  test('the car of games calls until it is opened, and on the table every card answers', async () => {
    const page = await phone({ level: 2 });
    assert.equal(await count(page, '.games.news'), 1);
    await page.tap('.extra.games');
    await still(page, '.sheet');
    assert.equal(await count(page, '.games.news'), 0, 'once opened, the door stops calling');
    await page.tap('.game-row.main');
    await page.until('document.querySelectorAll(".sheet").length === 1 && document.querySelector(".level")');
    await still(page, '.sheet');
    await page.tap('.level.rest');
    assert.equal(await read(page, '.shelf .lit'), 'El 2 se abre con el 1.');
    await page.tap('.level[data-focus]');
    await dealt(page);
    const at = (test) => page.evaluate(`game.screen.cards.findIndex((c, i) => i && !c.isOut && (${test})(c, game.screen.cards[0])) + 1`);
    const score = () => page.evaluate('[game.screen.turns, game.screen.right, game.screen.wrong].join()');
    const [other, mate] = [await at('(c, first) => c.pair !== first.pair'), await at('(c, first) => c.pair === first.pair')];
    await page.tap('.memo:nth-child(1)');
    await moved(page);
    await page.tap('.memo:nth-child(1)');
    assert.ok((await moved(page)).some((name) => name.startsWith('memo')), 'the one that is open hops');
    await page.tap(`.memo:nth-child(${other})`);
    assert.deepEqual([await read(page, '.tip'), await score()], ['Primera vez que las ves: no cuenta como fallo.', '1,0,0']);
    // Nobody has to wait for them to turn back: the next tap takes them away. The same two again are a slip.
    await page.tap('.memo:nth-child(1)');
    await page.tap(`.memo:nth-child(${other})`);
    assert.deepEqual([await read(page, '.tip'), await score()], ['Un descuido: ya habías visto una de esas.', '2,0,1']);
    await page.until('!document.querySelector(".memo.open")', 15000);
    await page.tap('.memo:nth-child(1)');
    await page.tap(`.memo:nth-child(${mate})`);
    assert.deepEqual([await read(page, '.tip'), await score()], ['Quedan 2 parejas.', '3,1,1']);
    await moved(page);
    await page.tap(`.memo:nth-child(${mate})`);
    assert.ok((await moved(page)).some((name) => name.startsWith('memo')), 'the ones that stay hop too');
    for (let left = 2; left > 0; left--) {
      const [one, two] = await page.evaluate('(() => { const { cards } = game.screen; const one = cards.find((c) => !c.isOut); return [cards.indexOf(one) + 1, cards.findIndex((c) => c !== one && c.pair === one.pair) + 1]; })()');
      await page.tap(`.memo:nth-child(${one})`);
      await page.tap(`.memo:nth-child(${two})`);
    }
    await page.until('document.querySelector(".desk h1")', SLOW);
    assert.match(await read(page, '.desk h1'), /^¡La Playa.1, completo!$/);
    await page.tap('.desk .btn.sun');
    await page.until('game.screen.run?.level.stage === 2 && !game.screen.finished', SLOW);
    assert.deepEqual(page.errors, []);
  });

  test('El Despiste changes two cards of place only in sight, and each card is where it is seen', async () => {
    const page = await phone({ level: 2, more: 'p.cards = { playa: [1, 1, 1], gemelos: [1, 1, 1], naranjas: [1, 1, 1], traviesos: [1, 1, 1, 1, 1] }' });
    await page.evaluate("void game.ride({ kind: 'game', game: 'cards', world: 'traviesos', level: 6 })");
    await dealt(page);
    await page.evaluate('window.first = [...game.screen.cards]');
    const changed = () => page.evaluate('game.screen.cards.filter((c, i) => c !== first[i]).length');
    const placed = () => page.evaluate('game.screen.cards.every((c, i) => c.el === document.querySelector(".felt").children[i] && c.el.getAttribute("aria-label").startsWith(`Carta ${i + 1}:`))');
    const miss = async () => {
      const other = await page.evaluate('game.screen.cards.findIndex((c) => c.pair !== game.screen.cards[0].pair) + 1');
      await page.tap('.memo:nth-child(1)');
      await page.tap(`.memo:nth-child(${other})`);
    };
    await miss();
    await page.until('!document.querySelector(".memo.open")', 15000);
    assert.equal(await changed(), 0, 'not after every turn');
    await miss();
    await page.tap('.round');
    await page.until('document.querySelector(".pause")');
    await page.pause(2600);
    assert.equal(await changed(), 0, 'behind the pause nothing moves');
    await page.tap('.pause .btn.sun');
    await page.until('game.screen.cards.some((c, i) => c !== first[i])', 15000);
    assert.equal(await read(page, '.tip'), 'El Despiste cambió esas dos de lugar.');
    await page.until('!game.screen.locked', 15000);
    assert.deepEqual([await changed(), await placed()], [2, true]);
    assert.deepEqual(page.errors, []);
  });

  test('with reduced motion nothing rolls, and where there are no hints a tap takes the front wagon', async () => {
    const [calm, late] = await Promise.all([phone({ level: 3, calm: true }), phone({ level: 5 })]);
    await Promise.all([board(calm, 3), board(late, 5)]);
    await calm.touch(await waiting(calm));
    assert.equal(await read(calm, '.called .tag'), '¡Yo primero!');
    assert.ok(await count(calm, '.called .turn') > 1);
    assert.deepEqual(await moved(calm), []);
    const { lane, ...spot } = await waiting(late);
    await late.touch(spot);
    await opened(late);
    assert.equal(await late.evaluate('game.screen.lane'), lane);
    assert.equal(await count(late, '.called, .tag'), 0);
  });

  test('a star that the way costs falls with two words beside it, and one that a mistake costs falls alone', async () => {
    const page = await phone({ level: 3 });
    await board(page, 3);
    const lose = async (wrong) => {
      for (;;) {
        const { ahead, lane } = await page.evaluate(`(() => { const { lanes, good, ahead } = game.screen.state; const full = lanes.flatMap((wagons, i) => (wagons.length ? [i] : [])); return { ahead, lane: full.find((i) => !good?.includes(i)) ?? full[0] }; })()`);
        await page.tap(`.siding:nth-child(${lane + 1}) .plate b`);
        await answer(page, wrong);
        if (await state(page, 'ahead') < ahead) return;
        await goOn(page);
      }
    };
    const heard = async () => (await page.evaluate('said.splice(0).join("|")')).match(/Ahora vas para \d estrellas?\./)?.[0];
    await lose(false);
    assert.deepEqual(await page.evaluate('fell.splice(0)'), ['camino largo']);
    const ahead = await state(page, 'ahead');
    assert.equal(await heard(), `Ahora vas para ${ahead} ${ahead === 1 ? 'estrella' : 'estrellas'}.`);
    await goOn(page);
    assert.match(await read(page, '.tip'), /[Ff]alta/);
    assert.doesNotMatch(await read(page, '.tip'), /estrella/, 'the foot blames nobody');
    await lose(true);
    assert.deepEqual(await page.evaluate('fell.splice(0)'), ['']);
    assert.deepEqual(page.errors, []);
  });

  test('a tool that rests says why, and asked again shows what can be touched', async () => {
    const more = (tools) => `p.tools = ${tools}; p.given = ["whistle", "brake", "shunt"]`;
    const [page, small] = await Promise.all([phone({ level: 10, more: more('{ whistle: 2, brake: 0, shunt: 1 }') }), phone({ level: 10, more: more('{ whistle: 0, brake: 0, shunt: 0 }'), width: 320, height: 568 })]);
    // The reasons are longer than what the tools do. They push no answer out of a small screen.
    await board(small, 10);
    await small.tap('.siding:nth-child(1) .plate b');
    await opened(small);
    await still(small, '.card');
    assert.equal(await count(small, '.card .tool.rest'), 2);
    assert.ok(await small.evaluate('document.querySelector(".option:last-child").getBoundingClientRect().bottom <= document.querySelector(".card .tool").getBoundingClientRect().top'));
    await board(page, 10);
    await page.tap('.siding:nth-child(1) .plate b');
    await opened(page);
    const rests = (tool) => page.evaluate(`(() => { const el = document.querySelector('.tool-${tool}'); return [el.disabled, el.getAttribute('aria-disabled'), el.querySelector('small').textContent]; })()`);
    assert.deepEqual(await rests('brake'), [false, 'true', 'Se te acabaron: hay más antes de subir']);
    assert.equal((await rests('whistle'))[1], 'false');
    // Two taps in a row spend one joker: whoever wants another one sees first what this one has done.
    await page.evaluate('for (let n = 0; n < 2; n++) document.querySelector(".tool-whistle").click()');
    await page.pause(650);
    assert.deepEqual([await count(page, '.option.gone'), await page.evaluate('game.api.player.tools.whistle')], [1, 1]);
    assert.deepEqual([await rests('whistle'), await rests('brake')], [[false, 'false', 'Quita una opción mala'], [false, 'true', 'Esta pregunta ya tiene ayuda']]);
    await page.tap('.tool-whistle');
    await page.until('document.querySelectorAll(".option.gone").length === 2');
    assert.deepEqual(await rests('whistle'), [false, 'true', 'Ya solo quedan dos']);
    await moved(page);
    await page.tap('.tool-brake');
    await page.until('document.querySelector(".tool-brake small.lit")');
    assert.deepEqual([(await moved(page)).length, await last(page)], [1, 'Esta pregunta ya tiene ayuda'], 'only it shakes');
    await page.tap('.tool-brake');
    assert.deepEqual(await page.until('moved.length && moved.splice(0).map((el) => el.className)'), ['option', 'option'], 'the two answers that are left');

    await answer(page);
    await goOn(page);
    await page.tap('.tool-shunt');
    await page.tap('.siding:nth-child(1) .plate b');
    await page.until('!game.screen.state.toolsLeft && !game.screen.busy', SLOW);
    assert.deepEqual(await rests('shunt'), [false, 'true', 'Ya usaste tres en este viaje']);
    await page.tap('.tool-shunt');
    assert.equal(await page.until('(() => { const el = document.querySelector(".tool-shunt small.lit"); return el && getComputedStyle(el).display; })()'), 'block', 'it is only read when it is asked for');
    assert.equal(await last(page), 'Ya usaste tres en este viaje');
    assert.deepEqual(page.errors, []);
  });

  test('a closed station says who waits there and how far it is, inside the screen and never over the main button', async () => {
    const sign = '.post:not(.closing)';
    /** Touches a closed station in the middle of the screen. @returns the place that was touched */
    const ask = async (page, stop) => {
      await page.evaluate(`document.querySelectorAll('.node')[${stop - 1}].scrollIntoView({ block: 'center', behavior: 'instant' })`);
      await page.pause(150); // the map is still telling that it has moved
      const spot = await middle(page, `.node:nth-of-type(${stop}) .disc`);
      await page.touch(spot);
      await page.until(`document.querySelector('${sign} b')?.textContent === game.screen.nodes[${stop - 1}].querySelector('.sign').textContent`);
      await still(page, sign);
      return spot;
    };
    const gone = (page) => page.until('!document.querySelector(".post")', 15000);
    const home = 'Math.abs(document.querySelector(".node.now").getBoundingClientRect().top - innerHeight / 2) < innerHeight / 4';
    const looks = [{}, { width: 320, height: 568, large: true }];
    const [page] = await Promise.all(looks.map(async (look) => {
      const page = await phone({ level: 3, ...look });
      for (const [stop, words] of [[4, /^Derrumbe en la vía.+Te espera Don Soleno.*Es la próxima parada/], [5, /Se abre 2 estaciones más adelante/], [8, /^Estación brava.+Se abre 5 estaciones más adelante/], [13, /Vía libre.+Se abre 10 estaciones más adelante/]]) {
        await ask(page, stop);
        assert.match(await read(page, sign), words);
        const room = await page.evaluate(`(() => { const [sign, main, bar] = ['${sign}', '.dock .btn', '.bar'].map((it) => document.querySelector(it)); const x = sign.offsetLeft; return [x, innerWidth - x - sign.offsetWidth, main.getBoundingClientRect().top - sign.offsetTop - sign.offsetHeight, sign.offsetTop - bar.offsetTop - bar.offsetHeight]; })()`);
        assert.ok(room.every((px) => px >= 8), `room around the sign of ${stop} with ${JSON.stringify(look)}: ${room}`);
      }
      // Whoever insists gets to the station that is open.
      const spot = await ask(page, 9);
      assert.ok(!await page.evaluate(home));
      await page.pause(600); // the time to read it
      await page.touch(spot);
      await gone(page);
      await page.until(home);
      assert.deepEqual(page.errors, []);
      return page;
    }));
    // It goes away with a tap on anything else, when the map rolls and by itself.
    await ask(page, 5);
    await page.touch({ x: 4, y: 300 });
    await gone(page);
    await ask(page, 5);
    await page.evaluate('document.querySelector(".scroller").scrollBy({ top: 60, behavior: "instant" })');
    await gone(page);
    await ask(page, 6);
    await gone(page);
    await ask(page, 9);
    await moved(page);
    assert.equal(await read(page, `${sign} .btn`), 'Ir a El Cruce');
    await page.tap(`${sign} .btn`);
    await gone(page);
    await page.until(home);
    assert.ok((await moved(page)).includes('token'), 'its train hops');
    assert.equal(await count(page, '.sheet'), 0);
    assert.deepEqual(page.errors, []);
  });

  test('a paint is tried on before it is paid, and touching it buys nothing', async () => {
    await Promise.all([{}, { width: 320, height: 568, large: true }].map(async (look) => {
      const page = await phone({ level: 6, more: 'p.coins = 260; p.paints = ["uva", "fresa"]', ...look });
      await page.tap('.me');
      await still(page, '.sheet.train');
      const wears = () => page.evaluate('document.querySelector(".train-art").innerHTML');
      const place = () => page.evaluate('document.querySelector(".paint:nth-child(3)").offsetTop');
      const till = () => page.evaluate('[game.api.player.coins, game.api.player.paint, game.api.player.paints.length].join()');
      /** The list goes back to where the drawing is, and while it rolls a finger only stops it. */
      const tryOn = async (n) => { await page.tap(`.paint:nth-child(${n})`); await page.pause(100); await page.until('!document.querySelector(".sheet-roll").scrollTop'); await page.pause(800); };
      const [grape, spot] = [await wears(), await place()];
      await tryOn(3);
      assert.equal(await read(page, '.try-on .btn'), 'Pintarlo250');
      assert.notEqual(await wears(), grape, 'the drawing wears it');
      if (!look.large) assert.ok(Math.abs(await place() - spot) <= 1, 'nothing moves under the finger');
      assert.match(await last(page), /^Así queda de Menta\. Pintarlo cuesta 250 monedas\.$/);
      await moved(page);
      await tryOn(3);
      await page.until('moved.some((el) => el.matches(".try-on .btn"))');
      assert.equal(await till(), '260,uva,2', 'two taps on it buy nothing either');

      await tryOn(6);
      assert.equal(await page.until('document.querySelector(".try-on small") && document.querySelector(".try-on").innerText.replace(/\\s+/g, " ")'), 'Te faltan 640 monedas Una estación nueva te da 10 y cada estrella nueva, 5.');
      assert.equal(await count(page, '.try-on .btn'), 0);
      // What is already of the player is put on at once.
      await page.tap('.paint:nth-child(2)');
      await page.until('game.api.player.paint === "fresa"');
      assert.equal(await count(page, '.try-on > *'), 0);
      await tryOn(3);
      await page.tap('.try-on .btn');
      await page.until('game.api.player.paint === "menta"');
      assert.equal(await till(), '10,menta,3');
      const mint = await wears();
      await tryOn(6);
      await page.until('document.querySelector(".try-on small")');
      assert.notEqual(await wears(), mint);
      await page.tap('.sheet-foot .btn.sun');
      await page.until('!document.querySelector(".sheet")');
      assert.equal(await till(), '10,menta,3', 'whoever leaves keeps what is theirs');
      assert.deepEqual(page.errors, []);
    }));
  });

  test('the train takes on whoever touches it where it stands, and a finger that hurries skips nothing and buys nothing', async () => {
    const page = await phone({ level: 6, more: 'p.coins = 260' });
    await page.evaluate('game.openMap(2)');
    await page.until('document.querySelectorAll(".map").length === 1', SLOW);
    await page.evaluate('document.querySelector(".token").click()');
    assert.equal(await read(page, '.sheet h2'), await page.evaluate('game.screen.journey.levels[1].title'));
    await page.evaluate('document.querySelector(".sheet .close, .sheet .quiet").click()');
    await page.until('!document.querySelector(".sheet")');

    const signs = 'document.querySelectorAll(".post:not(.closing)").length';
    const closed = 'document.querySelector(".node:nth-of-type(9)")';
    assert.equal(await page.evaluate(`(() => { ${closed}.click(); ${closed}.click(); document.querySelector(".post").click(); return ${signs}; })()`), 1, 'nobody has read the sign yet');
    await page.pause(650);
    assert.equal(await page.evaluate(`(() => { ${closed}.click(); return [${signs}, game.screen.at].join(); })()`), '0,6', 'whoever insists goes to the open one, and the train too');

    await page.tap('.me');
    await still(page, '.sheet.train');
    const spent = `(() => { document.querySelector(".try-on .btn").click(); return new Promise((done) => { setTimeout(() => done(game.api.player.coins), 60); }); })()`;
    await page.evaluate('document.querySelector(".paint:nth-child(3)").scrollIntoView({ block: "start", behavior: "instant" })');
    assert.ok(await page.evaluate('document.querySelector(".sheet-roll").scrollTop > 8'));
    assert.equal(await page.evaluate(`(() => { document.querySelector(".paint:nth-child(3)").click(); return ${spent}; })()`), 260, 'the list is rolling under the finger');
    await page.pause(950);
    assert.equal(await page.evaluate(spent), 10);
    // These clicks have no finger, and without one the browser does not let the phone tremble.
    assert.deepEqual(page.errors.filter((text) => !/vibrate/.test(text)), []);
  });

  test('the goodbye of a long day closes nothing: its main button leads to the next station', async () => {
    const page = await phone({ level: 4, more: 'p.days = [game.api.day() - 1]; p.travelled = 1; game.api.today().rides = 4' });
    await board(page, 4);
    await page.evaluate('(async () => { const { result } = await game.api.finish(game.screen.run.runId, { right: 99, wrong: 0 }); game.screen.finish(result); })()');
    await page.until('document.querySelector(".cta .btn.sun")', SLOW);
    await still(page, '.desk');
    await page.tap('.cta .btn.sun');
    await page.until('document.querySelector(".sheet.closing-day")', SLOW);
    await still(page, '.sheet.closing-day');
    await page.tap('.sheet .btn.sun');
    assert.equal(await read(page, '.sheet.ticket h2'), 'Puerto Refrán');
    assert.deepEqual(page.errors.filter((text) => !/vibrate/.test(text)), []);
  });

  test('a tool that the coins do not reach says how many are missing, and asked again points to the ride', async () => {
    const page = await phone({ level: 10, more: 'p.coins = 55; p.tools = { whistle: 0, brake: 0, shunt: 0 }; p.given = ["whistle", "brake", "shunt"]' });
    await page.tap('.dock .btn');
    await still(page, '.sheet.ticket');
    const purse = () => page.evaluate('JSON.stringify([game.api.player.coins, game.api.player.tools])');
    const before = await purse();
    await page.tap('.kit:nth-child(2)');
    assert.equal(await page.until('document.querySelector(".kit:nth-child(2) small.lit")?.textContent'), 'Faltan25');
    assert.deepEqual([await count(page, '.kit:disabled'), await purse(), await last(page)], [0, before, 'Te faltan 25 monedas.']);
    await moved(page);
    await page.tap('.kit:nth-child(2)');
    await page.until('moved.some((el) => el.textContent === "¡Súbete!")');
    await page.tap('.kit:nth-child(3)');
    await page.until('game.api.player.coins === 5');
    assert.equal(await page.evaluate('game.api.player.tools.shunt'), 1, 'and the one that they reach is one tap away');
    assert.deepEqual(page.errors, []);
  });

  test('a rock that stays answers without costing anything more, and a tap on nothing shows what can be touched', async () => {
    const page = await phone({ level: 4 });
    await board(page, 4);
    const { bad, whole } = await page.evaluate('(() => { const { rocks } = game.screen.run.rounds[0]; return { bad: rocks.findIndex((it) => !it.hit && it.note) + 1 || rocks.findIndex((it) => !it.hit) + 1, whole: rocks.length - 1 }; })()');
    await still(page, '.rock:last-child');
    await page.tap(`.rock:nth-child(${bad})`);
    await page.until('document.querySelector(".rock.wrong")');
    for (const [who, many] of [['.rock.wrong', 1], ['.rock.wrong', whole], ['.rocks-ask .order-who', whole + 1]]) {
      await still(page, who);
      await moved(page);
      await page.touch(await middle(page, who));
      await page.until(`moved.length >= ${many}`);
      assert.deepEqual([await page.evaluate('moved.length'), await page.evaluate('game.screen.wrong')], [many, 1], who);
    }
    // The platform too.
    await page.evaluate('(async () => { const { result } = await game.api.finish(game.screen.run.runId, { right: 99, wrong: 0 }); game.screen.finish(result); })()');
    await page.until('document.querySelector(".cta .btn.sun")', SLOW);
    await still(page, '.desk');
    await moved(page);
    await page.touch(await middle(page, '.desk h1'));
    await page.until('moved.some((el) => el.matches(".cta .btn.sun"))');
    assert.deepEqual(page.errors, []);
  });

  test('wherever a finger lands, what can be done hops', async () => {
    const page = await phone({ level: 3 });
    /** Touches something that is only read. */
    const land = async (on, hops) => {
      await still(page, on);
      await moved(page);
      await page.touch(await middle(page, on));
      await page.until(`moved.some((el) => el.matches(${JSON.stringify(hops)}))`);
    };
    await land('.bar', '.dock .btn');
    await moved(page);
    await page.touch({ x: 300, y: 560 });
    assert.deepEqual(await page.until('moved.length > 1 && moved.map((el) => el.className)'), ['token', 'btn sun big'], 'the sea shows the way');
    await page.tap('.token');
    assert.equal(await read(page, '.sheet.ticket h2'), 'El Cruce', 'whoever touches the train wants to get on');
    await still(page, '.sheet');
    await land('.sheet h2', '.sheet .btn.sun');
    await page.tap('.sheet .btn.sun');
    await page.until('game.screen.run && document.querySelector(".siding .plate") && !game.screen.busy', SLOW);
    await land('.order', '.siding .car');
    await page.tap('.siding .plate b');
    await opened(page);
    await still(page, '.card');
    await land('.question', '.option');
    await answer(page);
    await land('.scene canvas', '.skip');
    await goOn(page);
    await page.tap('.siding .plate b');
    await answer(page, true);
    await still(page, '.why');
    await land('.why-right', '.why .btn');
    assert.deepEqual(page.errors, []);
  });

  test('only a page with the line of the demo, or an address that asks for it, has the diary, the next day and the pretended shop', async () => {
    const look = async (options, on) => {
      const page = await phone({ level: 2, ...options });
      await page.tap('.me');
      const words = await read(page, '.sheet.train');
      for (const door of ['Enviar mi prueba', 'Adelantar un día', 'Probar anuncios y compras']) assert.equal(words.includes(door), on, `${door} with ${JSON.stringify(options)}`);
      return page;
    };
    const [store, asked, app] = await Promise.all([look({}, false), look({ query: '&demo' }, true), look({ home: trial.url }, true)]);
    const press = (page, words) => page.evaluate(`[...document.querySelectorAll('.sheet .btn')].find((el) => el.textContent.startsWith('${words}')).click()`);
    const today = await asked.evaluate('game.api.day()');
    await press(asked, 'Adelantar un día');
    await asked.until(`game.api.day() === ${today + 1}`);
    await press(app, 'Probar anuncios');
    await app.until('document.querySelector(".purse.shop")', SLOW);
    assert.equal(await count(store, '.purse.shop'), 0);
    for (const page of [store, asked, app]) assert.deepEqual(page.errors, []);
  });

  test('what was switched off is still off when the game opens again, also what the first version had off', async () => {
    const page = await browser.page({ width: 360, height: 740, scale: 1 });
    await page.call('Page.addScriptToEvaluateOnNewDocument', { source: "if (!localStorage.getItem('braintrain.save')) localStorage.setItem('braintrain.settings', '{\"music\":false,\"effects\":true}')" });
    const open = async () => { await page.goto(`${plain.url}?map`); await page.until('document.querySelector(".node.now")', SLOW); };
    const seen = () => page.evaluate('[...document.querySelectorAll(".switch")].map((el) => el.getAttribute("aria-checked")).join()');
    const pause = async () => { await board(page, 1); await page.tap('.hud .round'); await page.until('document.querySelector(".switch")'); };
    await open();
    await pause();
    assert.equal(await seen(), 'false,true,true');
    for (const one of ['music', 'effects', 'answers']) await page.tap(`.switch.is-${one}`);
    await open();
    assert.deepEqual(await page.evaluate('game.api.settings()'), { music: true, effects: false, answers: false });
    await pause();
    assert.equal(await seen(), 'true,false,false');
    // From the map, without getting on a ride.
    await open();
    await page.tap('.cog');
    await still(page, '.sheet.settings');
    assert.equal(await seen(), 'true,false,false');
    await page.tap('.switch.is-music');
    await page.tap('.sheet .btn.sun');
    await page.until('!document.querySelector(".sheet")');
    await open();
    assert.deepEqual(await page.evaluate('game.api.settings()'), { music: false, effects: false, answers: false });
    assert.deepEqual(page.errors.filter((text) => !/vibrate/.test(text)), []);
  });

  test('the copy that a phone keeps in a file brings everything to another one, and nothing is erased without asking', async () => {
    const folder = mkdtempSync(join(tmpdir(), 'bt-copy-'));
    try {
      const open = async (level, coins) => {
        const page = await browser.page({ width: 360, height: 740, scale: 1 });
        await page.call('Page.addScriptToEvaluateOnNewDocument', { source: 'HTMLInputElement.prototype.click = function () { window.chooser = this; };' });
        await page.call('Browser.setDownloadBehavior', { behavior: 'allow', downloadPath: folder, browserContextId: page.browserContextId });
        await page.goto(`${plain.url}?mute&map`);
        await page.until('document.querySelector(".node.now")', SLOW);
        await page.evaluate(`(async () => { const p = game.api.player; p.coins = ${coins}; for (let n = 1; n < ${level}; n++) p.levels[n] = { stars: 2 }; await game.openMap(); })()`);
        // On a busy machine the browser gives up a touch that comes while the map is still arriving.
        await page.until('!document.querySelector(".come")', SLOW);
        await page.tap('.me');
        return page;
      };
      const says = (page) => read(page, '.sheet.train [role="status"]');
      const [old, fresh] = await Promise.all([open(5, 1340), open(2, 25)]);

      await old.tap('.copies .btn');
      await old.until('document.querySelector(".sheet.train [role=status]").textContent.startsWith("Copia guardada")', SLOW);
      const kept = () => readdirSync(folder).filter((name) => name.endsWith('.json'));
      for (let turn = 0; turn < 100 && !kept().length; turn += 1) await old.pause(50);
      assert.match(kept().join(), /^Chispas Mentales \d{4}-\d\d-\d\d\.json$/);
      const copy = join(folder, kept()[0]);
      assert.equal(readFileSync(copy, 'utf8'), await old.evaluate('game.api.copy()'));

      const bring = async (file) => {
        await fresh.evaluate('delete window.chooser');
        await fresh.tap('.copies .btn:nth-child(2)');
        await fresh.until('window.chooser', SLOW);
        const { result } = await fresh.call('Runtime.evaluate', { expression: 'window.chooser' });
        await fresh.call('DOM.setFileInputFiles', { files: [file], objectId: result.objectId });
      };
      const other = join(folder, 'shopping.txt');
      writeFileSync(other, 'milk, bread');
      await bring(other);
      await fresh.until('document.querySelector(".sheet.train [role=status]").textContent.includes("no es una copia")', SLOW);
      await bring(copy);
      assert.match(await read(fresh, '.sheet.ask-sheet'), /Tiene 4 estaciones, 8 estrellas y 1,340 monedas\. Borra lo que hay aquí: 1 estación, 2 estrellas y 25 monedas\./);
      await fresh.tap('.sheet.ask-sheet .quiet');
      await fresh.until('!document.querySelector(".sheet.ask-sheet")', SLOW);
      assert.equal(await fresh.evaluate('game.api.player.coins'), 25);
      assert.match(await says(fresh), /no es una copia/);
      await bring(copy);
      await fresh.tap('.sheet.ask-sheet .sun');
      await fresh.until('game.api.player.coins === 1340 && document.querySelector(".node.now") && !document.querySelector(".sheet")', SLOW);
      assert.deepEqual(await fresh.evaluate('game.api.sums()'), await old.evaluate('game.api.sums()'));
      for (const page of [old, fresh]) assert.deepEqual(page.errors, []);
    } finally {
      rmSync(folder, { recursive: true, force: true });
    }
  });
});

test('the page that goes to the stores is not the one of the tests', () => {
  assert.doesNotMatch(readFileSync(new URL('../index.html', import.meta.url), 'utf8'), /name=["']?demo/);
});
