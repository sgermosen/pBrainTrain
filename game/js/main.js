import { Sound } from './audio/sound.js';
import { Game } from './engine/game.js';
import { Host } from './host.js';
import { showArrival } from './ui/arrival.js';
import { BossScreen } from './ui/boss-screen.js';
import { MapScreen } from './ui/map-screen.js';
import { RocksScreen } from './ui/rocks-screen.js';
import { RushScreen } from './ui/rush-screen.js';
import { closingSheet, confirmSheet, dailySheet, dareSheet, pauseSheet, rematchSheet, ticketSheet, trainSheet, weekSheet } from './ui/sheets.js';
import { squash } from './ui/squash.js';
import { TitleScreen } from './ui/title-screen.js';
import { YardScreen } from './ui/yard-screen.js';

const SETTINGS = 'braintrain.settings';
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

const host = await new Host().connect();
const sound = new Sound(settings());
const { haptics } = host;
const api = new Game(query.has('test') ? { seed: Number(query.get('test')) || 7 } : { store: host.store });
const deps = { api, sound, haptics, link: meta('share-link'), share: (text) => host.share(text) };

/** The back button of the phone: it closes what is on top, and only leaves the game from the map. */
host.onBack = () => {
  if (root.querySelector('.sheet:not(.closing)')) root.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
  else if (screen instanceof MapScreen || screen instanceof TitleScreen) host.send('exit');
  else if (screen?.finished) guard(() => openMap())();
  else screen?.pause();
};
/** Coming back on another day, the map must not show yesterday. */
async function wake() {
  if (document.hidden || !(screen instanceof MapScreen)) return;
  const journey = await api.journey();
  if (journey.daily.day !== screen.journey.daily.day) screen.refresh(journey);
}

host.onElsewhere = () => {
  root.querySelectorAll('.sheet, .shade').forEach((el) => el.remove());
  sound.music = sound.effects = false;
  const title = new TitleScreen({ lead: 'Tu tren sigue en otra pestaña.', play: 'Seguir aquí', onPlay: () => location.reload() });
  show(title);
  title.mount();
};
host.onSleep = (on) => { sound.sleep(on || document.hidden); if (!on) wake(); };
host.onLink = (hash) => { location.hash = hash; };
document.addEventListener('visibilitychange', () => { if (document.hidden) host.flush(); });
document.addEventListener('pointerdown', () => sound.unlock(), { capture: true });
document.addEventListener('keydown', () => sound.unlock(), { capture: true });
document.addEventListener('visibilitychange', () => { sound.sleep(document.hidden); wake(); });
squash(document);

let screen = null;

/** The next screen covers the old one before it goes away, so there is never an empty frame. */
function show(next) {
  const old = screen;
  screen = next;
  stage.append(next.element);
  if (!old) return;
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

async function openMap(focus) {
  const journey = await api.journey();
  const map = new MapScreen(journey, {
    sound, haptics,
    onPick: guard((level) => {
      const onRide = () => ride({ kind: 'level', level: level.number });
      if (map.journey.active?.level === level.number) onRide(); else ticketSheet(root, { level, onRide, ...map.journey, onBuy: guard(async (item) => { const { profile } = await api.buy({ item }); sound.coin(); map.refresh(await api.journey()); return profile; }) });
    }),
    onDaily: guard(() => { dailySheet(root, { daily: map.journey.daily, deps, onRide: () => ride({ kind: 'daily' }) }); }),
    onRematch: guard(() => { rematchSheet(root, { profile: map.journey.profile, onRide: () => ride({ kind: 'rematch' }) }); }),
    onWeek: guard(() => { weekSheet(root, map.journey); }),
    onTrain: guard(async () => {
      const { steel } = await api.train();
      trainSheet(root, {
        journey: map.journey, steel,
        onPaint: guard(async (paint) => { const { profile } = await api.buy({ item: 'paint', paint }); map.refresh(await api.journey()); return profile; }),
        onClassic: host.inside ? () => host.send('open', { what: 'classic' }) : null,
        onSkip: meta('demo') && api.skipDays ? guard(async () => { api.skipDays(); map.refresh(await api.journey()); }) : null,
      });
    }),
  });
  show(map);
  await map.mount(focus);
  return map;
}

/** After a won ride: the train runs to the station that has just opened, and a long day ends there. On the open line, the next order is already waiting. */
async function goOn(run, result) {
  const map = await openMap(run.level.number);
  if (result.firstWin) await map.travel(run.level.number, result.next, await api.journey());
  if (result.closing) closingSheet(root, { profile: result.profile, teaser: map.journey.teaser, onDone: () => weekSheet(root, map.journey) });
  else if (run.level.free && map.journey.suggest === 'level') map.deps.onPick(map.next);
}

/** A ride from the first question to the platform. */
const ride = guard(async (what) => {
  const run = await api.start(what);
  const view = new SCREENS[run.type](run, {
    ...deps,
    pause: ({ onClose }) => pauseSheet(root, {
      sound, onClose, keeps: ['yard', 'line', 'boss'].includes(run.type), onSettings: () => remember(sound), onExit: guard(() => openMap()),
      onRestart: run.kind === 'level' ? guard(async () => { await api.abandon(run.runId); await ride(what); }) : null,
    }),
    onBroken: async (error) => { await openMap(); sorry(error, 'Ese viaje se perdió'); },
    onArrive: (result, current) => showArrival(current, result, { ...deps, onRetry: () => ride(what), onMap: guard(() => openMap()), onNext: guard(() => goOn(run, result)) }),
  });
  show(view);
  await view.mount();
});

/** A link from a chat, over the map. It is read once: going back or loading again must not ask twice. */
const openDare = guard(async () => {
  const dare = await api.dare(location.hash);
  history.replaceState(null, '', location.pathname + location.search);
  if (dare) dareSheet(root, { dare, deps, onRide: () => ride(dare.kind === 'one' ? { kind: 'one', key: dare.key } : { kind: dare.start, rival: dare }) });
});
window.addEventListener('hashchange', () => { if (location.hash.length > 1 && !(screen?.run && !screen.finished)) openMap().then(openDare); });

async function boot() {
  await document.fonts?.ready;
  const broken = recall();
  const lost = broken?.fresh && broken.times > 1;
  if (broken?.fresh) sessionStorage.setItem(BROKEN, JSON.stringify({ ...broken, fresh: false }));
  if (lost) await api.abandon(broken.runId).catch(() => {});
  const { active, current } = await api.journey();
  if (location.hash.length > 1 && await api.dare(location.hash)) {
    await openMap();
    openDare();
  } else if (current === 1 && !active && !query.has('map')) {
    const title = new TitleScreen({ onPlay: () => ride({ kind: 'level', level: 1 }) });
    show(title);
    await title.mount();
  } else {
    await openMap();
    if (lost) {
      confirmSheet(root, { title: 'Ese viaje se perdió', text: 'Algo se trabó en la vía. La estación te espera, y no gastaste nada.', yes: 'Entendido' });
    } else if (active) {
      const back = () => ride({ kind: active.kind, level: active.level });
      confirmSheet(root, { title: broken?.fresh ? 'Algo se trabó en la vía' : 'Dejaste un viaje a medias', text: `Tu tren sigue en ${active.title}.`, yes: 'Seguir el viaje', no: 'Ahora no', onYes: back });
    }
  }
  document.getElementById('boot')?.remove();
  host.send('drawn');
}

window.game = { api, openMap, ride, get screen() { return screen; } };
boot();
