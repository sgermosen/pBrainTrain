// The game itself: stations, memory, day and coins of one player. It runs in the phone, without signal, and the
// screens talk to it as if it were a server (the contract is in game/README.md): they never hold a right answer
// before the player has committed to one, and a run can be left and taken up again at any point.
import { isCheck, isDue, isNew, learn, rivalFor } from '../core/memory.js';
import { hash, pick, seeded, shuffled } from '../core/random.js';
import { missing, openYard, shunt, standing, starsFor, take, TOPICS, wagonOf } from '../core/yard.js';
import { claimsFor, pairsFor, rocksFor, tillFor } from './arcade.js';
import { PAIRS, QUESTIONS, ROCKS } from './content.js';
import { packLine, packOne, pointsOf, unpack } from './dare.js';
import { freeStation } from './free.js';
import { planVisit, questionOf } from './inspector.js';
import { OPENING } from './opening.js';
import { DAILY, DAY_GOAL, DAY_LIMIT, EXTRA_SECONDS, HINTS_UNTIL, NAMES, PAINTS, PRICES, STATIONS, TOOLS_FROM, TOOLS_PER_RUN } from './world.js';

const DAY_MS = 24 * 60 * 60 * 1000;
const LETTER = Object.fromEntries(Object.entries(TOPICS).map(([letter, topic]) => [topic, letter]));
/** The stations of the map, and the open line after them. */
const stationAt = (number) => STATIONS[number - 1] ?? (number > STATIONS.length ? freeStation(number) : null);
/** Coins come only from first times and from steel: repeating an easy station pays nothing. */
const COINS = { arrive: 10, boss: 50, star: 5, steel: 10, inspector: 5 };
/** Wagons of other days in one yard: what rivals bring back, yesterday's promise and the one to warm up. */
const EXTRA = 2;
/** Days before something known is worth asking again, and before it can come back as one more question. */
const WARM_AFTER = 3;
const AGAIN_AFTER = 60;
/** Wagons in one rematch. From MANY on, the map suggests it every other ride and it counts for the day. */
const REMATCH = 7;
const MANY = 5;
const FRESH = {
  coins: 0, tools: { whistle: 0, brake: 0, shunt: 0 }, given: [], paint: 'uva', paints: ['uva'], levels: {}, facts: {}, form: {}, gold: 0,
  days: [], today: null, teaser: null, runs: {}, rides: 0, lastKind: null, lastVisit: null, daily: null, heard: [], offset: 0, saves: 0,
};

export class GameError extends Error {
  constructor(code, message) { super(message); this.code = code; }
}

export class Game {
  /** @param store { load(), save(text) }, or nothing to play without keeping the progress */
  constructor({ store = null, seed = Date.now(), now = () => Date.now(), questions = QUESTIONS } = {}) {
    this.store = store;
    this.random = seeded(seed);
    this.clock = now;
    this.bank = questions;
    this.byKey = new Map(questions.map((q) => [q.key, q]));
    this.player = structuredClone(FRESH);
    try { Object.assign(this.player, JSON.parse(store?.load() ?? '{}')); } catch { /* a broken copy: start again */ }
    this.tidy();
  }

  /** A new version of the bank may have dropped a question of a ride left halfway. That ride is over, and an express can start again. */
  tidy() {
    const p = this.player;
    const whole = (run) => [...Object.values(run.seats ?? {}), ...(run.log ?? [])].every(({ key }) => this.byKey.has(key)) && (run.said ?? []).every(({ key }) => this.byKey.get(key)?.claim) && (run.type !== 'boss' || run.pull);
    p.runs = Object.fromEntries(Object.entries(p.runs).filter(([, run]) => whole(run)));
    if (p.daily && !p.daily.result && !p.runs.daily) p.daily = null;
  }

  save() {
    if (!this.store) return;
    this.player.saves += 1;
    this.store.save(JSON.stringify(this.player));
  }

  reset() { this.player = structuredClone(FRESH); this.save(); }

  /** Only for trying the game out: tomorrow, now. Rivals come back on other days. */
  skipDays(days = 1) { this.player.offset += days * DAY_MS; this.save(); }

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
    if (p.today?.day !== this.day()) p.today = { day: this.day(), rides: 0, learned: 0, recovered: 0, warmed: false };
    return p.today;
  }

  /* ---------- Map ---------- */

  profile() {
    const p = this.player;
    const today = this.day();
    const monday = today - ((today + 3) % 7);
    const facts = Object.values(p.facts);
    const held = facts.filter((f) => f.rival);
    const { rides, learned, recovered } = this.today();
    return {
      coins: p.coins, tools: p.tools, paint: p.paint, paints: p.paints, gold: p.gold, days: p.days.length,
      week: Array.from({ length: 7 }, (_, i) => p.days.includes(monday + i)), weekday: today - monday,
      today: { rides, learned, recovered, goal: DAY_GOAL, limit: DAY_LIMIT },
      steel: facts.filter((f) => f.steelDay).length, cloudy: held.filter((f) => f.steelDay).length, held: held.length, due: held.filter((f) => isDue(f, today)).length,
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
    const today = p.daily?.day === this.day() ? p.daily : null;
    const active = Object.values(p.runs).find((r) => r.status === 'active' && r.yard?.step > 0 && (r.kind === 'level' || r.day === this.day()));
    const current = this.current();
    return this.net({
      world: { key: 'costa', name: 'Costa de Coco', next: 'El Ingenio' }, current, profile: this.profile(),
      suggest: this.dueKeys().length >= MANY && p.lastKind !== 'rematch' ? 'rematch' : 'level',
      levels: STATIONS.map((s) => ({ ...this.describe(s), stars: p.levels[s.number]?.stars ?? 0 })),
      free: current > STATIONS.length ? { ...this.describe(stationAt(current)), stars: 0 } : null,
      daily: { day: this.day(), questions: DAILY.questions, points: DAILY.points, topics: this.dailyKeys().map((key) => this.byKey.get(key).topic), result: today?.result ?? null },
      active: active ? { kind: active.kind, level: active.number, title: active.number > STATIONS.length ? 'la Vía libre' : active.title } : null,
      teaser: p.teaser?.day === this.day() ? this.byKey.get(p.teaser.key)?.text ?? null : null,
      shop: { ...PRICES, paints: PAINTS },
    });
  }

  /** The tools that the player already owns, few or many. */
  unlocked() { return Object.keys(TOOLS_FROM).filter((key) => TOOLS_FROM[key].station <= this.current()); }

  /** What anybody may know about a station: never what is inside its wagons. */
  describe(station) {
    const { number, free = 0, title, type, brave = false, says, need, coal, spare, goal, seconds, waves, picks, boss, win: pull, rounds } = this.eased(station);
    const [news] = Object.entries(TOOLS_FROM).filter(([key, { station }]) => station === number && !this.player.given.includes(key));
    return {
      number, free, title, type, brave, says, need, coal, spare, goal, seconds, waves, picks, boss, pull, rounds,
      tools: type === 'yard' ? this.unlocked() : [], news: news ? { tool: news[0], gift: news[1].gift } : null,
    };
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

  /* ---------- Starting a run ---------- */

  /**
   * Starts a run, or gives back the one that was left halfway.
   * @param {{ kind: 'level', level: number } | { kind: 'rematch' } | { kind: 'daily', rival?: object }
   *   | { kind: 'duel', rival: object } | { kind: 'one', key: string }} what rival: a line read by `dare()`
   */
  async start({ kind, level, rival, key }) {
    const old = this.player.runs[kind];
    const asked = kind === 'daily' ? undefined : key ?? rival?.keys.join();
    const same = old?.status === 'active' && (old.yard || old.type === 'boss') && (kind === 'level' ? old.number === level : old.day === this.day() && old.asks === (asked ?? old.asks));
    if (same) {
      if (kind === 'daily' && rival && old.asks === rival.keys.join()) old.versus ??= this.versus(rival);
      return this.net(this.open(old));
    }
    const run = {
      level: () => this.startLevel(level), rematch: () => this.startRematch(), daily: () => this.startDaily(rival),
      duel: () => this.fiveRun('Reto', rival.keys, rival), one: () => this.lineRun({ type: 'line', title: 'Esta me ganó', asks: key }, [key]),
    }[kind]();
    this.player.rides += 1;
    this.player.runs[kind] = Object.assign(run, { id: `${this.player.rides}-${Math.floor(this.random() * 1e9).toString(36)}`, kind, day: this.day(), status: 'active' });
    return this.net(this.open(run));
  }

  startLevel(number) {
    const station = stationAt(number);
    if (!station || number > this.current()) throw new GameError('level_locked', 'Todavía no has llegado a esa estación.');
    const base = { type: station.type, number, title: station.title };
    if (station.type === 'pairs') return { ...base, rounds: pairsFor(PAIRS, this.random) };
    if (station.type === 'rocks') return { ...base, rounds: rocksFor(ROCKS, this.random, station.waves) };
    if (station.type === 'till') return { ...base, rounds: tillFor(this.random) };
    if (station.type === 'boss') return this.nextClaims({ ...base, pull: this.eased(station).win, slack: station.lose, rounds: station.rounds, step: 0, rope: 0, wrong: 0, used: [], log: [], marks: [] });

    this.arm(number);
    const { missed = [], stars } = this.player.levels[number] ?? {};
    const gift = this.gift(number);
    const run = this.yardRun({ ...base, ask: station.ask, bag: (station.bag ?? station.lanes.join(' ').replace(/[^A-Z ]/g, '')).split(' '), yard: openYard(station, gift), gift, replay: Boolean(stars) });
    if (!this.player.levels[number]) OPENING[number]?.forEach((key) => { const wagon = this.byKey.has(key) && this.spot(run, key); if (wagon) this.seat(run, wagon, key); });
    if (station.inspector) { run.visit = planVisit(this.random, this.player.lastVisit); this.player.lastVisit = run.visit.kind; }
    this.promised(run);
    this.warmUp(run);
    missed.forEach((key) => { const spot = this.spot(run, key); if (spot) { Object.assign(spot, { rival: this.player.facts[key]?.rival ?? null, again: true }); this.seat(run, spot, key); } });
    if (!missed.length) this.dueKeys().every((key) => this.insert(run, key, this.debt(key), true));
    this.ready(run);
    return run;
  }

  /** The first time at a station, the tool that was made for it. */
  arm(number) {
    const p = this.player;
    for (const [key, { station, gift }] of Object.entries(TOOLS_FROM)) {
      if (station !== number || p.given.includes(key)) continue;
      p.given = [...p.given, key];
      p.tools = { ...p.tools, [key]: p.tools[key] + gift };
    }
  }

  tries(number) { return this.player.levels[number]?.tries ?? 0; }

  /** From the second loss in a row at one station on. */
  gift(number) { return Math.min(2, Math.max(0, this.tries(number) - 1)); }

  /** A station that has just beaten the player twice gives way a little: nobody is left at one for good. */
  eased(station) {
    const { number, type, coal, seconds, picks, win } = station;
    const gift = this.gift(number);
    const time = { seconds: seconds + EXTRA_SECONDS * gift };
    return gift ? { ...station, ...{ yard: { coal: coal + gift }, rocks: { picks: picks + gift }, till: time, pairs: time, boss: { win: win - gift } }[type] } : station;
  }

  yardRun(base) { return { ...base, seats: {}, log: [], marks: [], helped: false, brake: false, toolsUsed: 0, lastStop: null, visit: null, gold: 0, coins: 0 }; }

  /** A ride with a single siding: every question once, nothing comes back. */
  lineRun(base, keys, { points = keys.length, dress = () => ({}) } = {}) {
    const run = this.yardRun({ ...base, number: 0, ask: 1, bag: null, yard: openYard({ lanes: [keys.map((key) => LETTER[this.byKey.get(key).topic]).join(' ')], coal: keys.length, spare: 0, need: { any: points } }) });
    run.yard.lanes[0].forEach((wagon, i) => { Object.assign(wagon, dress(keys[i])); this.seat(run, wagon, keys[i], Boolean(wagon.rival)); });
    return run;
  }

  /** The five of today. Every question draws a number for the day and the lowest of each topic goes: a bigger bank changes few days. */
  dailyKeys() {
    const day = this.day();
    const draw = (text) => hash(`${day}:${text}`);
    const best = new Map();
    for (const { key, topic, difficulty } of this.bank) {
      if (difficulty <= DAILY.hardest && (!best.has(topic) || draw(key) < draw(best.get(topic)))) best.set(topic, key);
    }
    const topics = [...best.keys()].sort((a, b) => draw(a) - draw(b)).slice(0, DAILY.questions);
    return topics.map((topic) => best.get(topic)).sort((a, b) => this.byKey.get(a).difficulty - this.byKey.get(b).difficulty || draw(a) - draw(b));
  }

  startDaily(rival) {
    if (this.player.daily?.day === this.day()) throw new GameError('already_played', 'El Expreso del día sale una vez al día. Vuelve mañana.');
    this.player.daily = { day: this.day(), result: null };
    return this.fiveRun(DAILY.title, rival?.keys ?? this.dailyKeys(), rival);
  }

  /** Five questions and one double. Against a rival, the same five that they had. */
  fiveRun(title, keys, rival = null) {
    return this.lineRun({ type: 'line', title, doubleAt: null, asks: keys.join(), versus: rival && this.versus(rival) }, keys, { points: DAILY.points });
  }

  versus({ day, marks, doubleAt, points }) { return { day, marks, doubleAt, points }; }

  /**
   * What the tail of a link asks for: a line to play against, one question, or nothing. Today's line is today's
   * express; one of another day is played apart, so a link never dies.
   */
  async dare(text) {
    const found = unpack(text, this.bank);
    if (!found) return null;
    const topics = (found.keys ?? [found.key]).map((key) => this.byKey.get(key).topic);
    if (found.kind === 'one') return this.net({ ...found, topics });
    const today = found.day === this.day();
    const mine = today && this.player.daily?.day === found.day ? this.player.daily.result : null;
    return this.net({ ...found, topics, start: today ? 'daily' : 'duel', mine });
  }

  dueKeys() {
    const { facts } = this.player;
    return Object.keys(facts).filter((key) => this.byKey.has(key) && isDue(facts[key], this.day())).sort((a, b) => facts[a].dueDay - facts[b].dueDay);
  }

  startRematch() {
    const keys = this.dueKeys().slice(0, REMATCH);
    if (!keys.length) throw new GameError('nothing_due', 'Hoy ningún rival trae vagones tuyos.');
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

  /** Puts one more wagon in front of a siding, away from the chests. One siding at least keeps its own. */
  insert(run, key, marks, back = false) {
    const { yard } = run;
    const taken = yard.lanes.filter((lane) => lane[0].wild).length;
    if (taken >= Math.min(EXTRA, Math.max(1, yard.lanes.length - 1))) return false;
    const [lane] = yard.lanes.filter((l) => !l[0].wild).sort((a, b) => Number(a.some((w) => w.chest)) - Number(b.some((w) => w.chest)));
    const wagon = { id: yard.nextId++, topic: this.byKey.get(key).topic, double: false, chest: false, wild: true, ...marks };
    lane.unshift(wagon);
    this.seat(run, wagon, key, back);
    return true;
  }

  /** Yesterday's promise is on the rails today. */
  promised(run) {
    const { teaser, facts } = this.player;
    if (!teaser || teaser.day >= this.day()) return;
    this.player.teaser = null;
    if (this.byKey.has(teaser.key) && !facts[teaser.key]) this.insert(run, teaser.key, { promised: true });
  }

  /** The first yard of the day starts with something that the player knows; sometimes, with an old steel wagon. */
  warmUp(run) {
    const today = this.day();
    if (this.today().warmed) return;
    this.today().warmed = true;
    const facts = Object.entries(this.player.facts).filter(([key, f]) => f.known && f.day <= today - WARM_AFTER && this.byKey.has(key));
    const [oldest] = facts.sort(([a, x], [b, y]) => Number(isCheck(b, y, today)) - Number(isCheck(a, x, today)) || x.day - y.day);
    if (oldest) this.insert(run, oldest[0], { warm: true, free: true, since: today - oldest[1].day }, true);
  }

  /* ---------- Questions ---------- */

  seat(run, wagon, key, back = false) {
    run.seats[wagon.id] = { key, back: back && Boolean(this.byKey.get(key).back), order: shuffled([0, 1, 2, 3], this.random), hidden: [] };
  }

  /** Every wagon that can be taken has its question. */
  ready(run) {
    for (const [wagon] of run.yard.lanes) {
      if (!wagon || run.seats[wagon.id]) continue;
      const key = this.draw(run, wagon);
      this.seat(run, wagon, key, Boolean(this.player.facts[key]?.known && this.player.facts[key].day < this.day()));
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
    const used = new Set(Object.values(run.seats).map((s) => s.key));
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

  open(run) {
    const station = stationAt(run.number);
    const level = station ? { ...this.describe(station), gift: run.gift ?? 0, hints: run.number <= HINTS_UNTIL || this.tries(run.number) >= 2 } : { number: 0, title: run.title, type: run.type, questions: run.yard.step + run.yard.lanes[0].length };
    const base = { runId: run.id, kind: run.kind, type: run.type, level, profile: this.profile() };
    if (run.type === 'boss') return { ...base, state: this.openBoss(run) };
    if (run.rounds) return { ...base, rounds: run.rounds, state: { status: run.status } };
    return { ...base, shows: run.visit && !run.visit.asked ? run.visit.shows : [], state: this.openState(run) };
  }

  openWagon(run, wagon, front) {
    const { id, topic, double, chest, rival = null, again = false, free = false, wild = false, since = null, wins = 0, need = 0, promised = false, warm = false, cloudy = false } = wagon;
    const open = { id, topic, double, chest, rival, again, free, wild, since, wins, need, promised, warm, cloudy };
    if (!front || !run.seats[id]) return open;
    const { key, back, order, hidden } = run.seats[id];
    const form = back ? this.byKey.get(key).back : this.byKey.get(key);
    return { ...open, question: { id: key, text: form.text, options: order.map((i) => form.options[i]), hidden } };
  }

  openState(run) {
    const { yard } = run;
    return {
      status: run.status, step: yard.step, coal: yard.coal, spare: yard.spare, combo: yard.combo, order: yard.order, train: yard.train, marks: run.marks,
      lanes: yard.lanes.map((lane) => lane.slice(0, 3).map((w, i) => this.openWagon(run, w, i === 0))),
      away: yard.away.map(({ lane, turns, wagon }) => ({ lane, turns, wagon: this.openWagon(run, wagon, false) })),
      helped: run.helped, brake: run.brake, toolsLeft: run.kind === 'level' ? TOOLS_PER_RUN - run.toolsUsed : 0, visit: this.visitNow(run),
      doubleAt: run.doubleAt, canDouble: run.doubleAt === null, lastStop: run.lastStop ? this.openWagon(run, run.lastStop, true) : null,
    };
  }

  /** Don Soleno, when it is his turn. */
  visitNow(run) {
    const { visit, yard } = run;
    if (!visit || visit.asked || yard.step < visit.after || run.status !== 'active' || run.lastStop) return null;
    if (!visit.options) run.visit = questionOf(visit, { taken: run.log.map(({ key }) => this.byKey.get(key).topic), topics: Object.values(TOPICS), names: NAMES, random: this.random });
    return { ask: run.visit.ask, options: run.visit.options };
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

  spend(run, tool) {
    const { tools } = this.player;
    if (tools[tool] < 1) throw new GameError('no_tool', 'No te quedan.');
    if (run.helped || run.lastStop || run.kind !== 'level' || run.toolsUsed >= TOOLS_PER_RUN) throw new GameError('not_allowed', 'Aquí no se puede usar.');
    run.toolsUsed += 1;
    this.player.tools = { ...tools, [tool]: tools[tool] - 1 };
  }

  /** Removes two wrong options. */
  async whistle(runId, step, lane) {
    const run = this.find(runId);
    const seat = run.seats[this.front(run, step, lane).id];
    this.spend(run, 'whistle');
    run.helped = true;
    seat.hidden = shuffled([0, 1, 2, 3].filter((i) => seat.order[i] !== 0), this.random).slice(0, 2);
    return this.net({ hidden: seat.hidden, profile: this.profile() });
  }

  /** Forgives one wrong option. */
  async brake(runId, step, lane) {
    const run = this.find(runId);
    this.front(run, step, lane);
    this.spend(run, 'brake');
    Object.assign(run, { helped: true, brake: true });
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
    if (!right && run.brake) {
      run.brake = false;
      seat.hidden = [...seat.hidden, option];
      return this.net({ step, lane, wasCorrect: false, resolved: false, state: this.openState(run) });
    }

    if (run.doubleAt === null && (double || run.yard.lanes[0].length === 1)) { run.doubleAt = step; wagon.double = true; }
    const question = this.byKey.get(seat.key);
    const correctOption = seat.order.indexOf(0);
    const learnt = this.remember(run, seat, right, elapsedMs);
    const golds = run.yard.train.filter((w) => w.gold).length;
    if (run.lastStop) this.settleLastStop(run, right);
    else {
      run.yard = take(run.yard, lane, right, { rival: learnt.rival, returns: run.kind === 'level', refill: run.bag ? (id) => wagonOf(pick(run.bag, this.random), id) : null });
      if (!right) seat.order = shuffled(seat.order, this.random);
    }
    const gold = run.yard.train.filter((w) => w.gold).length - golds;
    run.gold += gold;
    run.marks.push(right);
    Object.assign(run, { helped: false, brake: false });
    this.moveOn(run);

    const feedback = {
      step, lane, wasCorrect: right, resolved: true, correctOption, why: question.why, right: (seat.back ? question.back : question).options[0],
      gold, freed: right && Boolean(wagon.free), repaired: right && Boolean(wagon.again), from: right ? wagon.rival ?? null : null, ...learnt, state: this.openState(run),
    };
    if (run.status !== 'active') feedback.result = this.settle(run);
    run.last = feedback;
    return this.net(feedback);
  }

  /** What this answer does to the player's memory of the fact. `recovered`: taken back on another day, without help. */
  remember(run, { key }, right, elapsedMs) {
    const { facts, form } = this.player;
    const before = facts[key];
    const today = this.day();
    const { topic, text, options, trap } = this.byKey.get(key);
    const { helped } = run;
    if (!before) { form[topic] = [...(form[topic] ?? []), right && !helped].slice(-10); this.today().learned += 1; }
    const rival = right ? null : rivalFor({ fact: before, trap, elapsedMs, words: `${text} ${options.join(' ')}`.split(/\s+/).length });
    const recovered = right && !helped && isDue(before, today);
    const now = learn(before, { right, helped, day: today, rival });
    facts[key] = now;
    const steel = recovered && now.known;
    // Paid at once: whoever leaves the run halfway keeps what they took back.
    if (recovered) this.today().recovered += 1;
    if (steel) { run.coins += COINS.steel; this.player.coins += COINS.steel; }
    run.log.push({ key, right, recovered });
    return { rival, recovered, steel, wins: now.wins, need: now.need };
  }

  moveOn(run) {
    if (run.type === 'line') { if (!run.yard.lanes[0].length) run.status = 'won'; } else {
      const now = run.lastStop ? run.status : standing(run.yard);
      if (now === 'won' || now === 'lost') run.status = now;
      if (now === 'last') this.lastChance(run);
    }
    if (run.status === 'active' && !run.lastStop) this.ready(run);
  }

  /** The question the player has just learned, one more time. */
  lastChance(run) {
    const { away, lanes } = run.yard;
    const held = away.at(-1)?.wagon ?? lanes.flat().find((w) => w.again);
    const key = held ? run.seats[held.id].key : run.log.find((a) => !a.right).key;
    run.lastStop = { id: 'last', topic: this.byKey.get(key).topic, double: false, chest: false, rival: held?.rival ?? null, again: true };
    this.seat(run, run.lastStop, key);
  }

  settleLastStop(run, right) {
    const { yard, lastStop } = run;
    run.status = right ? 'won' : 'lost';
    run.yard = { ...yard, step: yard.step + 1, saved: right, ...(right && { order: yard.order.map((s) => ({ ...s, full: true })), train: [...yard.train, { topic: lastStop.topic, gold: false }] }) };
  }

  async inspect(runId, choice) {
    const run = this.find(runId);
    if (!this.visitNow(run)) throw new GameError('not_allowed', 'Don Soleno ya se fue.');
    const right = run.visit.options.indexOf(run.visit.right);
    const coins = choice === right ? COINS.inspector : 0;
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
      big, heard, used: run.used, rank: (key) => (facts[key]?.rival ? 0 : facts[key] ? 1 : 2),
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
    const station = this.eased(STATIONS[run.number - 1]);
    Object.assign(run, { right, wrong });
    run.status = (station.type === 'rocks' ? wrong < station.picks : right >= station.goal) ? 'won' : 'lost';
    return this.net({ result: this.settle(run) });
  }

  async abandon(runId) {
    const run = this.find(runId);
    if (run.status === 'active' && run.kind !== 'daily') run.status = 'abandoned';
    return this.net({ profile: this.profile() });
  }

  starsOf(run) {
    if (run.status !== 'won' || run.kind !== 'level') return 0;
    const { type, marks } = stationAt(run.number);
    if (type === 'yard') return starsFor(run.yard);
    if (type === 'boss' || type === 'rocks') return Math.max(1, 3 - run.wrong);
    return 1 + marks.filter((m) => run.right >= m).length;
  }

  settle(run) {
    if (run.result) return run.result;
    const p = this.player;
    const today = this.today();
    const won = run.status === 'won';
    const stars = this.starsOf(run);
    const before = p.levels[run.number]?.stars ?? 0;
    const firstWin = won && run.kind === 'level' && !before;
    let coins = 0;
    if (run.kind === 'level') {
      const wrong = [...new Set((run.log ?? []).filter((a) => !a.right).map((a) => a.key))];
      if (won) {
        coins += (firstWin ? (run.type === 'boss' ? COINS.boss : COINS.arrive) : 0) + Math.max(0, stars - before) * COINS.star;
        p.levels[run.number] = { stars: Math.max(stars, before) };
        p.gold += run.gold ?? 0;
      } else p.levels[run.number] = { stars: before, tries: (p.levels[run.number]?.tries ?? 0) + 1, missed: wrong.slice(-3) };
    }
    const five = run.kind === 'daily' || run.kind === 'duel';
    const points = five ? pointsOf(run.marks, run.doubleAt) : null;
    const keys = (run.log ?? []).map((a) => a.key);
    const line = five ? { day: run.versus?.day ?? run.day, marks: run.marks, doubleAt: run.doubleAt, points, best: DAILY.points, topics: keys.map((key) => this.byKey.get(key).topic) } : null;
    if (line) line.dare = packLine(line, keys);
    if (run.kind === 'daily') p.daily = { day: run.day, result: line };
    p.coins += coins;
    if (!p.days.includes(this.day())) p.days = [...p.days, this.day()].slice(-400);
    const facts = this.takeaways(run);
    const recovered = facts.filter((f) => f.recovered).length;
    if (run.kind !== 'one') p.lastKind = run.kind;
    const counts = five || firstWin || (run.kind === 'rematch' && run.marks.length >= MANY);
    if (counts) today.rides += 1;
    if (today.rides >= DAY_GOAL && p.teaser?.day !== this.day()) p.teaser = this.promise();

    run.result = {
      kind: run.kind, type: run.type, won, stars, saved: Boolean(run.yard?.saved), coins: coins + (run.coins ?? 0), firstWin, gold: run.gold ?? 0, coal: run.yard?.coal ?? 0,
      short: run.yard && !won ? missing(run.yard) : 0, open: run.yard && !won ? [...new Set(run.yard.order.filter((slot) => !slot.full).map((slot) => slot.kind))] : [], right: run.right ?? run.marks.filter(Boolean).length, wrong: run.wrong ?? run.marks.filter((m) => !m).length,
      marks: run.marks ?? [], day: run.day, ...line, versus: run.versus ?? null, facts, recovered, gift: won || run.kind !== 'level' ? 0 : this.gift(run.number), dayMet: counts && today.rides === DAY_GOAL, closing: counts && today.rides === DAY_LIMIT,
      next: won && run.kind === 'level' ? run.number + 1 : null, profile: this.profile(),
    };
    return run.result;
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
      const { rival, steelDay } = this.player.facts[key];
      return { topic, text, right: options[0], why, ...f, steel: f.recovered && steelDay === this.day(), rival, dare: packOne(key) };
    }).sort((a, b) => Number(b.missed) - Number(a.missed));
  }

  /** A question for tomorrow, of a topic that waits at the front of the next yard. */
  promise() {
    const yard = STATIONS.slice(this.current() - 1).find((s) => s.type === 'yard') ?? stationAt(Math.max(this.current(), STATIONS.length + 1));
    const topics = yard.lanes.map((lane) => TOPICS[lane[0]]);
    const pool = this.bank.filter((q) => topics.includes(q.topic) && !this.player.facts[q.key] && q.difficulty >= 2 && q.difficulty <= 3);
    return pool.length ? { key: pick(pool, this.random).key, day: this.day() } : null;
  }
}
