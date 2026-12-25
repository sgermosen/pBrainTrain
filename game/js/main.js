import { Sound } from './audio/sound.js';
import { Booth } from './booth.js';
import { Game } from './engine/game.js';
import { Host } from './host.js';
import { giveBack, PretendShell } from './pretend.js';
import { showArrival } from './ui/arrival.js';
import { ageSheet, boothSheet, fundingSheet } from './ui/booth-sheets.js';
import { BossScreen } from './ui/boss-screen.js';
import { diaryText } from './ui/diary.js';
import { MapScreen } from './ui/map-screen.js';
import { RocksScreen } from './ui/rocks-screen.js';
import { RushScreen } from './ui/rush-screen.js';
import { closingSheet, confirmSheet, dailySheet, dareSheet, pauseSheet, rematchSheet, ticketSheet, trainSheet, weekSheet } from './ui/sheets.js';
import { squash } from './ui/squash.js';
import { TitleScreen } from './ui/title-screen.js';
import { YardScreen } from './ui/yard-screen.js';

const SETTINGS = 'braintrain.settings';
const PRETEND = 'braintrain.pretend';
const BROKEN = 'braintrain.broken';
const SCREENS = { yard: YardScreen, line: YardScreen, pairs: RushScreen, till: RushScreen, rocks: RocksScreen, boss: BossScreen };

const query = new URLSearchParams(location.search);
const root = document.getElementById('app');
const stage = document.getElementById('stage');
const meta = (name) => document.querySelector(`meta[name="${name}"]`)?.content || null;

function remember(sound) {
  try { localStorage.setItem(SETTINGS, JSON.stringify({ music: sound.music, effects: sound.effects })); } catch { /* private mode */ }
}
function settings() {
  if (query.has('mute')) return { music: false, effects: false };
  try { return JSON.parse(localStorage.getItem(SETTINGS)) ?? {}; } catch { return {}; }
}
/** Whoever is trying the game out can also try what the app will sell. Nothing is charged there. */
function pretends() {
  if (!meta('demo')) return false;
  try { return query.has('money') || localStorage.getItem(PRETEND) === 'on'; } catch { return false; }
}

const host = await new Host().connect();
const sound = new Sound(settings());
const { haptics } = host;
const api = new Game(query.has('test') ? { seed: Number(query.get('test')) || 7 } : { store: host.store });
/** Nobody is looking: neither the music nor the clocks go on. */
const away = () => document.hidden || host.asleep;
const booth = new Booth(pretends() ? new PretendShell(root) : host, api, {
  askAge: () => new Promise((done) => {
    let profile = null;
    ageSheet(root, { onAge: async (date) => { ({ profile } = await api.tellAge(date)); }, onClose: () => done(profile) });
  }),
  onChange: () => refreshMap(),
  onGrant: ({ news }) => { if (news) { sound.gold(); haptics.success(); } refreshMap(); },
  onLate: ({ run, coins, profile }) => {
    refreshMap();
    confirmSheet(root, run ? { title: 'Aquí está tu carbón', text: `Tu tren sigue en ${run.level.title}.`, face: 'joy', yes: 'Seguir el viaje', no: 'Ahora no', onYes: () => ride({ kind: 'level', level: run.level.number }) }
      : { title: 'Aquí están tus monedas', text: `Son ${coins} por el video. Ya tienes ${profile.coins}.`, face: 'joy', yes: 'Entendido' });
  },
});
const deps = { api, sound, haptics, away, booth, link: meta('share-link'), framed: window.self !== window.top, share: (text) => host.share(text) };

/** The back button of the phone: it closes what is on top, and only leaves the game from the map. */
host.onBack = () => {
  if (root.querySelector('.sheet:not(.closing)')) document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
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

/** Takes away whatever covers the screen. */
const uncover = () => root.querySelectorAll('.sheet, .shade').forEach((el) => el.remove());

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

let screen = null;

/** The next screen covers the old one before it goes away, so there is never an empty frame. */
function show(next) {
  const old = screen;
  screen = next;
  stage.append(next.element);
  if (!old) return;
  // While it is being covered it begins nothing new: a platform that comes late would sound and take the focus.
  old.gone = true;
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

const sorry = (error, title = 'No pudimos salir') => {
  if (!error.code && rescue(error)) return;
  confirmSheet(root, { title, text: error.code ? error.message : 'Algo se trabó en la vía. Inténtalo otra vez.', yes: 'Entendido' });
};

/** Runs an action of the interface; whatever goes wrong is told to the player. */
const guard = (action) => async (...args) => {
  sound.tap();
  try { return await action(...args); } catch (error) { sorry(error); return null; }
};

/** What the map and the shop say about the player is out of date. */
async function refreshMap() {
  if (screen instanceof MapScreen) screen.refresh(await api.journey());
  if (shop?.sheet.isConnected) shop.refresh();
}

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
    onHelp: guard(async () => { if (await booth.help({ what: 'coins' })) { sound.coin(); await refreshMap(); } }),
    onBuy: guard((product) => booth.buy(product)), onRestore: guard(() => booth.restore()),
  });
});
/** Only an app that sells something asks for the age, so a child who said it is in one of those, though they are shown nothing. */
const openFunding = guard(() => { const profile = api.profile(); fundingSheet(root, { on: booth.sells(profile) || profile.age === 'child' }); });

async function openMap(focus) {
  const journey = await api.journey();
  const map = new MapScreen(journey, {
    sound, haptics, booth, onBooth: openBooth,
    onPick: guard((level) => {
      const onRide = () => ride({ kind: 'level', level: level.number });
      if (map.journey.active?.level === level.number) onRide(); else ticketSheet(root, { level, onRide, ...map.journey, onBuy: guard(async (item) => { const { profile } = await api.buy({ item }); sound.coin(); map.refresh(await api.journey()); return profile; }) });
    }),
    onPromise: guard(() => ride({ kind: 'promise' })),
    onDaily: guard(() => { dailySheet(root, { daily: map.journey.daily, deps, onRide: () => ride({ kind: 'daily' }) }); }),
    onSent: guard((kind) => ride({ kind })),
    onRematch: guard(() => { rematchSheet(root, { profile: map.journey.profile, onRide: () => ride({ kind: 'rematch' }), onLater: guard(async () => { map.refresh(await api.later()); }) }); }),
    onWeek: guard(() => { weekSheet(root, map.journey); }),
    onTrain: guard(async () => {
      const { steel } = await api.train();
      trainSheet(root, {
        journey: map.journey, steel, deps, diary: meta('demo') ? diaryText(await api.diary()) : null, onFunding: openFunding,
        onPaint: guard(async (paint) => { const { profile } = await api.buy({ item: 'paint', paint }); map.refresh(await api.journey()); return profile; }),
        onClassic: host.inside ? () => host.send('open', { what: 'classic' }) : null,
        onSkip: meta('demo') && api.skipDays ? guard(async () => { api.skipDays(); map.refresh(await api.journey()); }) : null,
        pretending: pretends(), onPretend: meta('demo') ? guard(() => {
          if (pretends()) giveBack(api);
          localStorage.setItem(PRETEND, pretends() ? 'off' : 'on');
          host.flush();
          location.reload();
        }) : null,
      });
    }),
  });
  show(map);
  await map.mount(focus);
  return map;
}

/** A long day says so, whatever comes next. Whoever says goodbye finds the map asleep, with tomorrow's question in it. */
function closing({ profile, teaser }, onStay) {
  closingSheet(root, { profile, teaser, onStay, onDone: guard(async () => {
    const journey = await api.rest();
    if (screen instanceof MapScreen) screen.refresh(journey); else await goHome();
  }) });
}

/** The map, and over it the link that came in the middle of the ride. @returns whether there was one */
async function goHome() {
  await openMap();
  return openDare();
}

async function goBack(result) {
  if (!await goHome() && result?.closing) closing(result);
}

/** After a won ride the train runs to the station that has just opened. The promised question leads to the next station, and on the open line the next order is already waiting, until the day is a great one. */
async function goOn(run, result) {
  const map = await openMap(run.level.number || undefined);
  // The day says goodbye after the trip, and until then the map takes no taps: a ride would begin under the goodbye.
  map.element.classList.toggle('still', Boolean(result.closing));
  try { if (result.firstWin) await map.travel(run.level.number, result.next, await api.journey()); } finally { map.element.classList.remove('still'); }
  // Whoever did not wait for the train has already chosen where to go.
  if (screen !== map || root.querySelector('.shade') || await openDare()) return;
  const { rides, great } = result.profile.today;
  if (result.closing) closing(result);
  else if (run.kind === 'promise' || (run.level.free && rides < great && map.journey.suggest === 'level')) map.deps.onPick(map.next);
}

/** A ride from the first question to the platform. */
const ride = guard(async (what) => board(await api.start(what), what));

async function board(run, what) {
  const view = new SCREENS[run.type](run, {
    ...deps,
    pause: ({ onClose }) => pauseSheet(root, {
      sound, onClose, keeps: ['yard', 'line', 'boss'].includes(run.type), onSettings: () => remember(sound), onExit: guard(goHome),
      onRestart: run.kind === 'level' ? guard(async () => { await api.abandon(run.runId); await ride(what); }) : null,
    }),
    onBroken: async (error) => { await openMap(); sorry(error, 'Ese viaje se perdió'); },
    onArrive: (result, current) => showArrival(current, result, {
      ...deps, onRetry: () => { if (result.closing) closing(result, () => ride(what)); else ride(what); }, onMap: guard(() => goBack(result)), onNext: guard(() => goOn(run, result)),
      onDouble: guard(async () => { const given = await booth.help({ what: 'double', runId: run.runId }); if (given) sound.coin(); return given; }),
      onRefuel: guard(async (by) => {
        const fed = by === 'help' ? (await booth.help({ what: 'coal', runId: run.runId }))?.run : await api.refuel(run.runId);
        if (fed) await board(fed, what);
        return Boolean(fed);
      }),
    }),
  });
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
}

window.game = { api, openMap, ride, get screen() { return screen; } };
boot();
