import assert from 'node:assert/strict';
import { test } from 'node:test';
import { isDue, learn, lose, meet, rivalFor, slip, win } from '../js/core/memory.js';

const slow = { elapsedMs: 9000, words: 20 };

test('each way of failing has its rival', () => {
  assert.equal(rivalFor({ fact: meet(3), ...slow }), 'olvido');
  assert.equal(rivalFor({ elapsedMs: 900, words: 20 }), 'prisa');
  assert.equal(rivalFor({ trap: 'myth', ...slow }), 'embuste');
  assert.equal(rivalFor({ trap: 'trick', ...slow }), 'despiste');
  assert.equal(rivalFor(slow), 'laguna');
});

test('a question already seen may be answered twice as fast', () => {
  const quick = { elapsedMs: 1700, words: 20 };
  assert.equal(rivalFor(quick), 'prisa');
  assert.equal(rivalFor({ ...quick, fact: lose(1, 'laguna') }), 'laguna');
});

test('two wins on different days, the last a week after the miss, turn it into steel', () => {
  let fact = lose(10, 'laguna');
  assert.equal(isDue(fact, 10), false);
  assert.equal(win(fact, 10), fact, 'the same day it only repairs the ride');
  assert.equal(isDue(fact, 11), true);
  fact = win(fact, 11);
  assert.deepEqual([fact.wins, fact.dueDay, fact.steelDay], [1, 17, null]);
  assert.equal(win(fact, 13), fact, 'too early to count');
  fact = win(fact, 17);
  assert.deepEqual([fact.steelDay, fact.rival, fact.known], [17, null, true]);
});

test('coming back late still counts as the week', () => {
  const fact = win(win(lose(10, 'laguna'), 30), 32);
  assert.equal(fact.steelDay, 32);
});

test('what everybody repeats takes three wins', () => {
  let fact = lose(0, 'embuste');
  for (const day of [1, 3]) fact = win(fact, day);
  assert.deepEqual([fact.wins, fact.dueDay, fact.steelDay], [2, 7, null]);
  assert.equal(win(fact, 7).steelDay, 7);
});

test('what is missed before its day keeps its wins and comes back tomorrow', () => {
  const won = learn(lose(1, 'laguna'), { right: true, day: 2 });
  assert.deepEqual([won.wins, won.dueDay], [1, 8]);
  const missed = learn(won, { right: false, day: 4, rival: 'prisa' });
  assert.deepEqual([missed.wins, missed.dueDay, missed.rival], [1, 5, 'prisa']);
  const again = learn(missed, { right: true, day: 5 });
  assert.deepEqual([again.wins, again.dueDay, again.known], [1, 8, false], 'the week still counts');
  assert.equal(learn(again, { right: true, day: 8 }).known, true);
});

test('losing a rematch takes one win away and never more', () => {
  let fact = win(lose(10, 'laguna'), 11);
  fact = slip(fact, 17, 'prisa');
  assert.deepEqual([fact.wins, fact.dueDay, fact.rival], [0, 18, 'prisa']);
  assert.equal(slip(fact, 18, 'prisa').wins, 0);
});
