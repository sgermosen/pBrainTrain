import assert from 'node:assert/strict';
import { test } from 'node:test';
import { shareText, strip } from '../js/ui/share.js';

test('the shared train shows every wagon, and the double one takes two places', () => {
  assert.equal(strip({ marks: [true, true, false, true, true], doubleAt: 1 }), '🚂🟩🟨🟨⬛🟩🟩');
  assert.equal(strip({ marks: [false, true], doubleAt: 0 }), '🚂⬛⬛🟩');
  const text = shareText({ day: 20810, marks: [true, true, false, true, true], doubleAt: 1, points: 5, best: 6 }, 'https://example.org/d');
  assert.deepEqual(text.split('\n'), ['Expreso del día · 23 de diciembre', '🚂🟩🟨🟨⬛🟩🟩 5/6', '¿Cuántos vagones traes tú?', 'https://example.org/d']);
  assert.doesNotMatch(text, /punto/);
});
