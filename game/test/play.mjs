// Plays the game from the engine, without a page, and reads what it says.
import assert from 'node:assert/strict';
import { Game } from '../js/engine/game.js';
import { STATIONS } from '../js/engine/world.js';

const NOON = new Date(2026, 11, 23, 12).getTime();
/** Good for a number in its own box, never inside a sentence. */
const ZERO = /\b0\b(?! de \d)/;
const WRONG = [
  /null|undefined|NaN|\[object|\{|\}/,
  /\b1 (vagones|estrellas|cofres|aciertos|fallos|preguntas|clientes|pasos|días|monedas|veces|turnos|parejas|descuidos)\b/i,
  /\b([2-9]|\d\d) (vagón|estrella|cofre|acierto|fallo|pregunta|cliente|paso|día|moneda|vez|turno|pareja|descuido)\b/i,
  /\b(faltan|faltaron|sobraron|quedan) (el|la|un|una|uno|1)\b(?![^.]* y )/i,
  /\b(falta|faltó|sobró|queda) ([2-9]|los|las)\b/i,
  /  | \.|\.\.(?!\.)|,,/,
];
export const said = new Map();
export function read(text, where, { zero = false } = {}) {
  for (const wrong of zero ? WRONG : [...WRONG, ZERO]) assert.doesNotMatch(text, wrong, `${where}: ${text}`);
  said.set(where, (said.get(where) ?? new Set()).add(text));
}

export function player(seed, stations = STATIONS.length) {
  const clock = { at: NOON };
  const api = new Game({ seed, now: () => clock.at });
  for (let n = 1; n <= stations; n++) api.player.levels[n] = { stars: 1 };
  return { api, later: (days) => { clock.at += days * 24 * 60 * 60 * 1000; } };
}

/** Plays any kind of ride to its end, any siding and right as often as `chance`: 0 always loses, 1 never misses. `look` sees every state on the way, and the answer that led there. */
export async function ride(api, what, random, chance, look = () => {}) {
  const run = await api.start(what);
  if (run.rounds) {
    const [right, wrong] = [0, 1].includes(chance) ? [20 * chance, 4 * (1 - chance)] : [Math.floor(random() * 20), Math.floor(random() * 5)];
    return { run, state: run.state, result: (await api.finish(run.runId, { right, wrong })).result };
  }
  let { state } = run;
  let last;
  while (state.status === 'active') {
    look(state, run, last);
    const { said: claims, big, seats, lastStop } = api.find(run.runId);
    const right = random() < chance;
    if (run.type === 'boss') {
      const answer = big ? claims.findIndex((c) => c.lie) : claims[0].lie ? 0 : 1;
      last = await api.judge(run.runId, state.step, right ? answer : (answer + 1) % (big ? 4 : 2));
    } else {
      const open = state.lanes.flatMap((lane, i) => (lane.length ? [i] : []));
      const lane = lastStop ? -1 : open[Math.floor(random() * open.length)];
      const answer = seats[(state.lastStop ?? state.lanes[lane][0]).id].order.indexOf(0);
      last = await api.answer(run.runId, { step: state.step, lane, option: right ? answer : (answer + 1) % 4, elapsedMs: random() < 0.2 ? 700 : 9000 });
      if (last.steel) assert.ok(last.since >= 7, `steel after ${last.since} days`);
    }
    state = last.state;
  }
  return { run, state, result: last.result };
}
