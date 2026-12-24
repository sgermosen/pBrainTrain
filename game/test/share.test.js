import assert from 'node:assert/strict';
import { test } from 'node:test';
import { oneText, shareText, strip } from '../js/ui/share.js';

const line = { day: 20810, marks: [true, true, false, true, true], doubleAt: 1, points: 5, best: 6, versus: null, dare: 'reto=x' };

test('the shared train shows every wagon, and the double one takes two places', () => {
  assert.equal(strip(line), '🚂🟩🟨🟨⬛🟩🟩');
  assert.equal(strip({ marks: [false, true], doubleAt: 0 }), '🚂⬛⬛🟩');
  assert.deepEqual(shareText(line, 'https://example.org/jugar').split('\n'), ['BrainTrain · Expreso del 23 de diciembre', '🚂🟩🟨🟨⬛🟩🟩 5/6', '¿Cuántos vagones traes tú?', 'https://example.org/jugar#reto=x']);
  assert.ok(!shareText(line, null).includes('http'), 'without a page there is no link');
});

test('the answer to a challenge says who won', () => {
  const said = (points, theirs) => shareText({ ...line, points, versus: { points: theirs } }).split('\n')[2];
  assert.match(said(6, 5), /^Te gané 6 a 5/);
  assert.match(said(5, 5), /^Empatamos a 5/);
  assert.match(said(4, 5), /^Me ganaste 5 a 4/);
});

test('one question travels without its answer', () => {
  const text = oneText({ text: '¿En qué país está?', right: 'México', dare: 'esta=ab12', missed: true }, 'https://example.org/jugar');
  assert.equal(text, 'BrainTrain · Esta me ganó:\n«¿En qué país está?»\n¿Tú la sabes?\nhttps://example.org/jugar#esta=ab12');
});
