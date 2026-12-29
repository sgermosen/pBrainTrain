// Plays the game like a person and saves what they see. The dev server must be running (node game/dev/serve.mjs).
//   node game/dev/tour.mjs <folder> <width>x<height> first | <level>[:lose|:miss|:last] | daily | rematch | night | dare | one | train | games | week | sheets | taps | tabs | broken …
// TEXT=200% multiplies every font like the accessibility setting of a phone; CALM=1 asks for reduced motion; SCALE=3 gives
// the pictures that the stores ask for; DEMO=1 opens the page of the tests.
import { openBrowser } from '../test/browser.mjs';

const [out, size = '390x844', ...specs] = process.argv.slice(2);
const [width, height] = size.split('x').map(Number);
const { TEXT, CALM, DEMO, SCALE = 1.5, PORT = 5180 } = process.env;
const scale = Number(SCALE);
const HOME = `http://localhost:${PORT}/?test=7&mute${DEMO ? '&demo' : ''}`;
const RUN = 'game.api.find(game.screen.run.runId)';
const browser = await openBrowser();

/** One page with the game open and what is needed to play it. */
async function player(spec) {
  const page = await browser.page({ width, height, scale });
  if (CALM) await page.call('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'reduce' }] });
  if (TEXT) await page.call('Page.addScriptToEvaluateOnNewDocument', { source: `addEventListener('DOMContentLoaded', () => document.documentElement.style.setProperty('--text', '${TEXT}'))` });
  const taken = new Set();
  const shot = async (name) => {
    if (taken.has(name)) return;
    taken.add(name);
    await page.shot(`${out}/${width}${TEXT ? '-big' : ''}${CALM ? '-calm' : ''}-${spec.replace(/\W/g, '-')}-${name}.png`);
  };
  return { page, shot, has: (selector) => page.evaluate(`!!document.querySelector(${JSON.stringify(selector)})`) };
}

const arrived = 'document.querySelector(".desk h1")';

/** Yards and rides with one siding. @param miss steps to answer wrong @param double the step that counts as two */
async function playYard({ page, shot, has }, miss, double) {
  for (let step = 0; step < 40; step++) {
    await page.until(`${arrived} || document.querySelector(".swatch") || (game.screen.card && game.screen.card.open) || (!game.screen.busy && game.screen.mountedOnce !== ${step})`, 60000);
    if (await has('.desk h1')) return;
    if (await has('.swatch')) {
      await page.pause(400);
      await shot('4-inspector');
      const good = await page.evaluate(`${RUN}.visit.options.indexOf(${RUN}.visit.right)`);
      await page.tap(`.swatch:nth-child(${good + 1})`);
      await page.pause(500);
      await shot('4-inspector-right');
      await page.until('!document.querySelector(".swatch")');
      step -= 1;
      continue;
    }
    if (!await page.evaluate('Boolean(game.screen.card && game.screen.card.open)')) {
      await page.pause(step ? 350 : 700);
      await shot(`2-yard-${step}`);
      // What a rival brings back, then what the order asks for, then the first siding.
      const lane = await page.evaluate(`(() => { const { lanes, order } = game.screen.state; const open = (kind) => order.some((s) => !s.full && s.kind === kind); const rank = ([w]) => !w ? 9 : w.free || w.again ? 0 : w.chest && open('chest') ? 1 : open(w.topic) ? 2 : 3; return lanes.map((l, i) => [rank(l), i]).sort((a, b) => a[0] - b[0] || a[1] - b[1])[0][1]; })()`);
      await page.tap(`.siding:nth-child(${lane + 1}) .plate b`);
      await page.until('game.screen.card && game.screen.card.open');
    }
    const last = await page.evaluate('Boolean(game.screen.state.lastStop)');
    await page.pause(200);
    await shot(last ? '6-last-stop' : `3-card-${Math.min(step, 3)}`);
    if (step === double) { await page.tap('.tool-double'); await page.pause(200); await shot('3-double'); }
    const right = await page.evaluate(`(() => { const run = ${RUN}; const wagon = run.lastStop ?? run.yard.lanes[game.screen.lane][0]; return run.seats[wagon.id].order.indexOf(0); })()`);
    const wrong = miss(step, last);
    await page.tap(`.option[data-i="${wrong ? (right + 1) % 4 : right}"]`);
    await page.until('document.querySelector(".fact, .why .btn")', 20000);
    await page.pause(wrong ? 500 : 420);
    const gold = await page.evaluate('Boolean(game.screen.state.train.at(-1)?.gold)');
    await shot(wrong ? '5-wrong' : gold ? '5-gold' : '5-right');
    if (gold) { await page.pause(900); await shot('5-gold-2'); }
    await page.pause(100);
    await page.tap(wrong ? '.why .btn' : '.skip');
    await page.until(`${arrived} || !document.querySelector(".fact, .why")`, 20000);
  }
}

async function playRush({ page, shot }, miss) {
  await page.until('game.screen.options && !game.screen.locked', 30000);
  await page.evaluate('game.screen.rules = { ...game.screen.rules, right: 1100, wrong: 1700 }');
  for (let step = 0; step < 40; step++) {
    await page.until(`${arrived} || game.screen.over || (!game.screen.locked && game.screen.step === ${step})`, 20000);
    if (await page.evaluate('Boolean(game.screen.over)')) break;
    await shot(`2-rush-${step < 13 ? Math.min(step, 1) : 13}`);
    const right = await page.evaluate(`game.screen.run.rounds[${step}].right`);
    const wrong = miss(step);
    try { await page.tap(`.rush-option:nth-child(${(wrong ? right + 1 : right) % await page.evaluate('game.screen.options.length') + 1})`); } catch (error) {
      if (await page.evaluate(`Boolean(game.screen.over || ${arrived})`)) break; // the time ran out under the finger
      throw error;
    }
    await page.pause(250);
    await shot(wrong ? '3-wrong' : '3-right');
  }
}

async function playCards({ page, shot }, miss) {
  await page.until('!game.screen.locked', 30000);
  await shot('2-table');
  for (let turn = 0; turn < 60; turn++) {
    await page.until(`${arrived} || game.screen.over || !game.screen.locked`, 20000);
    if (await page.evaluate(`Boolean(game.screen.over || ${arrived})`)) break;
    const wrong = miss(turn);
    // Two that are still there: the first one with its partner, or with any other.
    const [a, b] = await page.evaluate(`(() => { const { cards } = game.screen; const left = cards.filter((c) => !c.isOut); const two = [left[0], left.find((c) => c !== left[0] && (c.pair === left[0].pair) !== ${wrong}) ?? left[1]]; return two.map((c) => cards.indexOf(c) + 1); })()`);
    for (const at of [a, b]) { await page.tap(`.memo:nth-child(${at})`); await page.pause(160); }
    await shot(wrong ? '3-wrong' : '3-pair');
    if (wrong) await page.pause(1300);
  }
}

async function playRocks({ page, shot }, miss) {
  const waves = await page.evaluate('game.screen.run.rounds.length');
  for (let wave = 0; wave < waves; wave++) {
    await page.until(`${arrived} || (game.screen.wave === ${wave} && !game.screen.locked && document.querySelector(".rock"))`, 30000);
    await page.pause(900);
    await shot(`2-rocks-${wave}`);
    const rocks = await page.evaluate(`game.screen.run.rounds[${wave}].rocks.map((r) => r.hit)`);
    const order = rocks.map((hit, i) => [hit, i]).filter(([hit]) => hit);
    if (miss(wave)) order.unshift([false, rocks.indexOf(false)]);
    for (const [n, [hit, i]] of order.entries()) {
      await page.tap(`.rock:nth-child(${i + 1})`);
      await page.pause(120);
      await shot(hit ? '3-crack' : '3-wrong');
      if (n === 2) await shot('3-half');
    }
  }
}

async function playBoss({ page, shot }, miss) {
  await page.until('document.querySelector(".boss-foot .btn")', 30000);
  await page.pause(500);
  await shot('1-hello');
  await page.tap('.boss-foot .btn');
  for (let step = 0; step < 12; step++) {
    await page.until(`${arrived} || (!game.screen.locked && game.screen.state.step === ${step} && document.querySelector(".verdict, .boss-answers .option"))`, 30000);
    if (await page.evaluate(`Boolean(${arrived})`)) return;
    await page.pause(350);
    const big = await page.evaluate('game.screen.state.big');
    await shot(big ? '2-four' : '2-claim');
    const answer = await page.evaluate(`(() => { const { said } = ${RUN}; return said.length > 1 ? said.findIndex((c) => c.lie) : said[0].lie ? 0 : 1; })()`);
    const wrong = miss(step);
    await page.tap(`.boss-answers > :nth-child(${(wrong ? (answer + 1) % (big ? 4 : 2) : answer) + 1})`);
    await page.until('document.querySelector(".boss-foot .btn")', 20000);
    await page.pause(350);
    await shot(wrong ? '3-fooled' : big ? '3-four-right' : '3-caught');
    await page.tap('.boss-foot .btn');
  }
}

async function play(me, { miss = () => false, double = null } = {}) {
  const { page, shot } = me;
  await page.until('game.screen.run && document.querySelector(".play")', 45000);
  const type = await page.evaluate('game.screen.run.type');
  await { yard: playYard, line: playYard, pairs: playRush, till: playRush, rocks: playRocks, cards: playCards, boss: playBoss }[type](me, miss, double);
  await page.until(arrived, 60000);
  await page.pause(400);
  await shot('7-arrival-0');
  await page.pause(2600);
  await shot('7-arrival');
  if (await page.evaluate('(() => { const r = document.querySelector(".desk-roll"); if (r.scrollHeight <= r.clientHeight + 8) return false; r.scrollTop = r.scrollHeight; return true; })()')) { await page.pause(200); await shot('7-arrival-end'); }
}

const reach = (page, level, more = '') => page.evaluate(`(async () => { const p = game.api.player; for (let n = 1; n < ${level}; n++) p.levels[n] = { stars: 1 + (n % 3) }; ${more}; await game.openMap(); })()`);
/** Facts that rivals took some days ago. */
const debts = (n) => `const day = game.api.day(); game.api.bank.filter((q, i) => i % 41 === 0).slice(0, ${n}).forEach((q, i) => { p.facts[q.key] = { known: false, day: day - 3, rival: ['laguna', 'prisa', 'despiste', 'embuste', 'olvido'][i % 5], wins: i % 2, need: i % 5 === 3 ? 3 : 2, missDay: day - 3 - i, dueDay: day - 1, steelDay: null }; })`;

/** What the screen answers to a tap that is not the best one, or that cannot do what it asks. */
async function playTaps({ page, shot }) {
  const ready = async (level) => {
    await page.evaluate(`void game.ride({ kind: 'level', level: ${level} })`);
    await page.until('game.screen.run && document.querySelector(".siding .plate, .rock") && !game.screen.busy', 45000);
    await page.pause(900);
  };
  await reach(page, 10, "p.coins = 260; p.paints = ['uva', 'fresa']; p.tools = { whistle: 0, brake: 2, shunt: 1 }; p.given = ['whistle', 'brake', 'shunt']");
  await page.until('document.querySelectorAll(".map").length === 1');
  await page.evaluate("document.querySelector('.node:nth-of-type(12)').scrollIntoView({ block: 'center', behavior: 'instant' })");
  await page.pause(150);
  await page.tap('.node:nth-of-type(12)');
  await page.pause(600);
  await shot('1-closed-station');
  await page.tap('.me');
  await page.pause(700);
  await page.tap('.paint:nth-child(3)');
  await page.pause(500);
  await shot('2-paint');
  await page.tap('.paint:nth-child(6)');
  await page.pause(500);
  await shot('2-paint-far');
  await page.tap('.sheet .btn.sun');
  await page.until('!document.querySelector(".sheet")');
  await page.evaluate('game.api.player.coins = 35');
  await page.evaluate('game.openMap()');
  await page.until('document.querySelectorAll(".map").length === 1');
  await page.tap('.dock .btn');
  await page.pause(700);
  await page.tap('.kit');
  await page.pause(200);
  await shot('3-kit');
  await ready(10);
  await page.tap('.siding .plate b');
  await page.until('game.screen.card?.open');
  await page.tap('.tool-brake');
  await page.until('game.screen.question.brake');
  await page.tap('.tool-whistle');
  await page.pause(120);
  await shot('4-tool');
  await page.evaluate('Object.assign(game.api.player, { given: [], tools: { whistle: 0, brake: 0, shunt: 0 } })'); // the first time there
  await ready(3);
  await page.touch(await page.evaluate('(() => { const { lanes } = game.screen.state; const lane = lanes.find(([front, next]) => next && next.topic !== front.topic); const r = game.screen.cars.get(lane[1].id).getBoundingClientRect(); return { x: r.left + r.width * .55, y: r.top + r.height * .7 }; })()'));
  await page.pause(500);
  await shot('5-behind');
  for (;;) {
    const state = await page.evaluate('(() => { const { lanes, good, ahead } = game.screen.state; const full = lanes.flatMap((wagons, i) => (wagons.length ? [i] : [])); return { ahead, lane: full.find((i) => !good?.includes(i)) ?? full[0] }; })()');
    await page.tap(`.siding:nth-child(${state.lane + 1}) .plate b`);
    await page.until('game.screen.card?.open');
    await page.pause(200);
    const right = await page.evaluate(`(() => { const run = ${RUN}; return run.seats[run.yard.lanes[game.screen.lane][0].id].order.indexOf(0); })()`);
    await page.tap(`.option[data-i="${right}"]`);
    await page.until('document.querySelector(".fact, .fallen")', 20000);
    if (await page.evaluate('game.screen.state.ahead') < state.ahead) break;
    await page.pause(520);
    await page.tap('.skip');
    await page.until('!document.querySelector(".fact") && !game.screen.busy', 20000);
  }
  await page.pause(1200);
  await shot('6-star');
  await ready(4);
  const stays = await page.evaluate('game.screen.run.rounds[0].rocks.findIndex((it) => !it.hit) + 1');
  await page.tap(`.rock:nth-child(${stays})`);
  await page.pause(900);
  await page.touch(await page.evaluate(`(() => { const r = document.querySelector('.rock:nth-child(${stays})').getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; })()`));
  await page.pause(120);
  await shot('7-rock');
}

async function tour(spec) {
  const me = await player(spec);
  const { page, shot } = me;
  const [name, mode] = spec.split(':');
  const miss = { lose: () => true, miss: (step, last) => step === 1 && !last, last: (step) => step === 0 }[mode];
  try {
    if (name === 'first') {
      await page.goto(HOME);
      await page.until('document.querySelector(".title .btn")');
      await page.pause(1600);
      await shot('0-title');
      await page.tap('.title .btn');
      await play(me, { miss });
      await page.tap('.cta .btn.sun');
      await page.pause(3800);
      await shot('8-map-after');
      return;
    }
    if (name === 'night') {
      // The last ride of a long day, the goodbye, the sleeping map and the next morning, which opens with the promise.
      await page.goto(`${HOME}&map`);
      await page.until('document.querySelector(".node.now")');
      await reach(page, 7, "const day = game.api.day(); p.days = [day - 1]; p.travelled = 1; p.today = { ...game.api.today(), rides: 4, learned: 12 }");
      await page.evaluate('(async () => { const run = await game.api.start({ kind: "level", level: 6 }); await game.api.abandon(run.runId); game.ride({ kind: "level", level: 6 }); })()');
      await play(me);
      await page.tap('.cta .btn.sun');
      await page.until('document.querySelector(".closing-day")');
      await page.pause(700);
      await shot('8-closing');
      await page.tap('.sheet .btn.quiet');
      await page.pause(1600);
      await shot('8-night');
      await page.evaluate('(async () => { game.api.skipDays(); await game.openMap(); })()');
      await page.pause(1200);
      await shot('9-morning');
      await page.tap('.dock .btn');
      await play(me, { miss: miss ?? (() => false) });
      await page.tap('.cta .btn.sun');
      await page.until('document.querySelector(".sheet.ticket")');
      await page.pause(700);
      await shot('9-next-ticket');
      return;
    }
    if (name === 'dare' || name === 'one') {
      // The link is made by another player with the same bank, as it would arrive in a chat.
      await page.goto(`${HOME}&map`);
      await page.until('document.querySelector(".node.now")');
      const tail = await page.evaluate(`(async () => { const { packLine, packOne } = await import('/js/engine/dare.js'); return ${name === 'one'} ? packOne('mundo-cholula-cerro') : packLine({ day: game.api.day(), marks: [true, false, true, true, true], doubleAt: 3 }, game.api.dailyKeys()); })()`);
      await page.goto('about:blank');
      await page.goto(`${HOME}#${tail}`);
      await page.until('document.querySelector(".sheet")');
      await page.pause(700);
      await shot('1-link');
      await page.tap('.sheet .btn.sun');
      await play(me, { miss: miss ?? (() => false), double: name === 'dare' ? 1 : null });
      return;
    }
    if (name === 'tabs') {
      // The same player in two tabs: the older one gives way, and takes the progress of the other when it is asked back.
      const own = `http://localhost:${PORT}/?mute&map`;
      await page.goto(own);
      await page.until('document.querySelector(".node.now")');
      const other = await browser.page({ width, height, scale, beside: page });
      await other.goto(own);
      await other.until('document.querySelector(".node.now")');
      await page.until('document.querySelector(".title .btn")');
      await page.pause(900);
      await shot('1-elsewhere');
      await other.evaluate('(async () => { const p = game.api.player; p.levels[1] = { stars: 3 }; p.coins = 125; await game.api.journey(); })()');
      await page.tap('.title .btn');
      await page.until('document.querySelector(".node.now")');
      await page.pause(900);
      await shot('2-back');
      const coins = await page.evaluate('game.api.player.coins');
      if (coins !== 125) throw new Error(`The progress of the other tab was lost: ${coins} coins`);
      await other.until('document.querySelector(".title .btn")');
      if (other.errors.length) throw new Error(other.errors.join(' | '));
      return;
    }
    if (name === 'broken') {
      // Something breaks in the middle of a ride: the page starts again and the ride goes on. The second time, the ride is let go.
      const breakIt = async (title, picture) => {
        await page.evaluate(`(async () => { const { run } = game.screen; const { yard } = game.api.find(run.runId); await game.api.answer(run.runId, { step: yard.step, lane: 0, option: 0, elapsedMs: 9000 }); game.screen.drawFoot = () => { throw new TypeError('broken on purpose'); }; setTimeout(() => { Promise.resolve().then(() => game.screen.draw()); }, 50); })()`); // later, or the page would be gone before it answers
        await page.until(`document.querySelector('.sheet')?.textContent.includes(${JSON.stringify(title)})`, 45000);
        await page.pause(600);
        await shot(picture);
      };
      await page.goto(`http://localhost:${PORT}/?mute&map`);
      await page.until('document.querySelector(".node.now")');
      await page.evaluate("(async () => { const p = game.api.player; p.levels[1] = p.levels[2] = { stars: 3 }; await game.openMap(); game.ride({ kind: 'level', level: 3 }); })()");
      const riding = 'window.game?.screen?.run && document.querySelector(".siding .plate")';
      await page.until(riding, 45000);
      await breakIt('Algo se trabó en la vía', '1-once');
      await page.tap('.sheet .btn.sun');
      await page.until(riding, 45000);
      await page.pause(900);
      await shot('2-goes-on');
      await breakIt('Ese viaje se perdió', '3-twice');
      await page.tap('.sheet .btn');
      const left = await page.evaluate('(async () => JSON.stringify([(await game.api.journey()).active, game.api.player.levels[2].stars]))()');
      if (left !== '[null,3]') throw new Error(`After breaking twice: ${left}`);
      page.errors.splice(0, page.errors.length, ...page.errors.filter((text) => !text.includes('broken on purpose')));
      return;
    }
    await page.goto(`${HOME}&map`);
    await page.until('document.querySelector(".node.now")');
    if (['daily', 'rematch', 'week'].includes(name)) {
      // The rematch is offered after the first ride of the day.
      await reach(page, 6, name === 'daily' ? '' : `${debts(name === 'week' ? 3 : 7)}; p.days = [day - 3, day - 1, day]; p.travelled = 3; game.api.today().rides = 1`);
      await page.pause(900);
      await shot('1-map');
      await page.tap({ daily: '.extra.daily', rematch: '.dock .btn', week: '.today' }[name]);
      await page.until('document.querySelector(".sheet")');
      await page.pause(500);
      await shot('2-sheet');
      if (name === 'week') return;
      await page.tap('.sheet .btn.sun');
      await play(me, { miss: miss ?? ((step) => step === 2), double: name === 'daily' ? 1 : null });
      await page.tap('.cta .btn');
      await page.pause(1200);
      await shot('8-map-after');
    } else if (name === 'taps') {
      await playTaps(me);
    } else if (name === 'sheets') {
      await reach(page, 6, `p.coins = 90; p.teaser = { key: 'mundo-cholula-cerro', day: game.api.day() }; ${debts(9)}; p.days = [day - 3, day - 1, day]; p.travelled = 3; Object.assign(game.api.today(), { rides: 5, learned: 14, recovered: 2 })`);
      const open = {
        pause: `s.pauseSheet(root, { sound: { music: true, effects: false, tap() {} }, keeps: true, onRestart() {}, onExit() {}, onSettings() {} })`,
        settings: `s.settingsSheet(root, { sound: { music: true, effects: false, tap() {} }, answers: true, onSettings() {} })`,
        closing: `s.closingSheet(root, { profile: j.profile, teaser: j.teaser, onDone() {}, onStay() {} })`,
        broken: `s.confirmSheet(root, { title: 'Ese viaje se perdió', text: 'Algo se trabó en la vía. Inténtalo otra vez.', yes: 'Entendido' })`,
        halfway: `s.confirmSheet(root, { title: 'Tu viaje te espera', text: 'Tu tren sigue en el Expreso del día.', face: 'happy', yes: 'Seguir el viaje', no: 'Ahora no' })`,
        back: `s.confirmSheet(root, { title: '¡Volviste!', text: 'Tu tren está como lo dejaste. Y aquí sigue la pregunta que te prometí.', face: 'joy', yes: 'Ver la pregunta', no: 'Ahora no' })`,
        tools: `s.ticketSheet(root, { ...j, level: { ...j.levels[7], news: { tool: 'brake', gift: 2 } }, onRide() {}, onBuy: async () => null })`,
      };
      for (const [key, code] of Object.entries(open)) {
        await page.evaluate(`(async () => { const s = await import('/js/ui/sheets.js'); const root = document.getElementById('app'); const j = await game.api.journey(); ${code}; })()`);
        await page.pause(600);
        await shot(key);
        await page.evaluate("document.querySelector('.sheet:not(.closing)').dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))");
        await page.until("!document.querySelector('.sheet')");
      }
    } else if (name === 'games') {
      // Somebody who is halfway through the first world of the cards.
      await reach(page, 6, 'const { worlds: [world] } = await game.api.games(); p.cards[world.key] = [3, 2, 3, 1]');
      await page.pause(900);
      await page.tap('.extra.games');
      await page.until('document.querySelector(".game-row.main")');
      await page.pause(500);
      await shot('1-games');
      await page.tap('.game-row.main');
      await page.until('document.querySelector(".levels")');
      await page.pause(500);
      await shot('1-worlds');
      await page.tap('.level[data-focus="true"], .level[data-focus=""]');
      await play(me, { miss: miss ?? ((turn) => turn === 2) });
    } else if (name === 'train') {
      await reach(page, 6, `p.coins = 460; p.gold = 4; ${debts(6)}; game.api.bank.filter((q, i) => i % 53 === 7).slice(0, 5).forEach((q, i) => { p.facts[q.key] = { known: true, day: day - i, rival: null, wins: 2, need: 2, missDay: day - 12, dueDay: null, steelDay: day - i }; })`);
      await page.pause(900);
      await page.tap('.me');
      await page.until('document.querySelector(".sheet.train")');
      await page.pause(500);
      await shot('1-train');
      await page.evaluate('document.querySelector(".sheet-roll").scrollTop = 9999');
      await page.pause(200);
      await shot('2-train-end');
    } else {
      if (name !== '1') await reach(page, Number(name));
      await page.pause(900);
      await shot('1-map');
      await page.tap('.dock .btn');
      await page.until('document.querySelector(".sheet.ticket")');
      await page.pause(500);
      await shot('1-ticket');
      if (mode === 'hard') await page.evaluate(`game.api.player.levels[${name}] = { stars: 0, tries: 2 }`);
      await page.tap('.sheet .btn.sun');
      // Four of coal for four wagons and one miss: it ends one wagon short, which is what the last stop needs.
      if (mode === 'last') { await page.until('game.screen.run && document.querySelector(".sidings")', 45000); await page.evaluate(`(() => { ${RUN}.yard.coal = 4; game.screen.state.coal = 4; game.screen.draw(); })()`); }
      await play(me, { miss });
      if (mode !== 'lose') { await page.tap('.cta .btn.sun'); await page.pause(3800); await shot('8-map-after'); }
    }
  } catch (error) {
    await page.shot(`${out}/${width}-${spec.replace(/\W/g, '-')}-FAILED.png`).catch(() => {});
    throw error;
  } finally {
    const scrolled = await page.evaluate('[...(window.scrolledTo ?? [])].join(" ")').catch(() => '');
    console.log(spec, 'page errors:', page.errors.length ? page.errors : 'none', scrolled ? `| out of sight: ${scrolled}` : '');
    await page.close();
  }
}

await Promise.all((specs.length ? specs : ['first']).map(async (spec) => {
  try { await tour(spec); console.log(spec, 'ok'); } catch (error) { console.log(spec, 'FAILED', error.message); process.exitCode = 1; }
}));
await browser.close();
