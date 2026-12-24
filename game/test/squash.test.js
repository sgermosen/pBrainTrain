import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';
import { squash } from '../js/ui/squash.js';

globalThis.MouseEvent ??= class extends Event { constructor(type, { detail, clientX, clientY, ...init }) { super(type, init); Object.assign(this, { detail, clientX, clientY }); } };

let under;
let clicks;
let listeners;
let button;
const root = { addEventListener: (type, listener, options) => { listeners.push({ type, listener, first: Boolean(options?.capture) }); }, elementFromPoint: () => under };

let clock;

/** What the browser says, in its own order. A click that somebody stopped does not reach the button. @returns whether it reached it */
function hear(type, rest = {}) {
  const event = { type, target: button, pointerId: 1, pointerType: 'touch', timeStamp: 0, clientX: 40, clientY: 60, isTrusted: true, stopImmediatePropagation() { this.stopped = true; }, preventDefault() {}, ...rest };
  for (const first of [true, false]) for (const l of listeners) if (l.type === type && l.first === first && !event.stopped) l.listener(event);
  if (type === 'click' && !event.stopped) clicks.push(event);
  return !event.stopped;
}

/** A quick tap. @returns whether the button heard both the finger and the click */
function tap(timeStamp, rest = {}) {
  const down = hear('pointerdown', { timeStamp, ...rest });
  hear('pointerup', { timeStamp: timeStamp + 60, ...rest });
  return hear('click', { timeStamp: timeStamp + 60, detail: 1, ...rest }) && down;
}

function makeButton() {
  const el = { disabled: false, classList: { add() {}, remove() {} }, closest: () => (el.disabled ? null : el), dispatchEvent: (event) => { clicks.push(event); } };
  return el;
}

beforeEach(() => {
  [clicks, listeners] = [[], []];
  button = under = makeButton();
  clock = 0;
  squash(root, () => clock);
});

test('a quick finger is left to the browser', () => {
  hear('pointerdown');
  hear('pointerup', { timeStamp: 90 });
  assert.equal(clicks.length, 0);
  hear('click', { detail: 1 });
  assert.equal(clicks.length, 1);
});

test('a finger that stays presses the button too: Android calls it a long press and sends no click', () => {
  hear('pointerdown');
  hear('contextmenu');
  assert.equal(clicks.length, 0, 'not before the finger leaves');
  hear('pointerup', { timeStamp: 369, clientX: 44, clientY: 61 });
  assert.equal(clicks.length, 1);
  const { type, bubbles, detail, clientX, clientY } = clicks[0];
  assert.deepEqual([type, bubbles, detail, clientX, clientY], ['click', true, 1, 44, 61]);
});

test('also when the page was so slow that Android had given the touch up', () => {
  hear('pointerdown');
  hear('contextmenu');
  hear('pointercancel');
  hear('pointerup', { timeStamp: 426 });
  assert.equal(clicks.length, 1);
});

test('where nobody warns of a long press, the clock tells, and a late click does not count twice', () => {
  hear('pointerdown');
  hear('pointerup', { timeStamp: 900 });
  assert.equal(clicks.length, 1);
  hear('click', { detail: 1 });
  assert.equal(clicks.length, 1);
  hear('pointerdown', { timeStamp: 3000 });
  hear('pointerup', { timeStamp: 3080 });
  hear('click', { detail: 1 });
  assert.equal(clicks.length, 2);
});

test('a key works right after a slow finger', () => {
  hear('pointerdown');
  hear('pointerup', { timeStamp: 900 });
  hear('click', { detail: 0 });
  assert.equal(clicks.length, 2);
});

test('whoever slides away regrets it', () => {
  hear('pointerdown');
  hear('contextmenu');
  under = makeButton();
  hear('pointerup', { timeStamp: 900 });
  assert.equal(clicks.length, 0);
});

test('a scroll presses nothing', () => {
  hear('pointerdown');
  hear('pointercancel', { timeStamp: 700 });
  hear('pointerup', { timeStamp: 900 });
  assert.equal(clicks.length, 0);
});

test('the right button of a mouse presses nothing', () => {
  hear('pointerdown', { pointerType: 'mouse' });
  hear('contextmenu', { pointerType: 'mouse' });
  hear('pointerup', { pointerType: 'mouse', timeStamp: 900 });
  assert.equal(clicks.length, 0);
});

test('a link is left to the browser, which has its own menu for a finger that stays', () => {
  button = under = { ...makeButton(), closest: (selector) => (selector === 'button' ? null : button) };
  hear('pointerdown');
  hear('contextmenu');
  hear('pointerup', { timeStamp: 900 });
  assert.equal(clicks.length, 0);
});

test('the second tap of a double tap does not press what has just appeared in its place', () => {
  assert.equal(tap(1000), true);
  button = under = makeButton();
  assert.equal(tap(1300), false);
  assert.equal(tap(1600, { clientX: 52 }), false, 'nor the third');
  assert.equal(clicks.length, 1);
  assert.equal(tap(2100), true, 'after a pause it is a new tap');
});

test('a quick second tap counts on the same button, and on another one somewhere else', () => {
  assert.equal(tap(1000), true);
  assert.equal(tap(1200), true);
  button = under = makeButton();
  assert.equal(tap(1400, { clientX: 140 }), true);
});

test('a flick is not the first tap of anything', () => {
  hear('pointerdown', { timeStamp: 1000 });
  hear('pointercancel', { timeStamp: 1040 });
  button = under = makeButton();
  assert.equal(tap(1300), true);
});

test('on a slow phone the time counts from when the first tap was heard', () => {
  clock = 1600;
  assert.equal(tap(1000), true);
  button = under = makeButton();
  assert.equal(tap(1800), false);
});

test('a button that was switched off under the finger stays quiet', () => {
  hear('pointerdown');
  button.disabled = true;
  hear('pointerup', { timeStamp: 900 });
  assert.equal(clicks.length, 0);
});
