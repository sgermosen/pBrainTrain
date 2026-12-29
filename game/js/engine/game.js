// The game itself: stations, memory, day and coins of one player. It runs in the phone, without signal, and the
// screens talk to it as if it were a server (the contract is in game/README.md): they never hold a right answer
// before the player has committed to one, and a run can be left and taken up again at any point.
import { isCheck, isDue, isNew, learn, rivalFor } from '../core/memory.js';
import { hash, pick, seeded, shuffled } from '../core/random.js';
import { coalAtBest, inReach, isComplete, isFree, missing, openYard, shunt, standing, starsFor, take, TOPICS, wagonOf } from '../core/yard.js';
import { claimsFor, pairsFor, rocksFor, tillFor } from './arcade.js';
import { CARDS_CLOCK, cardsLevel, dealFor, nextLevel, shelves } from './cards.js';
import { EXPRESS, PAIRS, QUESTIONS, ROCKS } from './content.js';
import { keysOf, packLine, packOne, pointsOf, tagOf, tagsOf, unpack } from './dare.js';
import { freeStation } from './free.js';
import { afterBreak, planVisit, questionOf } from './inspector.js';
import { OPENING } from './opening.js';
import { AGES, COINS, DAILY, DAY_LIMIT, EXTRA_SECONDS, FIRST_DAY_LIMIT, GREAT_DAY, HELP_COINS, HELPS_PER_DAY, HINTS_UNTIL, LONG_AWAY, MISSED_BACK, NAMES, OPTIONS_LEFT, PAINTS, PRICES, PRODUCTS, RESCUE, STATIONS, TOOLS_FROM, TOOLS_PER_RUN } from './world.js';

const DAY_MS = 24 * 60 * 60 * 1000;
const LETTER = Object.fromEntries(Object.entries(TOPICS).map(([letter, topic]) => [topic, letter]));
/** The stations of the map, and the open line after them. */
const stationAt = (number) => STATIONS[number - 1] ?? (number > STATIONS.length ? freeStation(number) : null);
/** What is played for its own sake: a level of the cards or what a station does, out of the map. */
const gameAt = ({ game, world, level }) => (world ? cardsLevel(world, level) : game === 'cards' ? CARDS_CLOCK : STATIONS.find(({ type }) => type === game && type !== 'yard') ?? null);
const placeOf = (run) => (run.kind === 'game' ? { ...gameAt(run.what), number: 0 } : stationAt(run.number));
/** Against the clock there is a record. */
const TIMED = ['till', 'pairs', 'cards'];
/** Wagons of other days in one yard: what rivals bring back, yesterday's promise and the one to warm up. */
const EXTRA = 2;
/** Days before something known is worth asking again, and before it can come back as one more question. */
const WARM_AFTER = 3;
const AGAIN_AFTER = 60;
/** Wagons in one rematch, the most that the game says are waiting. From MANY on, the map offers it once a day. */
const REMATCH = 7;
const MANY = 5;
/** Days that are kept one by one, and results of the express that a link can be compared with. The rest are only counted. */
const DAYS_KEPT = 30;
const LINES_KEPT = 14;
/** Rides in the diary, and the longest that one can say it took: whoever leaves one open for lunch was not playing. */
const TRIPS_KEPT = 150;
const TRIP_SECONDS = 600;
/** Purchases that are remembered, so that a store that tells one twice is not believed twice. */
const RECEIPTS_KEPT = 60;
/** What is left halfway, as the player would call it. */
const PLACES = { daily: 'el Expreso del día', rematch: 'la revancha', duel: 'el reto', one: 'la pregunta que te mandaron', promise: 'la pregunta que te prometí' };
const NEW_DAY = { rides: 0, learned: 0, recovered: 0, warmed: false, back: false, asked: false, resting: false, helps: 0 };
const FRESH = {
  coins: 0, tools: { whistle: 0, brake: 0, shunt: 0 }, given: [], paint: 'uva', paints: ['uva'], levels: {}, facts: {}, form: {}, gold: 0, best: {}, paid: 0,
  days: [], travelled: 0, today: null, teaser: null, runs: {}, rides: 0, lastVisit: null, lines: {}, heard: [], trips: [], offset: 0, saves: 0,
  ticket: false, receipts: [], unsaid: [], born: null, ageAsked: false, wanted: null, settings: null,
  cards: {}, toured: false,
};
/** How the player likes it. answers: a miss tells the answer at once. */
const SETTINGS = { music: true, effects: true, answers: true };

const shape = (value) => (Array.isArray(value) ? 'list' : value === null ? 'nothing' : typeof value);

export class GameError extends Error {
  constructor(code, message) { super(message); this.code = code; }
}

export class Game {
  /** @param store { load(), save(text), aside(text) }, or nothing to play without keeping the progress */
  constructor({ store = null, seed = Date.now(), now = () => Date.now(), questions = QUESTIONS } = {}) {
    this.store = store;
    this.random = seeded(seed);
    this.clock = now;
    this.bank = questions;
    this.byKey = new Map(questions.map((q) => [q.key, q]));
    this.byTag = new Map(questions.map((q) => [tagOf(q.key), q.key]));
    this.player = structuredClone(FRESH);
    const saved = store?.load() ?? '{}';
    try { Object.assign(this.player, JSON.parse(saved)); this.tidy(); } catch {
      // Nobody is left at the door. A better version may know how to open what this one could not. The count goes on from
      // there: the app keeps the copy with more saves, and the broken one would come back every time.
      store.aside?.(saved);
      this.player = { ...structuredClone(FRESH), saves: Number(this.player.saves) || 0 };
    }
  }

  /**
   * A new version may have dropped a question of a ride left halfway, one that was missed or the one that was promised,
   * or have changed what a station is. And in a save that got broken, what is not what it should be starts again: the
   * rest of the progress stays, and nobody is left without a game.
   */
  tidy() {
    const p = this.player;
    for (const [name, value] of Object.entries(FRESH)) if (value !== null && shape(p[name]) !== shape(value)) p[name] = structuredClone(value);
    const keep = (all, good = () => true) => Object.fromEntries(Object.entries(all).filter(([, one]) => shape(one) === 'object' && good(one)));
    const asks = ({ yard, lastStop, status }) => (!yard || status !== 'active' ? [] : lastStop ? [lastStop] : yard.lanes.flatMap((lane) => lane.slice(0, 1)));
    const seated = (run) => asks(run).every((wagon) => run.seats?.[wagon.id]);
    const here = ({ key, back }) => this.byKey.has(key) && (!back || Boolean(this.byKey.get(key).back));
    const whole = (run) => [...Object.values(run.seats ?? {}), ...(run.log ?? [])].every(here) && (run.said ?? []).every(({ key }) => this.byKey.get(key)?.claim) && (run.type !== 'boss' || run.pull) && seated(run);
    const same = ({ kind, number, type }) => kind !== 'level' || stationAt(number)?.type === type;
    p.runs = keep(p.runs, (run) => { try { return whole(run) && same(run); } catch { return false; } });
    for (const name of ['levels', 'facts', 'lines']) p[name] = keep(p[name]);
    for (const level of Object.values(p.levels)) if (level.missed) level.missed = shape(level.missed) === 'list' ? level.missed.filter((one) => this.byKey.has(one?.key)) : [];
    p.cards = Object.fromEntries(Object.entries(p.cards).filter(([, stars]) => shape(stars) === 'list'));
    if (p.teaser && !this.byKey.has(p.teaser.key)) p.teaser = null;
    if (!/^\d{4}-\d{2}$/.test(p.born)) p.born = null;
    for (const name of ['wanted', 'settings']) if (shape(p[name]) !== 'object') p[name] = null;
    if (p.today) p.today = { ...NEW_DAY, ...p.today };
    p.travelled = Math.max(p.travelled, p.days.length);
  }

  save() {
    if (!this.store) return;
    this.player.saves += 1;
    this.store.save(JSON.stringify(this.player));
  }

  /** Only for trying the game out: tomorrow, now. Rivals come back on other days. */
  skipDays(days = 1) { this.player.offset += days * DAY_MS; this.save(); }

  /** They go with the progress, which the app keeps in a file of its own: apart from it they were lost. */
  settings() { return { ...SETTINGS, ...this.player.settings }; }

  set(changes) { this.player.settings = { ...this.settings(), ...changes }; this.save(); }

  /** All of it, to keep somewhere else. */
  copy() { return JSON.stringify(this.player); }

  /** What there is to lose or to win back. */
  sums() {
    const { levels, coins, days } = this.player;
    return { stations: this.current() - 1, stars: Object.values(levels).reduce((sum, { stars }) => sum + (stars || 0), 0), coins, day: days.at(-1) ?? null };
  }

  /** Opens a copy as if it were the progress of this phone. @returns null for what is not one */
  opened(text) {
    let saved = null;
    try { saved = JSON.parse(text); } catch { return null; }
    if (shape(saved) !== 'object' || shape(saved.saves) !== 'number' || shape(saved.levels) !== 'object') return null;
    let isWhole = true;
    const other = new Game({ store: { load: () => text, save() {}, aside: () => { isWhole = false; } }, now: this.clock, questions: this.bank });
    return isWhole ? other : null;
  }

  readCopy(text) { return this.opened(text)?.sums() ?? null; }

  /**
   * A copy takes the place of the progress. It has to count more saves than both, or the app would keep the other one.
   * The age is of whoever has this phone: once it has been said here, it stays.
   */
  async bringCopy(text) {
    const other = this.opened(text);
    if (!other) throw new GameError('bad_copy', 'Ese archivo no es una copia de este juego.');
    const { saves, born, ageAsked } = this.player;
    this.player = Object.assign(other.player, { saves: Math.max(saves, other.player.saves) }, born && { born, ageAsked });
    return this.net({ profile: this.profile() });
  }

  /** Every reply leaves the progress saved, and is a copy: the screens cannot touch the state of the game. */
  net(value) {
    this.save();
    return structuredClone(value);
  }

  /** Days are the player's local days: the day must not end at eight in the evening. */
  day() {
    const d = new Date(this.clock() + this.player.offset);
    return Math.floor(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) / DAY_MS);
  }

  today() {
    const p = this.player;
    const day = this.day();
    // Whoever comes back after some days finds the stations a little easier until they go to sleep again.
    if (p.today?.day !== day) p.today = { ...NEW_DAY, day, back: p.days.length > 0 && day - p.days.at(-1) >= LONG_AWAY };
    // A ride with the clock ahead promised its question for a day that has not come: it waits for tomorrow.
    if (p.teaser?.day > day) p.teaser.day = day;
    return p.today;
  }

  /* ---------- Map ---------- */

  profile() {
    const p = this.player;
    const today = this.day();
    const monday = today - ((today + 3) % 7);
    const facts = Object.entries(p.facts).filter(([key]) => this.byKey.has(key)).map(([, fact]) => fact);
    const held = facts.filter((f) => f.rival);
    const { rides, learned, recovered, back, resting, helps } = this.today();
    return {
      coins: p.coins, tools: p.tools, paint: p.paint, paints: p.paints, gold: p.gold, days: p.travelled, ticket: p.ticket, helps: Math.max(0, HELPS_PER_DAY - helps), age: this.age(), ageAsked: p.ageAsked, unsaid: p.unsaid, toured: p.toured,
      week: Array.from({ length: 7 }, (_, i) => p.days.includes(monday + i)), weekday: today - monday,
      today: { rides, learned, recovered, back, resting, great: GREAT_DAY },
      steel: facts.filter((f) => f.steelDay).length, cloudy: held.filter((f) => f.steelDay).length, held: held.length, due: Math.min(REMATCH, held.filter((f) => isDue(f, today)).length),
      rivals: Object.fromEntries(['laguna', 'prisa', 'despiste', 'embuste', 'olvido'].map((r) => [r, held.filter((f) => f.rival === r).length])),
    };
  }

  /** The first station without stars. After the last one, the stretches of the open line count on from there. */
  current() {
    let number = 1;
    while (this.player.levels[number]?.stars) number += 1;
    return number;
  }

  async journey() {
    const p = this.player;
    const day = this.day();
    const active = Object.values(p.runs).find((r) => r.status === 'active' && r.kind !== 'game' && (r.yard?.step ?? r.step) > 0 && (r.kind === 'level' || r.day === day));
    const current = this.current();
    return this.net({
      world: { key: 'costa', name: 'Costa de Coco', next: 'El Ingenio' }, current, profile: this.profile(), suggest: this.suggest(),
      levels: STATIONS.map((s) => ({ ...this.describe(s), stars: p.levels[s.number]?.stars ?? 0 })),
      free: current > STATIONS.length ? { ...this.describe(stationAt(current)), stars: 0 } : null,
      daily: { day, questions: DAILY.questions, points: DAILY.points, topics: this.dailyKeys().map((key) => this.byKey.get(key).topic), result: p.lines[day] ?? null },
      active: active ? { kind: active.kind, level: active.number, title: PLACES[active.kind] ?? (active.number > STATIONS.length ? 'la Vía libre' : active.title) } : null,
      sent: this.sent(),
      teaser: this.teaser(),
      shop: { ...PRICES, paints: PAINTS.filter(({ ticket }) => !ticket || p.ticket) },
    });
  }

  /** «Vagón de juegos»: every kind of challenge from the first day on, with nothing at stake. */
  async games() {
    this.player.toured = true;
    return this.net({ worlds: shelves(this.player.cards), best: this.player.best });
  }

  /** What a friend sent and is still halfway. No station leads to it, so the map opens a door while the day lasts. */
  sent() {
    const [run] = ['duel', 'one'].map((kind) => this.player.runs[kind]).filter((r) => r?.status === 'active' && r.day === this.day()).sort((a, b) => b.at - a.at);
    return run ? { kind: run.kind, title: PLACES[run.kind] } : null;
  }

  /** The question that opens tomorrow. */
  teaser() {
    const { teaser } = this.player;
    return teaser?.day === this.day() ? this.byKey.get(teaser.key).text : null;
  }

  /** First what was promised yesterday. What the player missed comes after some new track, once a day at most: nobody wakes up to a list of debts. */
  suggest() {
    const { teaser } = this.player;
    const { rides, asked } = this.today();
    if (teaser && teaser.day < this.day()) return 'promise';
    return rides && !asked && this.dueKeys().length >= MANY ? 'rematch' : 'level';
  }

  /** «Ahora no»: the rematch is not offered again until tomorrow. */
  async later() {
    this.today().asked = true;
    this.note({ kind: 'later' });
    return this.journey();
  }

  /** «Hasta mañana»: the map goes to sleep until the next ride. */
  async rest() {
    this.today().resting = true;
    return this.journey();
  }

  /** The tools that the player already owns, few or many. */
  unlocked() { return Object.keys(TOOLS_FROM).filter((key) => TOOLS_FROM[key].station <= this.current()); }

  /** What a yard has to give. Whoever was already past the station of a tool when it was put there finds it at the next one. */
  gifts({ number, type }) { return type === 'yard' ? Object.entries(TOOLS_FROM).filter(([key, { station }]) => station <= number && !this.player.given.includes(key)) : []; }

  /** What anybody may know about a station: never what is inside its wagons. @param gift the one of today, or that of the day when a ride began */
  describe(station, gift) {
    const { number, free = 0, title, type, brave = false, says, need, coal, spare, goal, seconds, marks, waves, picks, boss, win: pull, rounds, slips, rule, world, stage } = this.eased(station, gift);
    const [news] = this.gifts(station);
    return {
      number, free, title, type, brave, says, need, coal, spare, goal, seconds, marks, waves, picks, boss, pull, rounds, slips, rule, world, stage, record: this.player.best[type] ?? 0,
      tools: type === 'yard' ? this.unlocked() : [], news: news ? { tool: news[0], gift: news[1].gift } : null,
    };
  }

  /** One line for each ride that ends. It never leaves the phone unless the player sends it (js/ui/diary.js). */
  note({ kind, number = 0, type, at, fuel = null }, { won = false, stars = 0, right = 0, wrong = 0 } = {}) {
    const seconds = at ? Math.max(0, Math.min(TRIP_SECONDS, Math.round((this.clock() - at) / 1000))) : 0;
    this.player.trips = [...this.player.trips, { day: this.day(), kind, number, won, stars, right, wrong, seconds, ...(fuel && { fuel }), ...(kind === 'game' && { game: type }) }].slice(-TRIPS_KEPT);
  }

  /** What a test of the game with people wants to know. */
  async diary() {
    const { trips, offset } = this.player;
    return this.net({ trips, current: this.current(), stations: STATIONS.length, profile: this.profile(), skipped: Math.round(offset / DAY_MS) });
  }

  /** What the player has earned for good, newest first. */
  async train() {
    const steel = Object.entries(this.player.facts).filter(([key, f]) => f.steelDay && this.byKey.has(key)).sort(([, a], [, b]) => b.steelDay - a.steelDay);
    const today = this.day();
    return this.net({ profile: this.profile(), steel: steel.map(([key, f]) => { const { topic, text, options, why } = this.byKey.get(key); return { topic, text, right: options[0], why, ago: today - f.steelDay, cloudy: Boolean(f.rival) }; }) });
  }

  /** @param {{ item: 'whistle' | 'brake' | 'shunt' } | { item: 'paint', paint: string }} what */
  async buy({ item, paint }) {
    const p = this.player;
    if (item === 'paint' && p.paints.includes(paint)) { p.paint = paint; return this.net({ profile: this.profile() }); }
    const price = item === 'paint' ? PAINTS.find((x) => x.key === paint)?.price : this.unlocked().includes(item) ? PRICES[item] : undefined;
    if (price === undefined) throw new GameError('not_found', 'Eso no está a la venta.');
    if (p.coins < price) throw new GameError('no_coins', 'No te alcanzan las monedas.');
    p.coins -= price;
    if (item === 'paint') { p.paints = [...p.paints, paint]; p.paint = paint; } else p.tools = { ...p.tools, [item]: p.tools[item] + 1 };
    return this.net({ profile: this.profile() });
  }

  /* ---------- Money ---------- */

  /** What the player said when they were asked. The day of the birthday is not known, so its whole month still counts as before it. */
  age() {
    const { born } = this.player;
    if (!born) return 'unknown';
    const [year, month] = born.split('-').map(Number);
    const today = new Date(this.day() * DAY_MS);
    const years = Math.floor((today.getUTCFullYear() * 12 + today.getUTCMonth() - year * 12 - month) / 12);
    return years < AGES.teen ? 'child' : years < AGES.adult ? 'teen' : 'adult';
  }

  /** It is asked once: a child who does not like what the answer changes cannot give another. */
  async tellAge({ year, month }) {
    const today = new Date(this.day() * DAY_MS);
    const [latest, months] = [today.getUTCFullYear() * 12 + today.getUTCMonth() + 1, year * 12 + month];
    if (!Number.isInteger(year) || !Number.isInteger(month) || month < 1 || month > 12 || months > latest || months < latest - 120 * 12) throw new GameError('bad_date', 'Esa fecha no puede ser.');
    this.player.born ??= `${year}-${String(month).padStart(2, '0')}`;
    return this.net({ profile: this.profile() });
  }

  /** The question comes by itself only once. Whoever puts it off finds it again at the door of the shop. */
  async askedAge() { this.player.ageAsked = true; return this.net({ profile: this.profile() }); }

  /**
   * What the store has charged. It tells it until somebody answers, so the same receipt can come many times. What nobody
   * asked for now (paid in cash days ago, or bought on another phone) stays written until the player has been told.
   */
  async grant({ product, receipt, asked = false }) {
    const p = this.player;
    const { coins = 0, ticket = false } = Object.hasOwn(PRODUCTS, product) && receipt ? PRODUCTS[product] : {};
    if (!coins && !ticket) throw new GameError('not_found', 'Eso no está a la venta.');
    const told = p.receipts.includes(receipt);
    // Whoever owns the ticket has it, whatever the receipts say.
    const news = ticket ? !p.ticket : !told;
    if (!told) p.receipts = [...p.receipts, receipt].slice(-RECEIPTS_KEPT);
    if (news) p.coins += coins;
    if (news && !asked) p.unsaid = [...p.unsaid, product];
    if (news && ticket) {
      const golden = PAINTS.filter((paint) => paint.ticket).map(({ key }) => key);
      Object.assign(p, { ticket, paint: golden[0], paints: [...new Set([...p.paints, ...golden])] });
    }
    return this.net({ news, profile: this.profile() });
  }

  /** The player is being told what arrived. */
  async said() {
    const products = this.player.unsaid;
    this.player.unsaid = [];
    return this.net({ products });
  }

  /**
   * What the player is about to get for a video. It is written down first: a phone short of memory may close the page
   * that waits behind the video, and whoever has watched it gets what they were promised.
   * @param {{ what: 'coal' | 'double', runId: string } | { what: 'coins' }} wanted
   */
  async want(wanted) {
    if (this.today().helps >= HELPS_PER_DAY) throw new GameError('no_helps', 'Mañana hay más.');
    this.player.wanted = wanted;
    return this.net({ profile: this.profile() });
  }

  /** The video was watched, or the golden ticket pays for it. What can no longer be given, because that ride is gone, is given in coins. */
  async claim() {
    const p = this.player;
    const { what, runId } = p.wanted ?? {};
    p.wanted = null;
    if (!what) return this.net({ what: null, coins: 0, profile: this.profile() });
    this.today().helps += 1;
    const run = Object.values(p.runs).find((r) => r.id === runId);
    if (what === 'coal' && run && this.rescueOf(run)) return this.net({ what, coins: 0, run: this.refill(run, 'help'), profile: this.profile() });
    const double = what === 'double' && !run?.doubled ? run?.result?.coins ?? 0 : 0;
    if (double) run.doubled = true;
    p.coins += double || HELP_COINS;
    return this.net({ what: double ? 'double' : 'coins', coins: double || HELP_COINS, profile: this.profile() });
  }

  /** The coal that still takes a lost ride to its station. Once in a ride, and only where the player has not arrived yet: a ride with help is worth one star. */
  rescueOf({ kind, number, status, yard, fuel, lost }) {
    if (kind !== 'level' || status !== 'lost' || !lost || !yard || fuel || this.player.levels[number]?.stars) return null;
    const needs = Array.from({ length: RESCUE.reach }, (_, i) => i + 1).find((coal) => coalAtBest({ ...yard, coal }) !== null);
    return needs ? { coal: needs + RESCUE.spare, price: yard.missed ? RESCUE.price : 0 } : null;
  }

  async refuel(runId) {
    const run = this.find(runId);
    const offer = this.rescueOf(run);
    if (!offer) throw new GameError('not_allowed', 'Ese viaje ya terminó.');
    if (this.player.coins < offer.price) throw new GameError('no_coins', 'No te alcanzan las monedas.');
    this.player.coins -= offer.price;
    return this.net(this.refill(run, offer.price ? 'coins' : 'gift'));
  }

  /** The ride goes on where it was lost, as if it had not been. @param by who pays: 'coins', 'help' or nobody, 'gift' */
  refill(run, by) {
    const p = this.player;
    const { coal } = this.rescueOf(run);
    const { level } = run.lost;
    if (level) p.levels[run.number] = level; else delete p.levels[run.number];
    const told = p.trips.findLastIndex(({ kind, number, won }) => kind === run.kind && number === run.number && !won);
    p.trips = p.trips.filter((_, i) => i !== told);
    // The last chance comes once in a ride.
    Object.assign(run, { status: 'active', fuel: by, lost: null, lastStop: null, last: null, result: null, yard: { ...run.yard, coal, fed: true, saved: Boolean(run.lastStop) } });
    this.ready(run);
    return { ...this.open(run), fed: coal };
  }

  /* ---------- Starting a run ---------- */

  /**
   * Starts a run, or gives back the one that was left halfway.
   * @param {{ kind: 'level', level: number } | { kind: 'rematch' } | { kind: 'promise' } | { kind: 'daily', rival?: object }
   *   | { kind: 'duel', rival: object } | { kind: 'one', key: string } | { kind: 'game', game: string, world?: string, level?: number }} what rival: a line read by `dare()`
   */
  async start({ kind, level, rival, key, game, world }) {
    // A challenge may be read before midnight and played after it.
    if (kind === 'daily' && rival && rival.day !== this.day()) return this.start({ kind: 'duel', rival });
    const old = this.player.runs[kind];
    const asked = kind === 'daily' ? undefined : key ?? rival?.keys.join();
    const same = old?.status === 'active' && kind !== 'game' && (old.yard || old.type === 'boss') && (kind === 'level' ? old.number === level : old.day === this.day() && old.asks === (asked ?? old.asks));
    if (same) {
      if (old.visit) old.visit = afterBreak(old.visit);
      // Two friends may send the same five: the one to beat is the last one that was opened.
      if (rival && old.asks === rival.keys.join()) old.versus = this.versus(rival);
      return this.net(this.open(old));
    }
    if (['duel', 'one'].includes(kind) && !asked) throw new GameError('not_found', 'Ese viaje ya terminó.');
    const run = {
      level: () => this.startLevel(level), rematch: () => this.startRematch(), promise: () => this.startPromise(), daily: () => this.startDaily(rival),
      duel: () => this.startDuel(rival), one: () => this.lineRun({ type: 'line', title: 'Esta me ganó', asks: key }, [key]),
      game: () => this.startGame({ game, world, level }),
    }[kind]();
    if (old?.status === 'active') this.leave(old);
    this.player.rides += 1;
    this.player.runs[kind] = Object.assign(run, { id: `${this.player.rides}-${Math.floor(this.random() * 1e9).toString(36)}`, kind, day: this.day(), at: this.clock(), status: 'active' });
    return this.net(this.open(run));
  }

  startLevel(number) {
    const station = stationAt(number);
    if (!station || number > this.current()) throw new GameError('level_locked', 'Todavía no has llegado a esa estación.');
    const gift = this.gift(number);
    const base = { type: station.type, number, title: station.title, gift };
    if (station.type !== 'yard') return this.arcade(station, base);

    this.arm(station);
    const { stars } = this.player.levels[number] ?? {};
    const run = this.yardRun({ ...base, ask: station.ask, bag: (station.bag ?? station.lanes.join(' ').replace(/[^A-Z ]/g, '')).split(' '), yard: openYard(station, gift), replay: Boolean(stars) });
    if (!this.player.levels[number]) OPENING[number]?.forEach((key) => { const wagon = this.byKey.has(key) && this.spot(run, key); if (wagon) this.seat(run, wagon, key); });
    if (station.inspector) { run.visit = planVisit(this.random, this.player.lastVisit); this.player.lastVisit = run.visit.kind; }
    const missed = this.missed(number).map((one) => ({ ...one, marks: { rival: this.player.facts[one.key].rival, again: true } }));
    // The loss announced them, so they go before a promise, which waits for the next ride if there is no room.
    const more = missed.filter(({ key, marks }) => {
      const wagon = this.spot(run, key);
      if (wagon) { Object.assign(wagon, marks); this.seat(run, wagon, key); }
      return !wagon;
    });
    // What another day brought may be of a topic that nobody asks for here. It comes again the same way.
    more.forEach(({ key, marks }) => this.insert(run, key, { ...marks, free: true }));
    this.promised(run);
    this.warmUp(run);
    if (!missed.length) this.dueKeys().every((key) => this.insert(run, key, this.debt(key)));
    this.ready(run);
    return run;
  }

  /** A station without a yard: everything it is going to ask or, with Don Embuste, the first thing he says. */
  arcade(station, base) {
    if (station.type === 'boss') return this.nextClaims({ ...base, pull: this.eased(station, base.gift).win, slack: station.lose, rounds: station.rounds, step: 0, rope: 0, wrong: 0, used: [], log: [], marks: [] });
    const deal = { pairs: () => pairsFor(PAIRS, this.random), rocks: () => rocksFor(ROCKS, this.random, station.waves), till: () => tillFor(this.random), cards: () => dealFor(station, this.random) };
    return { ...base, rounds: deal[station.type]() };
  }

  startGame(what) {
    const station = gameAt(what);
    const { world, level } = what;
    if (!station || (world && !shelves(this.player.cards).find(({ key }) => key === world).levels[level - 1].isOpen)) throw new GameError('level_locked', 'Ese nivel se abre con el anterior.');
    return this.arcade(station, { type: station.type, number: 0, title: station.title, gift: 0, what });
  }

  /** What was missed there in the last loss and has not been won back since. */
  missed(number) { return (this.player.levels[number]?.missed ?? []).filter(({ key }) => this.player.facts[key]?.rival); }

  /** The first time at a station, the tool that was made for it. */
  arm(station) {
    const p = this.player;
    for (const [key, { gift }] of this.gifts(station)) {
      p.given = [...p.given, key];
      p.tools = { ...p.tools, [key]: p.tools[key] + gift };
    }
  }

  tries(number) { return this.player.levels[number]?.tries ?? 0; }

  /** From the second loss in a row at one station on, or on the day of coming back after a while. */
  gift(number) { return Math.min(2, Math.max(this.today().back ? 1 : 0, this.tries(number) - 1)); }

  /** The first stations say why a siding is a good choice, and so does any other when the player needs it. */
  hinted(number) { return number <= HINTS_UNTIL || this.tries(number) >= 2 || this.today().back; }

  /** A station that has just beaten the player twice gives way a little: nobody is left at one for good. */
  eased(station, gift = this.gift(station.number)) {
    const { type, coal, seconds, picks, win } = station;
    const time = { seconds: seconds + EXTRA_SECONDS * gift };
    return gift ? { ...station, ...{ yard: { coal: coal + gift }, rocks: { picks: picks + gift }, till: time, pairs: time, cards: time, boss: { win: win - gift } }[type] } : station;
  }

  yardRun(base) { return { ...base, seats: {}, log: [], marks: [], toolsUsed: 0, lastStop: null, visit: null, gold: 0, coins: 0 }; }

  /** A ride with a single siding: every question once, nothing comes back. */
  lineRun(base, keys, { points = keys.length, dress = () => ({}) } = {}) {
    const run = this.yardRun({ ...base, number: 0, ask: 1, bag: null, yard: openYard({ lanes: [keys.map((key) => LETTER[this.byKey.get(key).topic]).join(' ')], coal: keys.length, spare: 0, need: { any: points } }) });
    // What everybody gets, or somebody sent, is the same question for all.
    run.yard.lanes[0].forEach((wagon, i) => { Object.assign(wagon, dress(keys[i])); this.seat(run, wagon, keys[i], wagon.rival ? undefined : false); });
    return run;
  }

  /** The five of a day, written down with the bank (content/daily.es.json). A day that nobody wrote draws its own. */
  dailyKeys(day = this.day()) {
    const written = EXPRESS.days[day - EXPRESS.from];
    const keys = written ? keysOf(written, (tag) => this.byTag.get(tag)) : [];
    if (keys.length && keys.every(Boolean)) return keys;
    const draw = (text) => hash(`${day}:${text}`);
    const best = new Map();
    for (const { key, topic, difficulty } of this.bank) {
      if (difficulty <= DAILY.hardest && (!best.has(topic) || draw(key) < draw(best.get(topic)))) best.set(topic, key);
    }
    const topics = [...best.keys()].sort((a, b) => draw(a) - draw(b)).slice(0, DAILY.questions);
    return topics.map((topic) => best.get(topic)).sort((a, b) => this.byKey.get(a).difficulty - this.byKey.get(b).difficulty || draw(a) - draw(b));
  }

  startDaily(rival) {
    if (this.player.lines[this.day()] || this.player.runs.daily?.day === this.day()) throw new GameError('already_played', 'El Expreso del día sale una vez al día. Vuelve mañana.');
    return this.fiveRun(DAILY.title, rival?.keys ?? this.dailyKeys(), rival);
  }

  startDuel(rival) {
    if (this.playedOf(rival)) throw new GameError('already_played', 'Ese expreso ya lo hiciste.');
    return this.fiveRun('Reto', rival.keys, rival);
  }

  /** What the player did with the same five questions, however they got to them. */
  playedOf({ day, keys }) {
    const line = this.player.lines[day];
    return line?.dare.endsWith(tagsOf(keys)) ? line : null;
  }

  /** Yesterday's promise, alone on the rails: the day starts with it. */
  startPromise() {
    const { teaser } = this.player;
    if (!teaser || teaser.day >= this.day()) throw new GameError('nothing_due', 'Esa pregunta ya la viste.');
    return this.lineRun({ type: 'line', title: 'La pregunta de hoy' }, [teaser.key], { dress: () => ({ promised: true }) });
  }

  /** Five questions and one double. Against a rival, the same five that they had. */
  fiveRun(title, keys, rival = null) {
    return this.lineRun({ type: 'line', title, doubleAt: null, asks: keys.join(), versus: rival && this.versus(rival) }, keys, { points: DAILY.points });
  }

  versus({ day, marks, doubleAt, points }) { return { day, marks, doubleAt, points }; }

  /**
   * What the tail of a link asks for: a line to play against, one question, or nothing. Today's line is today's
   * express; one of another day is played apart, so a link never dies. Five questions already played only compare.
   */
  async dare(text) {
    const found = unpack(text, (tag) => this.byTag.get(tag));
    if (!found) return null;
    const topics = (found.keys ?? [found.key]).map((key) => this.byKey.get(key).topic);
    if (found.kind === 'one') return this.net({ ...found, topics });
    return this.net({ ...found, topics, start: found.day === this.day() && !this.player.lines[found.day] ? 'daily' : 'duel', mine: this.playedOf(found) });
  }

  dueKeys() {
    const { facts } = this.player;
    return Object.keys(facts).filter((key) => this.byKey.has(key) && isDue(facts[key], this.day())).sort((a, b) => facts[a].dueDay - facts[b].dueDay);
  }

  startRematch() {
    const keys = this.dueKeys().slice(0, REMATCH);
    if (!keys.length) throw new GameError('nothing_due', 'Hoy ningún rival trae vagones tuyos.');
    this.today().asked = true;
    return this.lineRun({ type: 'line', title: 'La revancha' }, keys, { dress: (key) => this.debt(key) });
  }

  /** The marks of a wagon that a rival brings back on another day. */
  debt(key) {
    const { rival, wins, need, missDay, steelDay } = this.player.facts[key];
    return { rival, wins, need, since: this.day() - missDay, cloudy: Boolean(steelDay), free: true };
  }

  /** The first plain wagon of the right topic, front row first. */
  spot(run, key) {
    const { topic } = this.byKey.get(key);
    const { lanes } = run.yard;
    for (let depth = 0; depth < 3; depth++) {
      for (const lane of lanes) {
        const w = lane[depth];
        if (w && w.topic === topic && !w.double && !w.chest && !w.rival && !run.seats[w.id]) return w;
      }
    }
    return null;
  }

  /**
   * Puts one more wagon in front of a siding, away from the chests. One siding at least keeps its own, but for what the
   * last loss announced: that comes, also where there is a single one.
   * @returns whether there was room
   */
  insert(run, key, marks) {
    const { yard, seats } = run;
    const room = marks.again ? MISSED_BACK : Math.min(EXTRA, Math.max(1, yard.lanes.length - 1));
    if (yard.lanes.flat().filter((w) => w.wild).length >= room) return false;
    // The opening of the first stations may have given it to a plain wagon, which then asks something else.
    for (const id of Object.keys(seats)) if (seats[id].key === key) delete seats[id];
    const [lane] = [...yard.lanes].sort((a, b) => Number(Boolean(a[0].wild)) - Number(Boolean(b[0].wild)) || Number(a.some((w) => w.chest)) - Number(b.some((w) => w.chest)));
    const wagon = { id: yard.nextId++, topic: this.byKey.get(key).topic, double: false, chest: false, wild: true, ...marks };
    lane.unshift(wagon);
    this.seat(run, wagon, key);
    return true;
  }

  /** Yesterday's promise is on the rails today, also for whoever goes straight to a station. */
  promised(run) {
    const { teaser } = this.player;
    if (teaser && teaser.day < this.day()) this.insert(run, teaser.key, { promised: true });
  }

  /** The first yard of the day starts with something that the player knows; sometimes, with an old steel wagon. */
  warmUp(run) {
    const today = this.day();
    if (this.today().warmed) return;
    this.today().warmed = true;
    const facts = Object.entries(this.player.facts).filter(([key, f]) => f.known && f.day <= today - WARM_AFTER && this.byKey.has(key));
    const [oldest] = facts.sort(([a, x], [b, y]) => Number(isCheck(b, y, today)) - Number(isCheck(a, x, today)) || x.day - y.day);
    if (oldest) this.insert(run, oldest[0], { warm: true, free: true, since: today - oldest[1].day });
  }

  /* ---------- Questions ---------- */

  /** @param back in its second form. A question never comes twice in a row in the same words: read again, the answer would only be copied. */
  seat(run, wagon, key, back = this.otherSide(key)) {
    const fact = this.player.facts[key];
    run.seats[wagon.id] = { key, back, turned: Boolean(fact) && back !== Boolean(fact.back), order: shuffled([0, 1, 2, 3], this.random), hidden: [], helped: false, brake: false };
  }

  /** Whether it is the turn of the second form. Some riddles have none. */
  otherSide(key) {
    const fact = this.player.facts[key];
    return Boolean(fact && !fact.back && this.byKey.get(key).back);
  }

  /** Every wagon that can be taken has its question. */
  ready(run) {
    for (const [wagon] of run.yard.lanes) {
      if (!wagon || run.seats[wagon.id]) continue;
      this.seat(run, wagon, this.draw(run, wagon));
    }
  }

  /**
   * A question of the topic that the player has not met, as hard as the station asks and as they can take. A station
   * played again asks what is already known: it is practice, and it keeps the new questions for the way ahead.
   */
  draw(run, { topic, double }) {
    const form = this.player.form[topic] ?? [];
    const right = form.filter(Boolean).length;
    const shift = form.length < 8 ? 0 : right >= 9 ? 1 : right <= 6 ? -1 : 0;
    const target = Math.min(5, Math.max(1, run.ask + shift + (double ? 1 : 0)));
    const used = new Set([...Object.values(run.seats).map((s) => s.key), this.player.teaser?.key]);
    const today = this.day();
    const met = (fact) => {
      if (isNew(fact, today)) return run.replay ? 10 : 0;
      if (fact.rival) return 60;
      const days = today - fact.day;
      return days >= (run.replay ? 1 : AGAIN_AFTER) ? Math.max(0, 2 - days / 90) : 30 - Math.min(9, days / 10);
    };
    const cost = (q) => Math.abs(q.difficulty - target) + met(this.player.facts[q.key]) + this.random() * 0.8;
    const pool = this.bank.filter((q) => q.topic === topic && !used.has(q.key)).map((q) => [cost(q), q.key]);
    return (pool.length ? pool.reduce((best, x) => (x[0] < best[0] ? x : best)) : [0, pick(this.bank.filter((q) => q.topic === topic), this.random).key])[1];
  }

  /* ---------- What the client sees ---------- */

  /** Whoever gets on wakes the map up. */
  open(run) {
    this.today().resting = false;
    const station = placeOf(run);
    const level = station ? { ...this.describe(station, run.gift), gift: run.gift ?? 0, hints: this.hinted(run.number) } : { number: 0, title: run.title, type: run.type, questions: run.yard.step + run.yard.lanes[0].length };
    const base = { runId: run.id, kind: run.kind, type: run.type, level, profile: this.profile() };
    if (run.type === 'boss') return { ...base, state: this.openBoss(run) };
    if (run.rounds) return { ...base, rounds: run.rounds, state: { status: run.status } };
    return { ...base, shows: run.visit && !run.visit.asked ? run.visit.shows : [], state: this.openState(run) };
  }

  openWagon(run, wagon, front) {
    const { id, topic, double, chest, rival = null, again = false, free = false, wild = false, since = null, wins = 0, need = 0, promised = false, warm = false, cloudy = false } = wagon;
    const open = { id, topic, double, chest, rival, again, free, wild, since, wins, need, promised, warm, cloudy, turned: Boolean(run.seats[id]?.turned), tried: Boolean(run.seats[id]?.tried) };
    if (!front || !run.seats[id]) return open;
    const { key, back, order, hidden, helped = false, brake = false } = run.seats[id];
    const form = back ? this.byKey.get(key).back : this.byKey.get(key);
    return { ...open, question: { id: key, text: form.text, options: order.map((i) => form.options[i]), hidden, helped, brake } };
  }

  openState(run) {
    const { yard } = run;
    return {
      status: run.status, step: yard.step, coal: yard.coal, spare: yard.spare, combo: yard.combo, order: yard.order, train: yard.train, marks: run.marks,
      lanes: yard.lanes.map((lane) => lane.slice(0, 3).map((w, i) => this.openWagon(run, w, i === 0))),
      away: yard.away.map(({ lane, turns, wagon }) => ({ lane, turns, wagon: this.openWagon(run, wagon, false) })),
      toolsLeft: run.kind === 'level' ? TOOLS_PER_RUN - run.toolsUsed : 0, visit: this.visitNow(run),
      doubleAt: run.doubleAt, canDouble: run.doubleAt === null, lastStop: run.lastStop ? this.openWagon(run, run.lastStop, true) : null, ...this.outlook(run),
    };
  }

  /**
   * How the ride is going. best: the coal that would be left without one more miss, null if what is in sight is not
   * enough. ahead: the stars of that arrival. good: the sidings that lead to it, only where the screen gives hints.
   * over: not even the best luck gets there any more.
   */
  outlook({ type, number, status, yard, bag, lastStop }) {
    if (type === 'line' || status !== 'active' || lastStop) return { best: null, ahead: status === 'won' ? starsFor(yard) : lastStop && status === 'active' ? 1 : 0, good: null, over: false };
    const best = coalAtBest(yard);
    const leftBy = (lane) => { if (!yard.lanes[lane].length) return null; const after = take(yard, lane, true); return isComplete(after) ? after.coal : after.coal ? coalAtBest(after) : null; };
    const good = this.hinted(number) && best !== null ? yard.lanes.flatMap((_, lane) => (leftBy(lane) === best ? [lane] : [])) : null;
    // What this very ride can still bring: its station may have another board by now.
    const doubles = /2/.test(bag) || [...yard.lanes.flat(), ...yard.away.map(({ wagon }) => wagon)].some((wagon) => wagon.double);
    return { best, ahead: best === null ? 0 : starsFor({ ...yard, coal: best }), good, over: best === null && !inReach(yard, doubles ? 2 : 1) };
  }

  /** Don Soleno, when it is his turn. He pays once at each station, however many times it is started, and nothing at the ones already won. */
  visitNow(run) {
    const { visit, yard } = run;
    if (!visit || visit.asked || yard.step < visit.after || run.status !== 'active' || run.lastStop) return null;
    if (!visit.options) run.visit = questionOf(visit, { taken: run.log.map(({ key }) => this.byKey.get(key).topic), topics: Object.values(TOPICS), names: NAMES, random: this.random });
    return { ask: run.visit.ask, options: run.visit.options, prize: !run.replay && run.number > this.player.paid ? COINS.inspector : 0 };
  }

  /* ---------- Playing a yard ---------- */

  find(runId) {
    const run = Object.values(this.player.runs).find((r) => r.id === runId);
    if (!run) throw new GameError('not_found', 'Ese viaje ya terminó.');
    return run;
  }

  /** The wagon a request talks about, if it still makes sense. */
  front(run, step, lane) {
    if (run.status !== 'active' || step !== run.yard.step) throw new GameError('step_mismatch', 'Esa pregunta ya pasó.');
    const wagon = run.lastStop ?? run.yard.lanes[lane]?.[0];
    if (!wagon) throw new GameError('not_allowed', 'Esa vía está vacía.');
    return wagon;
  }

  /**
   * @param seat the question it helps with. It takes one kind of help only, and `helped` says which: `true` in the
   * rides that the first versions left halfway.
   */
  spend(run, tool, seat = null) {
    const { tools } = this.player;
    if (tools[tool] < 1) throw new GameError('no_tool', 'No te quedan.');
    const isJoker = tool === 'whistle';
    const isTaken = seat?.helped && !(isJoker && seat.helped === tool);
    const isShort = isJoker && seat.order.length - seat.hidden.length <= OPTIONS_LEFT;
    if (isTaken || isShort || run.lastStop || run.kind !== 'level' || run.toolsUsed >= TOOLS_PER_RUN) throw new GameError('not_allowed', 'Aquí no se puede usar.');
    run.toolsUsed += 1;
    this.player.tools = { ...tools, [tool]: tools[tool] - 1 };
    if (seat) seat.helped = tool;
  }

  /** The joker: it removes one wrong option, and another one can follow it on the same question. */
  async whistle(runId, step, lane) {
    const run = this.find(runId);
    const seat = run.seats[this.front(run, step, lane).id];
    this.spend(run, 'whistle', seat);
    seat.hidden = [...seat.hidden, pick([0, 1, 2, 3].filter((i) => seat.order[i] !== 0 && !seat.hidden.includes(i)), this.random)];
    return this.net({ hidden: seat.hidden, profile: this.profile() });
  }

  /** Forgives one wrong option. */
  async brake(runId, step, lane) {
    const run = this.find(runId);
    const seat = run.seats[this.front(run, step, lane).id];
    this.spend(run, 'brake', seat);
    seat.brake = true;
    return this.net({ profile: this.profile() });
  }

  /** Sends the front wagon of a siding to its end. */
  async shunt(runId, step, lane) {
    const run = this.find(runId);
    this.front(run, step, lane);
    this.spend(run, 'shunt');
    run.yard = shunt(run.yard, lane);
    this.ready(run);
    return this.net({ state: this.openState(run), profile: this.profile() });
  }

  /** @param body.double in the daily express, this is the question that counts as two */
  async answer(runId, { step, lane, option, elapsedMs, double = false }) {
    const run = this.find(runId);
    if (run.last?.step === step) return this.net(run.last);
    const wagon = this.front(run, step, lane);
    const seat = run.seats[wagon.id];
    const right = seat.order[option] === 0;
    const gone = seat.hidden.includes(option);
    if (!right && (seat.brake || gone)) {
      if (!gone) Object.assign(seat, { brake: false, hidden: [...seat.hidden, option] });
      return this.net({ step, lane, wasCorrect: false, resolved: false, state: this.openState(run) });
    }

    if (run.doubleAt === null && (double || run.yard.lanes[0].length === 1)) { run.doubleAt = step; wagon.double = true; }
    const question = this.byKey.get(seat.key);
    const correctOption = seat.order.indexOf(0);
    const told = right || this.settings().answers;
    const learnt = this.remember(run, seat, right, elapsedMs);
    const golds = run.yard.train.filter((w) => w.gold).length;
    const freed = right && !run.lastStop && isFree(run.yard, wagon);
    if (run.lastStop) this.settleLastStop(run, right);
    else {
      run.yard = take(run.yard, lane, right, { rival: learnt.rival, returns: run.kind === 'level', refill: run.bag ? (id) => wagonOf(pick(run.bag, this.random), id) : null });
      if (!right) this.comeBack(run, wagon, seat, option);
    }
    const gold = run.yard.train.filter((w) => w.gold).length - golds;
    run.gold += gold;
    run.marks.push(right);
    this.moveOn(run);

    const feedback = {
      step, lane, wasCorrect: right, resolved: true, told, ...(told && { correctOption, why: question.why, right: (seat.back ? question.back : question).options[0] }),
      gold, freed, repaired: right && Boolean(wagon.again), from: right ? wagon.rival ?? null : null, ...learnt, state: this.openState(run),
    };
    if (run.status !== 'active') feedback.result = this.settle(run);
    run.last = feedback;
    return this.net(feedback);
  }

  /** The missed wagon will bring the other side of its question. Whoever was not told the answer gets the same one, without what they have tried. */
  comeBack(run, wagon, seat, tried) {
    const { answers } = this.settings();
    this.seat(run, wagon, seat.key, answers ? undefined : seat.back);
    const next = run.seats[wagon.id];
    if (!answers) Object.assign(next, { tried: true, hidden: [next.order.indexOf(seat.order[tried])] });
  }

  /** What this answer does to the player's memory of the fact. `recovered`: taken back on another day, without help. `since`: days it took to turn it into steel. */
  remember(run, { key, back, helped }, right, elapsedMs) {
    const { facts, form, teaser } = this.player;
    const before = facts[key];
    const today = this.day();
    if (teaser?.key === key) this.player.teaser = null;
    const { topic, text, options, trap } = this.byKey.get(key);
    if (!before) { form[topic] = [...(form[topic] ?? []), right && !helped].slice(-10); this.today().learned += 1; }
    const rival = right ? null : rivalFor({ fact: before, trap, elapsedMs, words: `${text} ${options.join(' ')}`.split(/\s+/).length });
    const recovered = right && !helped && isDue(before, today);
    const now = learn(before, { right, helped, day: today, rival });
    facts[key] = { ...now, back: back || undefined };
    const steel = recovered && now.known;
    // Paid at once: whoever leaves the run halfway keeps what they took back.
    if (recovered) {
      this.today().recovered += 1;
      // It has just been said that it comes back in some days: the station where it was lost does not ask it again a minute later.
      for (const level of Object.values(this.player.levels)) if (level.missed) level.missed = level.missed.filter((one) => one.key !== key);
    }
    this.letGo(run, key);
    if (steel) { run.coins += COINS.steel; this.player.coins += COINS.steel; }
    run.log.push({ key, back, right, recovered });
    return { rival, recovered, steel, since: steel ? today - before.missDay : null, wins: now.wins, need: now.need };
  }

  /**
   * What has just been asked here (a promise, a debt, one of the five of the day) may be on a siding of the station that
   * waits: that wagon asks something else, and has nothing to tell. But help that was paid for stays with its question.
   * A lost ride that can still go on waits too.
   */
  letGo(here, key) {
    const { level: run } = this.player.runs;
    if (run === here || !run?.yard || !(run.status === 'active' || run.lost)) return;
    for (const wagon of run.yard.lanes.flat()) {
      const seat = run.seats[wagon.id];
      if (seat?.key !== key || seat.helped) continue;
      delete run.seats[wagon.id];
      Object.assign(wagon, { rival: null, again: false, promised: false, warm: false, free: Boolean(wagon.wild) });
    }
    if (run.status === 'active' && !run.lastStop) this.ready(run);
  }

  moveOn(run) {
    if (run.type === 'line') { if (!run.yard.lanes[0].length) run.status = 'won'; } else {
      const now = run.lastStop ? run.status : standing(run.yard);
      if (now === 'won' || now === 'lost') run.status = now;
      if (now === 'last') this.lastChance(run);
    }
    if (run.status === 'active' && !run.lastStop) this.ready(run);
  }

  /** What the player has just missed, one more time. */
  lastChance(run) {
    const { away, lanes } = run.yard;
    // What the ride before left on a siding may still be there: that was not just missed.
    const held = away.at(-1)?.wagon ?? lanes.flat().find((w) => w.again && run.log.some((a) => !a.right && a.key === run.seats[w.id]?.key));
    const { key } = held ? run.seats[held.id] : run.log.find((a) => !a.right);
    run.lastStop = { id: 'last', topic: this.byKey.get(key).topic, double: false, chest: false, rival: held?.rival ?? null, again: true };
    if (held) run.seats.last = run.seats[held.id]; else this.seat(run, run.lastStop, key);
  }

  settleLastStop(run, right) {
    const { yard, lastStop } = run;
    run.status = right ? 'won' : 'lost';
    run.yard = { ...yard, step: yard.step + 1, saved: right, ...(right && { order: yard.order.map((s) => ({ ...s, full: true })), train: [...yard.train, { topic: lastStop.topic, gold: false }] }) };
  }

  async inspect(runId, choice) {
    const run = this.find(runId);
    const visit = this.visitNow(run);
    if (!visit) throw new GameError('not_allowed', 'Don Soleno ya se fue.');
    const right = run.visit.options.indexOf(run.visit.right);
    const coins = choice === right ? visit.prize : 0;
    if (coins) this.player.paid = run.number;
    run.visit.asked = true;
    this.player.coins += coins;
    return this.net({ wasCorrect: choice === right, correctOption: right, coins, profile: this.profile(), state: this.openState(run) });
  }

  /* ---------- Don Embuste ---------- */

  /** The fight is a review in disguise: first what the player has missed, then what they have met, then easy news. */
  nextClaims(run) {
    const big = run.step % 4 === 3;
    const { facts, heard } = this.player;
    const said = claimsFor(this.bank.filter((q) => q.claim && (facts[q.key] || q.difficulty < 4)), this.random, {
      big, heard, used: [...run.used, this.player.teaser?.key], rank: (key) => (facts[key]?.rival ? 0 : facts[key] ? 1 : 2),
    });
    const lie = said.find((c) => c.lie)?.key;
    if (lie) this.player.heard = [...this.player.heard.filter((key) => key !== lie), lie];
    return Object.assign(run, { big, said, used: [...run.used, ...said.map((c) => c.key)] });
  }

  openBoss(run) {
    const { pull, slack, rounds } = run;
    return { status: run.status, step: run.step, rope: run.rope, pull, slack, rounds, big: run.big, claims: run.said.map((c) => c.text), marks: run.marks };
  }

  /** @param choice in a single claim, 1 for true and 0 for a lie; among four, which one is the lie */
  async judge(runId, step, choice) {
    const run = this.find(runId);
    if (run.last?.step === step) return this.net(run.last);
    if (run.status !== 'active' || step !== run.step) throw new GameError('step_mismatch', 'Eso ya lo dijo.');
    const { pull, slack, rounds } = run;
    const answer = run.big ? run.said.findIndex((c) => c.lie) : run.said[0].lie ? 0 : 1;
    const right = choice === answer;
    const { key, lie } = run.said[run.big ? answer : 0];
    const { claim, why } = this.byKey.get(key);
    run.rope += right ? (run.big ? 2 : 1) : -1;
    if (!right) { run.wrong += 1; this.believe(run, key); }
    run.marks.push(right);
    run.step += 1;
    if (run.rope >= pull) run.status = 'won';
    else if (run.rope <= -slack || run.step >= rounds) run.status = 'lost';
    const feedback = { step, wasCorrect: right, answer, lie, truth: claim.truth, why };
    if (run.status === 'active') this.nextClaims(run); else feedback.result = this.settle(run);
    feedback.state = this.openBoss(run);
    run.last = feedback;
    return this.net(feedback);
  }

  /** What he makes the player believe leaves with him, and comes back on another day like any other miss. */
  believe(run, key) {
    const { facts } = this.player;
    if (!facts[key]) this.today().learned += 1;
    facts[key] = learn(facts[key], { right: false, day: this.day(), rival: 'embuste' });
    run.log.push({ key, right: false, recovered: false });
  }

  /* ---------- Endings ---------- */

  /** The client plays these stations with the answers in hand, so all they give is the way on. */
  async finish(runId, { right, wrong }) {
    const run = this.find(runId);
    if (run.status !== 'active') return this.net({ result: run.result });
    const station = this.eased(placeOf(run), run.gift);
    Object.assign(run, { right, wrong });
    run.status = (station.type === 'rocks' ? wrong < station.picks : right >= station.goal) ? 'won' : 'lost';
    return this.net({ result: this.settle(run) });
  }

  async abandon(runId) {
    const run = this.find(runId);
    if (run.status === 'active' && run.kind !== 'daily') this.leave(run);
    return this.net({ profile: this.profile() });
  }

  /** Whoever leaves a ride halfway has not lost it, unless it had been lost already and went on with more coal: that loss stays, and its day was already counted. */
  leave(run) {
    run.status = run.fuel ? 'lost' : 'abandoned';
    if (run.fuel) this.settle(run, true);
  }

  starsOf(run) {
    if (run.status !== 'won' || !['level', 'game'].includes(run.kind)) return 0;
    const { type, marks, slips } = placeOf(run);
    if (type === 'yard') return starsFor(run.yard);
    if (slips) return 1 + slips.filter((most) => run.wrong <= most).length;
    if (type === 'boss' || type === 'rocks') return Math.max(1, 3 - run.wrong);
    return 1 + marks.filter((m) => run.right >= m).length;
  }

  /** A level of the cards pays its new stars, as a station does. */
  shelve({ what: { world, level } }, stars) {
    const { cards } = this.player;
    const before = cards[world]?.[level - 1] ?? 0;
    cards[world] = Object.assign([...(cards[world] ?? [])], { [level - 1]: Math.max(stars, before) });
    return Math.max(0, stars - before) * COINS.star;
  }

  settle(run, left = false) {
    if (run.result) return run.result;
    const p = this.player;
    const today = this.today();
    const won = run.status === 'won';
    const stars = this.starsOf(run);
    const before = p.levels[run.number]?.stars ?? 0;
    const firstWin = won && run.kind === 'level' && !before;
    let coins = 0;
    if (run.kind === 'level') {
      const wrong = (run.log ?? []).filter((a) => !a.right);
      if (won) {
        coins += (firstWin ? (run.type === 'boss' ? COINS.boss : COINS.arrive) : 0) + Math.max(0, stars - before) * COINS.star;
        p.levels[run.number] = { stars: Math.max(stars, before) };
        p.gold += run.gold ?? 0;
      } else {
        run.lost = { level: p.levels[run.number] ?? null };
        p.levels[run.number] = { stars: before, tries: this.tries(run.number) + 1, missed: wrong.filter(({ key }, i) => wrong.findLastIndex((a) => a.key === key) === i).slice(-MISSED_BACK).map(({ key }) => ({ key })) };
      }
    }
    if (run.what?.world) coins += this.shelve(run, stars);
    const five = run.kind === 'daily' || run.kind === 'duel';
    const points = five ? pointsOf(run.marks, run.doubleAt) : null;
    const keys = (run.log ?? []).map((a) => a.key);
    const line = five ? { day: run.versus?.day ?? run.day, marks: run.marks, doubleAt: run.doubleAt, points, best: DAILY.points, topics: keys.map((key) => this.byKey.get(key).topic) } : null;
    if (line) { line.dare = packLine(line, keys); this.keepLine(run.kind, line, keys); }
    p.coins += coins;
    const record = this.beat(run);
    const facts = this.takeaways(run);
    const recovered = facts.filter((f) => f.recovered).length;
    // Any ride that reaches its end makes the day, won or lost. A single question does not: it is what opens it. A game
    // does if nothing else has: each takes a minute, and a few of them are not a long day.
    const ride = !left && !['one', 'promise'].includes(run.kind) && !(run.kind === 'game' && today.rides);
    if (ride) {
      // One that was lost and went on with more coal ends twice, and counts once.
      if (run.counted !== today.day) today.rides += 1;
      run.counted = today.day;
      if (!p.days.includes(this.day())) { p.days = [...p.days, this.day()].slice(-DAYS_KEPT); p.travelled += 1; }
      p.teaser ??= this.promise();
    }
    const enough = p.travelled > 1 ? DAY_LIMIT : FIRST_DAY_LIMIT;

    run.result = {
      kind: run.kind, type: run.type, won, stars, saved: Boolean(run.yard?.saved), fuel: run.fuel ?? null, coins: coins + (run.coins ?? 0), firstWin, gold: run.gold ?? 0, coal: run.yard?.coal ?? 0,
      short: run.yard && !won ? missing(run.yard) : 0, open: run.yard && !won ? [...new Set(run.yard.order.filter((slot) => !slot.full).map((slot) => slot.kind))] : [], right: run.right ?? run.marks.filter(Boolean).length, wrong: run.wrong ?? run.marks.filter((m) => !m).length,
      marks: run.marks ?? [], day: run.day, ...line, versus: run.versus ?? null, facts, recovered, record, gift: won || run.kind !== 'level' ? 0 : this.gift(run.number),
      dayMet: ride && today.rides === 1, greatDay: ride && today.rides === GREAT_DAY, closing: ride && today.rides === enough, teaser: this.teaser(),
      next: !won ? null : run.kind === 'level' ? run.number + 1 : run.what?.world ? nextLevel(p.cards, run.what.world, run.what.level) : null, newcomer: this.current() === 1, rescue: this.rescueOf(run), profile: this.profile(),
    };
    this.note(run, run.result);
    return run.result;
  }

  /** The best that the player has done against the clock, at any station of that kind. */
  beat({ type, right, what }) {
    const { best } = this.player;
    if (!TIMED.includes(type) || what?.world || right <= (best[type] ?? 0)) return null;
    const before = best[type] ?? 0;
    best[type] = right;
    return { before, now: right };
  }

  /** The express of each day is done once, whether it was played as today's or by the link of somebody whose day started before. */
  keepLine(kind, line, keys) {
    const { lines } = this.player;
    if (kind === 'duel' && (lines[line.day] || tagsOf(keys) !== tagsOf(this.dailyKeys(line.day)))) return;
    this.player.lines = Object.fromEntries(Object.entries({ ...lines, [line.day]: line }).filter(([day]) => Math.abs(day - this.day()) < LINES_KEPT));
  }

  /** What the player takes home from this run, what they missed first. */
  takeaways(run) {
    const seen = new Map();
    for (const { key, right, recovered } of run.log ?? []) {
      const f = seen.get(key) ?? { missed: false, recovered: false };
      seen.set(key, { missed: f.missed || !right, recovered: f.recovered || recovered });
    }
    return [...seen].map(([key, f]) => {
      const { topic, text, options, why } = this.byKey.get(key);
      const { rival, need, steelDay } = this.player.facts[key];
      return { topic, text, right: options[0], why, ...f, steel: f.recovered && steelDay === this.day(), rival, need, dare: packOne(key) };
    }).sort((a, b) => Number(b.missed) - Number(a.missed));
  }

  /** A question to sleep on: it has to make somebody curious without its options in sight. */
  promise() {
    const { facts, form, runs } = this.player;
    // Neither what tomorrow's express asks nor what a station that waits has on board.
    const taken = new Set([...this.dailyKeys(this.day() + 1), ...Object.values(runs.level?.seats ?? {}).map(({ key }) => key)]);
    const alone = ({ key, text, difficulty }) => !facts[key] && !taken.has(key) && difficulty >= 2 && difficulty <= 3 && !/\b(est[eao]s?|siguientes?|tres son)\b|…$/i.test(text);
    const pool = this.bank.filter(alone);
    // Of what the player has met the least: the nine topics take turns.
    const least = Math.min(...pool.map((q) => form[q.topic]?.length ?? 0));
    return pool.length ? { key: pick(pool.filter((q) => (form[q.topic]?.length ?? 0) === least), this.random).key, day: this.day() } : null;
  }
}
