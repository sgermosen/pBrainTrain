import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Game } from '../../../game/js/engine/game.js';
import { asIfToday, lost, player } from '../lib/progress.mjs';

const DATE = '2031-05-17';
const now = () => new Date(`${DATE}T15:00:00`).getTime();
/** The game of now opens a progress and saves it again. */
async function open(progress) {
  let saved = null;
  const game = new Game({ now, store: { load: () => JSON.stringify(progress), save: (text) => { saved = text; }, aside: () => assert.fail('the game could not open it') } });
  const journey = await game.journey();
  return { journey, saved: JSON.parse(saved) };
}

test('what the first version left opens whole in the game of now', async () => {
  const before = asIfToday(player(), DATE);
  const { journey, saved } = await open(before);
  assert.deepEqual(lost(before, saved), []);
  assert.equal(journey.profile.coins, 4321);
  assert.deepEqual(journey.levels.map(({ stars }) => stars).slice(0, 6), [2, 2, 3, 3, 1, 0]);
  assert.equal(journey.current, 6);
});

test('nothing comes up over the map, or the rehearsal would not see it', async () => {
  const { journey } = await open(asIfToday(player(), DATE));
  assert.equal(journey.active, null, 'a ride waits');
  assert.equal(journey.profile.today.back, false, 'the game greets who comes back');
  assert.deepEqual(journey.profile.unsaid, []);
});

test('it names what an update loses, and new fields and one more save are no loss', () => {
  const before = { coins: 5, levels: { 1: { stars: 3 } }, saves: 1 };
  assert.deepEqual(lost(before, { ...structuredClone(before), saves: 9, songs: [] }), []);
  assert.deepEqual(lost(before, { levels: { 1: { stars: 2 } }, saves: 9 }), ['coins', 'levels']);
});
