import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';
import { RideScene } from '../js/scene/ride.js';

let frames;
let ride;
/** The browser runs the next frame and says when it was due. */
const frame = (due) => frames.shift()(due);

beforeEach(() => {
  frames = [];
  globalThis.requestAnimationFrame = (run) => frames.push(run);
  globalThis.cancelAnimationFrame = () => { frames = []; };
  ride = new RideScene({ getContext: () => null }, {});
  Object.assign(ride, { w: 390, h: 250, rail: 204, draw() {} });
  ride.setCombo(1);
});

test('a first frame that was due before the start does not turn the time back', () => {
  ride.start();
  frame(performance.now() - 900);
  assert.deepEqual([ride.flash, ride.shake, ride.speed, ride.distance], [0, 0, 0, 0]);
});

test('from there on the train gets going, also after it was stopped', () => {
  for (const due of [performance.now() - 900, performance.now() - 300]) {
    ride.start();
    const before = ride.distance;
    for (let i = 0; i < 60; i += 1) frame(due + i * 16);
    assert.ok(ride.distance > before && ride.distance - before < 160, `${before} -> ${ride.distance}`);
    assert.deepEqual([ride.flash, ride.shake], [0, 0]);
    ride.stop();
  }
});
