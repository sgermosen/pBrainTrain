import assert from 'node:assert/strict';
import { test } from 'node:test';
import { seeded } from '../js/core/random.js';
import { pairsFor, rocksFor, tillFor } from '../js/engine/arcade.js';
import { PAIRS, ROCKS } from '../js/engine/content.js';

const SEEDS = Array.from({ length: 60 }, (_, i) => i + 1);
const EACH = 7;

test('every round of comparisons climbs from the evident to the close, without repeating a pair', () => {
  for (const seed of SEEDS) {
    const list = pairsFor(PAIRS, seeded(seed), { rounds: PAIRS.length, each: EACH });
    assert.equal(list.length, PAIRS.length * EACH);
    for (let start = 0; start < list.length; start += EACH) {
      const round = list.slice(start, start + EACH);
      const table = PAIRS.find(({ ask, rows }) => ask === round[0].ask && round.every(({ options }) => options.every((name) => rows.some(([n]) => n === name))));
      assert.ok(table, round[0].ask);
      const value = (name) => table.rows.find(([n]) => n === name)[1];
      const wide = round.map(({ options: [a, b] }) => (table.gap ? Math.max(value(a), value(b)) / Math.min(value(a), value(b)) : Math.abs(value(a) - value(b))));
      assert.ok(wide.every((w, i) => !i || w <= wide[i - 1]), `${table.key} does not climb: ${wide}`);
      assert.ok(wide.every((w) => w >= (table.gap ?? table.apart)), `${table.key} has a pair that somebody could argue with`);
      assert.equal(new Set(round.map(({ options }) => [...options].sort().join())).size, EACH, `${table.key} repeats a pair`);
      const times = new Map();
      round.flatMap(({ options }) => options).forEach((name) => times.set(name, (times.get(name) ?? 0) + 1));
      assert.ok(Math.max(...times.values()) <= 3, `${table.key} is about one thing: ${JSON.stringify([...times])}`);
      for (const { options, right, notes } of round) {
        const [a, b] = options.map(value);
        assert.equal(right, (table.least ? a < b : a > b) ? 0 : 1);
        assert.ok(notes.every((note) => note && !/undefined|NaN|null/.test(note)), notes.join());
      }
    }
  }
});

test('a landslide always has four rocks to break and a reason on the ones to leave', () => {
  for (const seed of SEEDS) {
    for (const [wave, { ask, rocks }] of rocksFor(ROCKS, seeded(seed), 3).entries()) {
      assert.equal(rocks.filter((r) => r.hit).length, 4, ask);
      assert.equal(rocks.filter((r) => !r.hit).length, wave ? 3 : 2, ask);
      assert.equal(new Set(rocks.map((r) => r.text)).size, rocks.length, ask);
      assert.ok(rocks.every((r) => r.hit || r.note), ask);
    }
  }
});

test('the till never shows two equal prices nor one that is free', () => {
  for (const seed of SEEDS) {
    for (const { text, options, right } of tillFor(seeded(seed))) {
      assert.equal(new Set(options).size, 3, text);
      assert.ok(options.every((price) => /^\$[1-9]\d*$/.test(price)), `${text} ${options}`);
      assert.ok(right >= 0 && right < 3, text);
    }
  }
});
