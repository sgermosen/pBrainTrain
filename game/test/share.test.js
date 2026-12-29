import assert from 'node:assert/strict';
import { test } from 'node:test';
import { diaryText } from '../js/ui/diary.js';
import { oneText, shareText, STORE, strip } from '../js/ui/share.js';

const line = { day: 20810, marks: [true, true, false, true, true], doubleAt: 1, points: 5, best: 6, versus: null, dare: 'reto-x' };

test('the shared train shows every wagon, and the double one takes two places', () => {
  assert.equal(strip(line), '🚂🟩🟨🟨⬛🟩🟩');
  assert.equal(strip({ marks: [false, true], doubleAt: 0 }), '🚂⬛⬛🟩');
  assert.deepEqual(shareText(line, 'https://example.org/jugar').split('\n'), ['Chispas Mentales', 'Expreso del 23 de diciembre', '🚂🟩🟨🟨⬛🟩🟩 5/6', '¿Cuántos vagones traes tú?', 'https://example.org/jugar#reto-x']);
  assert.equal(shareText(line, null).split('\n').at(-1), STORE, 'without a page of its own, the game in the store');
});

test('the answer to a challenge says who won', () => {
  const said = (points, theirs) => shareText({ ...line, points, versus: { points: theirs } }).split('\n')[3];
  assert.match(said(6, 5), /^Te gané 6 a 5/);
  assert.match(said(5, 5), /^Empatamos a 5/);
  assert.match(said(4, 5), /^Me ganaste 5 a 4/);
});

test('one question travels without its answer', () => {
  const text = oneText({ text: '¿En qué país está?', right: 'México', dare: 'esta-ab12', missed: true }, 'https://example.org/jugar');
  assert.equal(text, 'Chispas Mentales\nEsta me ganó:\n«¿En qué país está?»\n¿Tú la sabes?\nhttps://example.org/jugar#esta-ab12');
  assert.equal(oneText({ text: '¿En qué país está?', dare: 'esta-ab12', missed: true }, null).split('\n').at(-1), STORE);
});

test('the diary of a test tells each day in one line', () => {
  const ride = (day, kind, rest = {}) => ({ day, kind, number: 0, won: true, stars: 0, right: 0, wrong: 0, seconds: 80, ...rest });
  const trips = [
    ride(20810, 'level', { number: 1, stars: 3 }), ride(20810, 'level', { number: 3, won: false }), ride(20810, 'daily', { right: 4, wrong: 1 }),
    ride(20812, 'promise', { right: 1 }), ride(20812, 'later', { seconds: 0 }), ride(20812, 'rematch', { right: 1, wrong: 4 }),
  ];
  assert.equal(diaryText({ trips, current: 3, stations: 12, profile: { steel: 1, held: 5 }, skipped: 0 }), [
    'Chispas Mentales · mi prueba',
    '23 de diciembre, 4 min: 1 ★★★ · 3 ✗ · expreso 4/5',
    '25 de diciembre, 3 min: promesa ✓ · revancha: ahora no · revancha 1/5',
    'Voy por la estación 3 de 12. De acero: 1. Me deben: 5.',
  ].join('\n'));
  assert.match(diaryText({ trips: [], current: 1, stations: 12, profile: { steel: 0, held: 0 }, skipped: 2 }), /\(Adelanté 2 días\.\)$/);
});
