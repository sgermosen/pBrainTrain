import assert from 'node:assert/strict';
import { test } from 'node:test';
import { RushScreen } from '../js/ui/rush-screen.js';

test('the clock of a ride stands still while nobody looks', () => {
  let away = false;
  const ride = Object.assign(Object.create(RushScreen.prototype), { left: 60_000, clock: { textContent: '60', classList: { add() {} } }, deps: { away: () => away, sound: { tick() {} } } });
  const pass = (ms) => { ride.last = performance.now() - ms; ride.tick(); return Math.round(ride.left / 1000); };
  assert.equal(pass(3000), 57);
  away = true;
  assert.equal(pass(20_000), 57, 'the app is behind another one, or one of its own pages covers the game');
  away = false;
  assert.equal(pass(2000), 55);
});
