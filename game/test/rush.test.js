import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Clock } from '../js/ui/clock.js';

test('the clock of a ride stands still while nobody looks', () => {
  let away = false;
  const clock = Object.assign(Object.create(Clock.prototype), { left: 60_000, element: { textContent: '60', classList: { add() {} } }, stage: { deps: { away: () => away, sound: { tick() {} } } } });
  const pass = (ms, ticks = ms / 100) => { for (let i = 0; i < ticks; i++) { clock.last = performance.now() - ms / ticks; clock.tick(); } return Math.round(clock.left / 1000); };
  assert.equal(pass(3000), 57);
  away = true;
  assert.equal(pass(20_000), 57, 'the app is behind another one, or one of its own pages covers the game');
  away = false;
  assert.equal(pass(2000), 55);
  assert.equal(pass(60_000, 1), 54, 'a phone that stops the page does not say so: the first tick after it brings the whole absence');
});
