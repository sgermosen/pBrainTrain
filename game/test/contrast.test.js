import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { FLAVORS } from '../js/art/sprites.js';

const css = readFileSync(new URL('../css/app.css', import.meta.url), 'utf8');
const token = (name) => css.match(new RegExp(`--${name}: (#[0-9A-Fa-f]{6})`))[1];
const luminance = (hex) => {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
const ratio = (a, b) => { const [x, y] = [luminance(a), luminance(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05); };

test('body text reads well on every surface (4.5:1)', () => {
  const pairs = [['#FFFFFF', 'good'], ['#FFFFFF', 'ticket'], ['#FFFFFF', 'grape'], ['#FFFFFF', 'bad-d'], ['ink', 'paper'], ['ink-2', 'paper'], ['ink-2', 'grape-l'], ['grape-d', 'grape-l'], ['bad-d', 'bad-l'], ['good-d', 'paper'], ['locked', 'paper'], ['accent-d', 'paper']];
  for (const [text, surface] of pairs) {
    const value = ratio(text.startsWith('#') ? text : token(text), token(surface));
    assert.ok(value >= 4.5, `${text} on ${surface}: ${value.toFixed(2)}`);
  }
});

test('the name of each world of the cards reads well on the paper of its sheet', () => {
  const worlds = [...css.matchAll(/--back-d: (#[0-9A-Fa-f]{6})/g)].map(([, color]) => color);
  assert.equal(worlds.length, 4);
  for (const color of worlds) assert.ok(ratio(color, token('paper')) >= 4.5, `${color}: ${ratio(color, token('paper')).toFixed(2)}`);
});

test('big numbers read well (3:1)', () => {
  assert.ok(ratio('#FFFFFF', token('accent')) >= 3);
  assert.ok(ratio('#FFFFFF', token('bad')) >= 3);
});

test('the ten flavours carry dark text on their light tone and a white emblem on their dark one', () => {
  for (const [key, flavor] of Object.entries(FLAVORS)) {
    assert.ok(ratio(token('ink'), flavor.light) >= 4.5, `${key} light`);
    assert.ok(ratio('#FFFFFF', flavor.dark) >= 3, `${key} dark`);
  }
});
