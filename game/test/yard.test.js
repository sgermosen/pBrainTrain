import assert from 'node:assert/strict';
import { test } from 'node:test';
import { seeded } from '../js/core/random.js';
import { chain, coalAtBest, inReach, isComplete, isFree, missing, openYard, perfectRun, shunt, standing, starsFor, take, wagonOf } from '../js/core/yard.js';

const yard = (over = {}) => openYard({ lanes: ['M M M S', 'S D S', 'W M D'], coal: 7, spare: 2, need: { musica: 3, any: 2 }, ...over });
const fronts = (state) => state.lanes.map((lane) => lane[0]?.topic);

test('a question burns one coal, right or wrong', () => {
  assert.equal(take(yard(), 0, true).coal, 6);
  assert.equal(take(yard(), 0, false).coal, 6);
});

test('the order takes a wagon for its topic first, then for a free slot', () => {
  let state = take(yard(), 1, true); // sabor has no slot of its own
  assert.deepEqual(state.order.map((s) => s.full), [false, false, false, true, false]);
  state = take(state, 0, true);
  assert.deepEqual(state.order.map((s) => s.full), [true, false, false, true, false]);
});

test('three of a topic in a row melt into gold and give a coal back', () => {
  let state = yard();
  for (let i = 0; i < 3; i++) state = take(state, 0, true);
  assert.equal(state.coal, 7 - 3 + 1);
  assert.deepEqual(state.train, [{ topic: 'musica', gold: true }]);
  assert.equal(chain(state.train), 0);
});

test('a miss in between does not break the row, another topic does', () => {
  let state = take(take(yard({ lanes: ['M M M M', 'S S S', 'W W W'] }), 0, true), 1, false);
  state = take(take(state, 0, true), 0, true);
  assert.equal(state.train.filter((w) => w.gold).length, 1);
  let mixed = take(take(yard(), 0, true), 1, true);
  mixed = take(take(mixed, 0, true), 0, true);
  assert.equal(mixed.train.filter((w) => w.gold).length, 0);
});

test('a double wagon counts as two for the order and for gold', () => {
  const state = take(take(yard({ lanes: ['M2 S S', 'M S S', 'S S S'] }), 0, true), 1, true);
  assert.equal(state.train.length, 1);
  assert.equal(state.train[0].gold, true);
  assert.equal(state.order.filter((s) => s.full).length, 3);
  assert.equal(state.coal, 6);
});

test('a missed wagon comes back to the front of its siding after exactly two other questions, for its full value', () => {
  let state = take(yard(), 0, false, { rival: 'prisa' });
  const lost = state.away[0].wagon.id;
  assert.equal(state.away[0].turns, 2);
  state = take(state, 1, true);
  assert.notEqual(state.lanes[0][0].id, lost);
  state = take(state, 2, true);
  assert.equal(state.lanes[0][0].id, lost);
  assert.equal(state.lanes[0][0].rival, 'prisa');
  assert.equal(state.away.length, 0);
  const before = state.order.filter((s) => s.full).length;
  assert.equal(take(state, 0, true).order.filter((s) => s.full).length, before + 1);
});

test('a wagon taken back from a rival burns no coal and fits anywhere, only when it is right', () => {
  const debt = yard({ need: { musica: 1 } });
  Object.assign(debt.lanes[1][0], { free: true, wild: true });
  const won = take(debt, 1, true);
  assert.deepEqual([won.coal, standing(won)], [7, 'won'], 'sabor has filled the place of musica');
  const lost = take(debt, 1, false);
  assert.equal(lost.coal, 6);
  assert.deepEqual([lost.away[0].wagon.free, lost.away[0].wagon.wild], [false, false]);
});

test('a wagon that comes back takes its place, or burns no coal when nobody needs it any more: missing it first is never better', () => {
  /** The first Música is missed, the second takes a place, and the missed one is back. */
  const back = (need) => take(take(take(yard({ lanes: ['M S', 'M S', 'W W'], need }), 0, false), 1, true), 2, true);
  const needed = back({ musica: 2, deporte: 1 });
  assert.deepEqual([needed.lanes[0][0].again, isFree(needed, needed.lanes[0][0]), take(needed, 0, true).coal], [true, false, needed.coal - 1]);
  const idle = back({ musica: 1, deporte: 1 });
  assert.deepEqual([isFree(idle, idle.lanes[0][0]), take(idle, 0, true).coal, take(idle, 0, false).coal], [true, idle.coal, idle.coal - 1], 'only when it is right');
  assert.deepEqual(take(idle, 0, true).order, idle.order);
  const straight = take(take(yard({ lanes: ['M S', 'M S', 'W W'], need: { musica: 1, deporte: 1 } }), 0, true), 1, true);
  assert.ok(straight.coal > take(idle, 0, true).coal && !isFree(straight, straight.lanes[2][0]), 'a wagon that was never missed burns its coal');
});

test('chests are dug out from behind', () => {
  let state = openYard({ lanes: ['S Mg', 'D Sg', 'W W'], coal: 8, spare: 2, need: { chest: 2 } });
  assert.equal(missing(state), 2);
  for (const lane of [0, 0, 1, 1]) state = take(state, lane, true);
  assert.equal(standing(state), 'won');
});

test('the last chance needs one single piece missing, no coal and something missed', () => {
  const short = openYard({ lanes: ['M M M M', 'S S S', 'W W W'], coal: 3, spare: 1, need: { any: 3 } });
  let state = take(take(take(short, 0, true), 1, true), 2, false);
  assert.equal(standing(state), 'last');
  assert.equal(standing({ ...state, saved: true }), 'lost');
  state = take(take(take(short, 0, true), 1, false), 2, false);
  assert.equal(standing(state), 'lost');
  const careless = openYard({ lanes: ['S S S', 'S S S', 'M M M'], coal: 2, spare: 1, need: { musica: 3 } });
  assert.equal(standing(take(take(careless, 0, true), 2, true)), 'lost', 'choosing badly earns no second chance');
});

test('stars follow the coal that is left', () => {
  assert.deepEqual([3, 2, 1, 0].map((coal) => starsFor({ coal, spare: 2 })), [3, 3, 2, 1]);
  assert.deepEqual([1, 0].map((coal) => starsFor({ coal, spare: 1 })), [3, 2]);
  assert.equal(starsFor({ coal: 5, spare: 2, saved: true }), 1);
});

test('the shunt sends the front wagon to the end and costs nothing', () => {
  const state = shunt(yard(), 1);
  assert.deepEqual(fronts(state), ['musica', 'deporte', 'mundo']);
  assert.equal(state.coal, 7);
  assert.equal(state.lanes[1].at(-1).topic, 'sabor');
});

test('sidings are refilled up to three wagons', () => {
  const refill = (id) => ({ id, topic: 'deporte', double: false, chest: false });
  let state = yard({ lanes: ['M M M', 'S S S', 'W W W'] });
  for (let i = 0; i < 3; i++) state = take(state, 0, true, { refill });
  assert.equal(state.lanes[0].length, 3);
  assert.equal(new Set(state.lanes.flat().map((w) => w.id)).size, 9);
});

test('playing never changes the state it was given', () => {
  const state = yard();
  const copy = structuredClone(state);
  take(state, 0, true);
  take(state, 0, false);
  shunt(state, 0);
  assert.deepEqual(state, copy);
});

test('a flawless run uses gold when it can', () => {
  assert.equal(perfectRun({ lanes: ['M M S', 'M S', 'S'], spare: 0, need: { musica: 3, any: 2 } }), 5);
  assert.equal(perfectRun({ lanes: ['D2 D', 'S S', 'W W'], spare: 0, need: { deporte: 3 } }), 2);
});

test('the coal at best counts doubles, chests and the coal of the gold, and only what is in sight', () => {
  const left = (over) => coalAtBest(yard(over));
  assert.equal(left({ lanes: ['S', 'M', 'W'], need: { any: 3 }, coal: 3 }), 0);
  assert.equal(left({ lanes: ['S', 'M', 'W'], need: { any: 3 }, coal: 4 }), 1);
  assert.equal(left({ lanes: ['S2', 'M', 'W'], need: { any: 3 }, coal: 3 }), 1, 'a double is two');
  assert.equal(left({ lanes: ['S S S', 'M', 'W'], need: { any: 3 }, coal: 3 }), 1, 'the gold gives one back');
  assert.equal(left({ lanes: ['D Wg', 'M', 'S'], need: { mundo: 1, chest: 1 }, coal: 2 }), 0, 'the chest rides in what is asked for');
  assert.equal(left({ lanes: ['S S S W', 'M', 'D'], need: { mundo: 1 }, coal: 9 }), null, 'the fourth wagon cannot be seen');
  assert.equal(left({ lanes: ['S', 'M', 'W'], need: { any: 3 }, coal: 2 }), null);
  const missed = take(yard({ lanes: ['S2 M W', 'D', 'P'], need: { any: 4 }, coal: 4 }), 0, false);
  assert.equal(coalAtBest(missed), 0, 'the double that was missed comes back in time');
  assert.equal(coalAtBest({ ...missed, away: [] }), null);
});

test('the coal at best is what playing every way out would give', () => {
  /** Every way to go on without a miss, one wagon at a time and with the real rules. */
  const played = (state) => state.lanes.reduce((best, lane, i) => {
    if (!lane.length) return best;
    const after = take(state, i, true);
    const left = isComplete(after) ? after.coal : after.coal > 0 ? played(after) : null;
    return left === null ? best : Math.max(best ?? 0, left);
  }, null);
  const needs = [{ musica: 3, any: 1 }, { sabor: 2, musica: 1, gold: 1 }, { chest: 1, gold: 1 }, { musica: 3, sabor: 1 }, { any: 4, gold: 1 }];
  const marks = ['', '', '', '2', 'g'];
  let found = 0;
  for (let seed = 1; seed <= 60; seed++) {
    const chance = seeded(seed);
    const any = (list) => list[Math.floor(chance() * list.length)];
    const code = () => any(['S', 'M', 'M', 'W']) + any(marks);
    let state = openYard({ lanes: [0, 1, 2].map(() => `${code()} ${code()} ${code()}`), coal: 4 + (seed % 2), spare: 2, need: needs[seed % needs.length] });
    if (seed % 3 === 0) Object.assign(state.lanes[0][0], { free: true, wild: true });
    for (let step = 0; step < 3 && standing(state) === 'on'; step++) {
      const best = coalAtBest(state);
      assert.equal(best, played(state), `seed ${seed}, step ${step}`);
      found += Number(best !== null);
      state = take(state, Math.floor(chance() * 3), chance() < 0.6, { refill: (id) => wagonOf(code(), id) });
    }
  }
  assert.ok(found > 40, `${found} that can be finished`);
});

test('nobody is told that it is over while luck could still save the ride', () => {
  const plain = (over) => inReach({ ...yard({ lanes: ['S M W', 'M S W', 'W S M'], need: { any: 5 } }), ...over });
  assert.equal(plain({ coal: 5 }), true);
  assert.equal(plain({ coal: 4 }), true, 'three in a row give one coal back');
  assert.equal(plain({ coal: 3 }), false);
  assert.equal(plain({ coal: 3, missed: 1 }), true, 'the last chance loads the fifth');
  assert.equal(plain({ coal: 3, missed: 1, saved: true }), false);
  // Whatever the real yard manages to win was in reach at every step.
  const random = (() => { let n = 11; return () => { n = (n * 16807) % 2147483647; return n / 2147483647; }; })();
  let won = 0;
  for (let ride = 0; ride < 400; ride++) {
    let state = yard({ lanes: ['M2 S D', 'S D2 M', 'D M S'], coal: 5, need: { musica: 3, any: 3 } });
    const seen = [];
    let id = 100;
    while (standing(state) === 'on') {
      seen.push(inReach(state, 2));
      const lane = Math.floor(random() * 3);
      state = take(state, lane, random() < 0.8, { refill: () => ({ id: id++, topic: ['musica', 'sabor', 'deporte'][Math.floor(random() * 3)], double: random() < 0.2, chest: false }) });
    }
    if (standing(state) === 'lost') continue;
    won += 1;
    assert.ok(seen.every(Boolean));
  }
  assert.ok(won > 40, String(won));
});

test('a chest rides with another piece: one question may load both', () => {
  const chests = (over) => inReach({ ...yard({ lanes: ['Mg S D', 'S Mg D', 'D S M'], need: { musica: 2, chest: 2 } }), ...over });
  assert.equal(chests({ coal: 2 }), true);
  assert.equal(chests({ coal: 1 }), false);
  assert.equal(chests({ coal: 1, missed: 1 }), false, 'the last chance loads one piece, not a wagon and its chest');
  const random = seeded(8);
  let won = 0;
  for (let ride = 0; ride < 400; ride++) {
    let state = yard({ lanes: ['M Sg D', 'S D Mg', 'Dg M S'], coal: 5, need: { musica: 2, sabor: 1, chest: 2 } });
    const seen = [];
    let id = 100;
    while (standing(state) === 'on') {
      seen.push(inReach(state));
      const { order } = state;
      const useful = [0, 1, 2].filter((lane) => order.some((slot) => !slot.full && (slot.kind === state.lanes[lane][0].topic || (slot.kind === 'chest' && state.lanes[lane][0].chest))));
      const lane = useful.length ? useful[Math.floor(random() * useful.length)] : Math.floor(random() * 3);
      state = take(state, lane, random() < 0.8, { refill: () => ({ id: id++, topic: ['musica', 'sabor', 'deporte'][Math.floor(random() * 3)], double: false, chest: random() < 0.3 }) });
    }
    if (standing(state) === 'lost') continue;
    won += 1;
    assert.ok(seen.every(Boolean), `ride ${ride}`);
  }
  assert.ok(won > 40, String(won));
});
