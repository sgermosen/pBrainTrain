import { NAME } from './art/logo.js';
import { Sound } from './audio/sound.js';
import { Booth } from './booth.js';
import { Game } from './engine/game.js';
import { Host } from './host.js';
import { giveBack, PretendShell } from './pretend.js';
import { showArrival } from './ui/arrival.js';
import { ageSheet, boothSheet, fundingSheet, waitSheet, yours } from './ui/booth-sheets.js';
import { BossScreen } from './ui/boss-screen.js';
import { CardsScreen } from './ui/cards-screen.js';
import { diaryText } from './ui/diary.js';
import { covered, lively, number, uncover, uncovered, wait } from './ui/dom.js';
import { cardsSheet, gamesSheet } from './ui/games-sheets.js';
import { MapScreen } from './ui/map-screen.js';
import { RocksScreen } from './ui/rocks-screen.js';
import { RushScreen } from './ui/rush-screen.js';
import { aboutSheet, closingSheet, confirmSheet, copySheet, dailySheet, dareSheet, pauseSheet, rematchSheet, settingsSheet, ticketSheet, trainSheet, weekSheet } from './ui/sheets.js';
import { squash } from './ui/squash.js';
import { TitleScreen } from './ui/title-screen.js';
import { YardScreen } from './ui/yard-screen.js';

/** Where the first version kept the switches of the sound, apart from the progress. */
const SETTINGS = 'braintrain.settings';
const PRETEND = 'braintrain.pretend';
const BROKEN = 'braintrain.broken';
const SCREENS = { yard: YardScreen, line: YardScreen, pairs: RushScreen, till: RushScreen, rocks: RocksScreen, cards: CardsScreen, boss: BossScreen };

const query = new URLSearchParams(location.search);
const root = document.getElementById('app');
const stage = document.getElementById('stage');
const meta = (name) => document.querySelector(`meta[name="${name}"]`)?.content || null;
/** The game is being tried out. The page that goes to the stores has no such line. */
const demo = Boolean(meta('demo')) || query.has('demo');

function settings() {
  if (!api.player.settings) {
    let old = null;
    try { old = JSON.parse(localStorage.getItem(SETTINGS)); } catch { /* private mode */ }
    api.set({ music: old?.music ?? true, effects: old?.effects ?? true });
  }
  return query.has('mute') ? { music: false, effects: false } : api.settings();
}
/** Whoever turns the music off may close the app right after. */
function keep(changes) {
  api.set({ music: sound.music, effects: sound.effects, ...changes });
  host.flush();
}
/** Whoever is trying the game out can also try what the app will sell. Nothing is charged there. */
function pretends() {
  if (!demo) return false;
  try { return query.has('money') || localStorage.getItem(PRETEND) === 'on'; } catch { return false; }
}

const host = await new Host().connect();
const { haptics } = host;
const api = new Game(query.has('test') ? { seed: Number(query.get('test')) || 7 } : { store: host.store });
const sound = new Sound(settings());
/** Nobody is looking: neither the music nor the clocks go on. */
const away = () => document.hidden || host.asleep;
const booth = new Booth(pretends() ? new PretendShell(root, { ads: query.get('money') !== 'shop' }) : host, api, {
  askAge: () => new Promise((done) => {
    let profile = null;
    ageSheet(root, { onAge: async (date) => { ({ profile } = await api.tellAge(date)); }, onClose: () => done(profile) });
  }),
  onChange: () => refreshMap(),
  onWait: (type, onLeave) => waitSheet(root, { type, onLeave, away }),
  onGrant: async ({ news }) => {
    if (news) { sound.gold(); haptics.success(); }
    await refreshMap();
    tellNews();
  },
  onLate: async ({ run, coins }) => {
    await refreshMap();
    late.push({ run, coins });
    tellNews();
  },
});
const deps = { api, sound, haptics, away, booth, link: meta('share-link'), framed: window.self !== window.top, share: (text) => host.share(text) };

/** The back button of the phone: it closes what is on top, and only leaves the game from the map. */
host.onBack = () => {
  if (root.querySelector('.sheet:not(.closing)')) document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
  else if (screen instanceof MapScreen && screen.post) screen.unpost();
  else if (screen instanceof MapScreen || screen instanceof TitleScreen) host.send('exit');
  else if (screen?.finished) guard(() => goBack(screen.result))();
  else screen?.pause();
};
/** The map must not show yesterday, neither to whoever comes back nor to whoever leaves it open over midnight. */
async function wake() {
  if (document.hidden || !(screen instanceof MapScreen) || api.day() === screen.journey.daily.day) return;
  screen.refresh(await api.journey());
}
setInterval(wake, 30000);

host.onElsewhere = () => {
  uncover();
  sound.music = sound.effects = false;
  const title = new TitleScreen({ lead: 'Tu tren sigue en otra pestaña.', play: 'Seguir aquí', onPlay: () => location.reload() });
  show(title);
  title.mount();
};
host.onSleep = (on) => { sound.sleep(away()); if (!on) wake(); };
host.onLink = (hash) => { location.hash = hash; };
document.addEventListener('visibilitychange', () => { if (document.hidden) host.flush(); });
document.addEventListener('pointerdown', () => sound.unlock(), { capture: true });
document.addEventListener('keydown', () => sound.unlock(), { capture: true });
document.addEventListener('visibilitychange', () => { sound.sleep(away()); wake(); });
squash(document);
lively(document);

let screen = null;

/** The next screen covers the old one before it goes away, so there is never an empty frame. */
function show(next) {
  const old = screen;
  screen = next;
  stage.append(next.element);
  if (!old) return;
  // While it is being covered it begins nothing new: a platform that comes late would sound and take the focus. Its band
  // stops now and not when it is taken away: by then the next ride may have started its own.
  old.gone = true;
  sound.stopRide();
  next.element.classList.add('come');
  setTimeout(() => { old.unmount?.(); old.element.remove(); next.element.classList.remove('come'); }, 420);
}

const recall = () => { try { return JSON.parse(sessionStorage.getItem(BROKEN)); } catch { return null; } };

/**
 * Nobody is left in front of a dead screen: the page starts again and the ride waits where it was. A ride that breaks
 * twice is let go, and its station waits.
 */
function rescue(error) {
  // What the browser itself complains about (a sound not allowed, an animation cut short) stops nothing.
  if (!(error instanceof Error) || error instanceof DOMException) return false;
  console.error(error);
  const { runId } = screen?.run ?? {};
  if (!runId) return false;
  const last = recall();
  try { sessionStorage.setItem(BROKEN, JSON.stringify({ runId, times: last?.runId === runId ? last.times + 1 : 1, fresh: true })); } catch { return false; }
  host.flush();
  location.reload();
  return true;
}
window.addEventListener('error', (event) => rescue(event.error));
window.addEventListener('unhandledrejection', (event) => rescue(event.reason));

/** What stops nobody from travelling has its own words. */
const TITLES = { no_video: 'Ahora no hay anuncios', no_helps: 'Ya usaste tus tres ayudas' };
/** @returns when the player has read it: until then nobody under the alert takes the focus */
const sorry = (error, title = 'No pudimos salir') => (!error.code && rescue(error) ? null : new Promise((onClose) => {
  confirmSheet(root, { title: TITLES[error.code] ?? title, text: error.code ? error.message : 'Algo se trabó en la vía. Inténtalo otra vez.', yes: 'Entendido', onClose });
}));

/** Runs an action of the interface; whatever goes wrong is told to the player. */
const guard = (action, title) => async (...args) => {
  sound.tap();
  try { return await action(...args); } catch (error) { await sorry(error, title); return null; }
};

/** What the map and the shop say about the player is out of date. */
async function refreshMap() {
  if (screen instanceof MapScreen) screen.refresh(await api.journey());
  if (shop?.sheet.isConnected) shop.refresh();
}

const SHOP = 'No se pudo';
let shop = null;
/** What is for sale is only shown to whoever has said when they were born. For a child the purse goes back to opening the train. */
const openBooth = guard(async () => {
  if (!await booth.grown()) {
    if (api.profile().age === 'child') screen.deps.onTrain();
    return;
  }
  booth.open();
  shop = boothSheet(root, {
    booth, look: () => api.profile(), onFunding: openFunding,
    onHelp: guard(async () => { const given = await booth.help({ what: 'coins' }); if (given) { sound.coin(); await refreshMap(); } return given; }, SHOP),
    onBuy: guard((product) => booth.buy(product), SHOP), onRestore: guard(() => booth.restore(), SHOP),
  });
  tellNews();
}, SHOP);
/** The page starts again from what has just been saved. */
const startAgain = () => { host.flush(); location.reload(); };

const KEPT = { done: 'Copia guardada. En el otro teléfono, toca «Traer una copia».', failed: 'Ahí no se pudo guardar. Prueba en otra carpeta.' };
const keepCopy = guard(async () => KEPT[await host.keepCopy(api.copy(), `${NAME} ${new Date().toLocaleDateString('sv')}.json`)]);
const bringCopy = guard(async () => {
  const text = await host.pickCopy();
  if (!text) return text === null ? null : 'Ese archivo no se pudo leer.';
  const copy = api.readCopy(text);
  if (!copy) return 'Ese archivo no es una copia de este juego.';
  copySheet(root, { copy, mine: api.sums(), onYes: guard(async () => { await api.bringCopy(text); startAgain(); }) });
  return null;
});

/** The doors to a page of the phone's browser, in an app that knows where they lead. */
const door = (what, isThere) => (isThere ? () => host.send('open', { what }) : null);
const openFunding = guard(() => { fundingSheet(root, { ...booth.funding, onPolicy: door('privacy', host.policy), onContribute: door('contribute', host.contribute) }); });
const openAbout = guard(() => { aboutSheet(root, { version: host.version, onSource: door('source', host.source), onPolicy: door('privacy', host.policy) }); });

const arrived = () => api.profile().unsaid.length > 0;
async function whatArrived() {
  const { products } = await api.said();
  return `Aquí ${products.length === 1 && products[0] === 'golden_ticket' ? 'está' : 'están'} ${new Intl.ListFormat('es').format(products.map(yours))}.`;
}
/** What a video had promised to whoever was no longer waiting for it. */
const late = [];
async function tellLate({ run, coins }) {
  if (!run) {
    confirmSheet(root, { title: 'Aquí están tus monedas', text: `Son ${coins} por el anuncio que viste. Ya tienes ${number(api.profile().coins)}.`, face: 'joy', yes: 'Entendido' });
    return;
  }
  // That ride may have been left since then.
  const { active } = await api.journey();
  if (active?.level !== run.level.number) return;
  confirmSheet(root, { title: 'Aquí está tu carbón', text: `Tu tren sigue en ${active.title}.`, face: 'joy', yes: 'Seguir el viaje', no: 'Ahora no', onYes: () => ride({ kind: 'level', level: active.level }) });
}

/** Whoever is still on the platform of the ride that got its coal wanted it to go on. */
const isWaited = ({ run }) => Boolean(run && screen?.finished && screen.run.runId === run.runId);

let telling = false;
/** One thing at a time, on the map and once nothing covers it, or in the shop if it is open. Never over a ride. */
async function tellNews() {
  if (telling) return;
  telling = true;
  try {
    while (screen instanceof MapScreen ? arrived() || late.length : late.some(isWaited)) {
      if (arrived() && shop?.sheet.isConnected && !shop.sheet.classList.contains('closing')) { shop.tell(`Llegó tu compra. ${await whatArrived()}`); continue; }
      await uncovered();
      // Whoever has just closed a sheet may be getting on a ride.
      await wait(400);
      if (covered()) continue;
      const fed = late.find(isWaited);
      if (fed) { late.splice(late.indexOf(fed), 1); await ride({ kind: 'level', level: fed.run.level.number }); continue; }
      if (!(screen instanceof MapScreen)) continue;
      if (arrived()) confirmSheet(root, { title: 'Llegó tu compra', text: await whatArrived(), face: 'joy', yes: 'Entendido' }); else await tellLate(late.shift());
    }
  } finally { telling = false; }
}

async function openMap(focus) {
  const journey = await api.journey();
  const map = new MapScreen(journey, {
    sound, haptics, booth, onBooth: openBooth,
    onPick: guard((level) => {
      const onRide = () => ride({ kind: 'level', level: level.number });
      if (map.journey.active?.level === level.number) onRide(); else ticketSheet(root, { level, onRide, deps, ...map.journey, onBuy: guard(async (item) => { const { profile } = await api.buy({ item }); sound.coin(); map.refresh(await api.journey()); return profile; }) });
    }),
    onPromise: guard(() => ride({ kind: 'promise' })),
    onDaily: guard(() => { dailySheet(root, { daily: map.journey.daily, deps, onRide: () => ride({ kind: 'daily' }) }); }),
    onSent: guard((kind) => ride({ kind })),
    onRematch: guard(() => { rematchSheet(root, { profile: map.journey.profile, onRide: () => ride({ kind: 'rematch' }), onLater: guard(async () => { map.refresh(await api.later()); }) }); }),
    onWeek: guard(() => { weekSheet(root, map.journey); }),
    onGames: () => openGames(),
    onSettings: guard(() => { settingsSheet(root, { sound, answers: api.settings().answers, onSettings: keep, onAbout: openAbout }); }),
    onTrain: guard(async () => {
      const { steel } = await api.train();
      trainSheet(root, {
        journey: map.journey, steel, deps, diary: demo ? diaryText(await api.diary()) : null, onFunding: openFunding, onKeep: keepCopy, onBring: bringCopy,
        onPaint: guard(async (paint) => {
          const { coins } = api.profile();
          const { profile } = await api.buy({ item: 'paint', paint });
          if (profile.coins < coins) sound.coin();
          map.refresh(await api.journey());
          return profile;
        }),
        onSkip: demo && api.skipDays ? guard(async () => { api.skipDays(); map.refresh(await api.journey()); }) : null,
        pretending: pretends(), onPretend: demo ? guard(() => {
          if (pretends()) giveBack(api);
          localStorage.setItem(PRETEND, pretends() ? 'off' : 'on');
          startAgain();
        }) : null,
      });
    }),
  });
  show(map);
  await map.mount(focus);
  return map;
}

/** «Vagón de juegos», over the map. @param last what has just been played there: whoever comes from the cards goes back to them */
const openGames = guard(async (last) => {
  const games = await api.games();
  // The door has been opened: it stops calling.
  await refreshMap();
  const onPlay = (what) => ride({ kind: 'game', ...what });
  const all = () => gamesSheet(root, { games, onCards: cards, onPlay });
  const cards = () => cardsSheet(root, { games, last, deps, onPlay, onBack: all });
  if (last?.game === 'cards') cards(); else all();
});

/** A long day says so once, and goes on unless the player says goodbye. Then the map sleeps, with tomorrow's question in it. */
function closing({ profile, teaser }, onStay) {
  closingSheet(root, { profile, teaser, onStay, onDone: guard(async () => {
    const journey = await api.rest();
    if (screen instanceof MapScreen) screen.refresh(journey); else await goHome();
  }) });
}

/** The map, and over it the link that came in the middle of the ride. @returns whether there was one */
async function goHome() {
  await openMap();
  const dared = await openDare();
  tellNews();
  return dared;
}

/** Whether the player is still on that map with nothing to answer: a ride may have begun meanwhile, or a link come. */
const isFree = (map) => screen === map && !covered() && !linkWaits();

async function goBack(result) {
  if (await goHome()) return;
  const map = screen;
  await meet();
  if (result?.closing && isFree(map)) closing(result);
}

/** After a game, the car of games again, unless there is something else to say. */
async function goToGames(what, result) {
  await goBack(result);
  if (screen instanceof MapScreen && isFree(screen)) await openGames(what);
}

/** The first rides of all have enough to say already. After them, on the map and with nothing at stake, the player says when they were born. */
async function meet() {
  const { days, today } = api.profile();
  if (days > 1 || today.rides >= today.great) await booth.meet();
}

/** After a won ride the train runs to the station that has just opened. The promised question leads to the next station, and on the open line the next order is already waiting, until the day is a great one. */
async function goOn(run, result) {
  const map = await openMap(run.level.number || undefined);
  // The day says goodbye after the trip, and until then the map takes no taps: a ride would begin under the goodbye.
  map.element.classList.toggle('still', Boolean(result.closing));
  try { if (result.firstWin) await map.travel(run.level.number, result.next, await api.journey()); } finally { map.element.classList.remove('still'); }
  // Whoever did not wait for the train has already chosen where to go.
  if (screen === map && !covered() && !await openDare()) {
    await meet();
    const { rides, great } = result.profile.today;
    const goesOn = run.kind === 'promise' || (run.level.free && rides < great && map.journey.suggest === 'level');
    if (isFree(map)) { if (result.closing) closing(result, () => map.play.click()); else if (goesOn) map.deps.onPick(map.next); }
  }
  tellNews();
}

/** A ride from the first question to the platform. */
const ride = guard(async (what) => board(await api.start(what), what));

async function board(run, what) {
  const isGame = run.kind === 'game';
  const view = new SCREENS[run.type](run, {
    ...deps,
    pause: ({ onClose }) => pauseSheet(root, {
      sound, onClose, keeps: !isGame && ['yard', 'line', 'boss'].includes(run.type), answers: ['yard', 'line'].includes(run.type) ? api.settings().answers : undefined, onSettings: keep, onExit: guard(goHome),
      onRestart: isGame || run.kind === 'level' ? guard(async () => { await api.abandon(run.runId); await ride(what); }) : null,
    }),
    onBroken: async (error) => { await openMap(); sorry(error, 'Ese viaje se perdió'); tellNews(); },
    onArrive: (result, current) => showArrival(current, result, {
      ...deps, onRetry: () => { if (result.closing) closing(result, () => ride(what)); else ride(what); }, onMap: guard(() => (isGame ? goToGames(what, result) : goBack(result))), onNext: guard(() => (isGame ? ride({ ...what, ...result.next }) : goOn(run, result))),
      onDouble: guard(async () => { const given = await booth.help({ what: 'double', runId: run.runId }); if (given) sound.coin(); return given; }),
      onRefuel: guard(async (by) => {
        const fed = by === 'help' ? (await booth.help({ what: 'coal', runId: run.runId }))?.run : await api.refuel(run.runId);
        if (fed) await board(fed, what);
        return Boolean(fed);
      }),
    }),
  });
  // Nothing of before stays over the first question.
  uncover();
  show(view);
  await view.mount();
}

/** A link that comes in the middle of a ride waits in the address until the map is back. */
const linkWaits = () => location.hash.length > 1;
/** It is read once: going back or loading again must not ask twice. */
const forgetLink = () => history.replaceState(null, '', location.pathname + location.search);

/** A link from a chat, over the map. @returns whether it brought anything */
async function openDare() {
  if (!linkWaits()) return false;
  const dare = await api.dare(location.hash);
  forgetLink();
  if (dare) dareSheet(root, { dare, deps, onRide: () => ride(dare.kind === 'one' ? { kind: 'one', key: dare.key } : { kind: dare.start, rival: dare }) });
  return Boolean(dare);
}
window.addEventListener('hashchange', async () => {
  // One that says nothing moves nobody.
  if (linkWaits() && !await api.dare(location.hash)) forgetLink();
  if (!linkWaits() || (screen?.run && !screen.finished)) return;
  // The tab that had given way takes the game back, and the link with it.
  if (host.away) { location.reload(); return; }
  uncover();
  guard(() => goBack(screen?.result))();
});

async function boot() {
  await document.fonts?.ready;
  const broken = recall();
  const lost = broken?.fresh && broken.times > 1;
  if (broken?.fresh) sessionStorage.setItem(BROKEN, JSON.stringify({ ...broken, fresh: false }));
  if (lost) await api.abandon(broken.runId).catch(() => {});
  const { active, current, suggest, profile } = await api.journey();
  if (linkWaits() && await api.dare(location.hash)) {
    await openMap();
    openDare();
  } else if (current === 1 && !active && !query.has('map')) {
    const title = new TitleScreen({ onPlay: () => ride({ kind: 'level', level: 1 }) });
    show(title);
    await title.mount();
  } else {
    await openMap();
    if (lost) {
      confirmSheet(root, { title: 'Ese viaje se perdió', text: 'Algo se trabó en la vía. La estación te espera.', yes: 'Entendido' });
    } else if (active) {
      const onYes = () => ride({ kind: active.kind, level: active.level });
      const text = `Tu tren sigue en ${active.title}.`;
      confirmSheet(root, { ...(broken?.fresh ? { title: 'Algo se trabó en la vía', text } : { title: 'Tu viaje te espera', text, face: 'happy' }), yes: 'Seguir el viaje', no: 'Ahora no', onYes });
    } else if (profile.today.back && !profile.today.rides) {
      const promise = suggest === 'promise';
      confirmSheet(root, { title: '¡Volviste!', text: `Tu tren está como lo dejaste.${promise ? ' Y aquí sigue la pregunta que te prometí.' : ''}`, face: 'joy', yes: promise ? 'Ver la pregunta' : '¡Súbete!', no: 'Ahora no',
        onYes: () => (promise ? ride({ kind: 'promise' }) : screen.deps.onPick(screen.next)) });
    }
  }
  document.getElementById('boot')?.remove();
  host.send('drawn');
  booth.open();
  tellNews();
}

window.game = { api, openMap, ride, get screen() { return screen; } };
boot();
