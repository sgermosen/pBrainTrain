import assert from 'node:assert/strict';
import { test } from 'node:test';
import { bagOf, replay } from '../dev/bots.mjs';
import { pick, seeded } from '../js/core/random.js';
import { missing, openYard, standing, take, wagonOf } from '../js/core/yard.js';
import { STATIONS } from '../js/engine/world.js';

const yards = STATIONS.filter((s) => s.type === 'yard');
const LETTER = Object.fromEntries('SMDWPICHV'.split('').map((letter) => [wagonOf(letter).topic, letter]));
const codeOf = ({ topic, double, chest }) => LETTER[topic] + (double ? '2' : '') + (chest ? 'g' : '');

test('the yard of the bots gives the same as the yard of the game', () => {
  const random = seeded(23);
  for (const board of yards) {
    for (let run = 0; run < 30; run++) {
      const moves = [], seen = [];
      for (let yard = openYard(board); standing(yard) === 'on';) {
        const lane = Math.floor(random() * yard.lanes.length), right = random() < 0.7, refill = pick(bagOf(board), random);
        yard = take(yard, lane, right, { refill: (id) => wagonOf(refill, id) });
        moves.push({ lane, right, refill });
        seen.push({ coal: yard.coal, left: missing(yard), lanes: yard.lanes.map((wagons) => wagons.map(codeOf).join(' ')) });
      }
      assert.deepEqual(replay(board, moves), seen);
    }
  }
});
