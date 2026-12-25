import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';
import { rolls } from '../js/ui/dom.js';
import { squash } from '../js/ui/squash.js';
import './page.mjs';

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

/** Something that takes taps. @param group what it belongs to: a screen that has just come is another one */
function makeButton(group = {}, tag = 'button') {
  const el = { parentNode: group, disabled: false, classList: { add() {}, remove() {} }, matches: (selector) => selector === tag, closest: () => (el.disabled ? null : el), dispatchEvent: (event) => { clicks.push(event); } };
  return el;
}
/** A place of the screen that takes no taps. */
const nothing = { closest: () => null };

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

test('a long press that the browser took away is no hand that rests: the next finger is alone', () => {
  hear('pointerdown', { pointerId: 1, timeStamp: 1000 });
  hear('contextmenu');
  hear('pointercancel', { pointerId: 1 });
  button = under = makeButton();
  hear('pointerdown', { pointerId: 2, timeStamp: 5000 });
  hear('pointerup', { pointerId: 2, timeStamp: 5060 });
  assert.equal(clicks.length, 0, 'its click comes from the browser');
  assert.equal(hear('click', { pointerId: 2, timeStamp: 5060, detail: 1 }), true);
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

test('a finger in a hurry slides a little and counts, once; a longer way is no tap', () => {
  hear('pointerdown', { timeStamp: 1000 });
  hear('pointerup', { timeStamp: 1080, clientX: 54, clientY: 73 });
  assert.equal(clicks.length, 1);
  hear('click', { timeStamp: 1080, detail: 1 });
  assert.equal(clicks.length, 1, 'a phone that takes it for a tap is not heard twice');
  for (const ms of [80, 900]) {
    hear('pointerdown', { timeStamp: 3000 + ms });
    hear('pointerup', { timeStamp: 3000 + 2 * ms, clientY: 100 });
    assert.equal(clicks.length, 1, `in ${ms} ms`);
  }
});

/** A button inside a list. @param long whether the list goes on beyond its edge @param fits what the list says */
function inList(long, fits = !long, overflowY = 'auto') {
  globalThis.getComputedStyle = (el) => ({ overflowY: el.overflowY ?? 'visible' });
  const list = { parentElement: {}, clientHeight: 300, scrollHeight: long ? 500 : 300, scrollTop: 0, overflowY, classList: { contains: () => fits } };
  button = under = Object.assign(makeButton(), { parentElement: list, clientHeight: 60, scrollHeight: 60 });
  return list;
}

test('where something goes on under the edge, a slide is a way of looking and no tap', () => {
  // A piece that flies away makes the list longer for a moment, and what is cut does not roll.
  for (const [i, [presses, ...list]] of [[1, false], [0, true], [1, true, true], [1, true, false, 'hidden']].entries()) {
    clicks.length = 0;
    inList(...list);
    hear('pointerdown', { timeStamp: 9000 * i });
    hear('pointerup', { timeStamp: 9000 * i + 70, clientY: 84 });
    assert.equal(clicks.length, presses, `list ${i + 1}`);
  }
  inList(true);
  hear('pointerdown', { timeStamp: 60000 });
  hear('contextmenu');
  hear('pointerup', { timeStamp: 60650, clientY: 74 });
  assert.equal(clicks.length, 2, 'a slow finger trembles, and by then the browser rolls nothing');
});

test('with a hand that rests, the list follows the other finger, and that finger presses nothing', () => {
  const list = inList(true);
  const slide = (timeStamp, rest) => { for (const [type, y] of [['pointerdown', 60], ['pointermove', 10], ['pointerup', 10]]) hear(type, { timeStamp, clientY: y, ...rest }); };
  slide(500);
  hear('pointerdown', { pointerId: 9, target: nothing, clientX: 300, timeStamp: 1000 });
  slide(2000, { pointerId: 2, pointerType: 'mouse' });
  assert.equal(list.scrollTop, 0, 'not for a finger alone, nor for a mouse: the browser does it');
  hear('pointerdown', { timeStamp: 3000 });
  hear('pointermove', { timeStamp: 3020, clientY: 55 });
  assert.equal(list.scrollTop, 0, 'a finger is never quite still');
  hear('pointermove', { timeStamp: 3040, clientY: 40 });
  hear('pointermove', { timeStamp: 3060, clientY: 10 });
  assert.equal(list.scrollTop, 50);
  hear('pointermove', { timeStamp: 3080, clientY: 60 });
  hear('pointerup', { timeStamp: 3100, clientY: 60 });
  assert.deepEqual([list.scrollTop, clicks.length], [0, 0], 'also when it comes back to where it began');
  hear('pointerdown', { timeStamp: 5000 });
  hear('pointerup', { timeStamp: 5060 });
  assert.equal(clicks.length, 1, 'a tap is still a tap');
});

test('two hands that slide together move the list as far as one', () => {
  const list = inList(true);
  hear('pointerdown', { pointerId: 9, timeStamp: 1000 });
  hear('pointerdown', { timeStamp: 1100 });
  for (const clientY of [40, 20]) for (const pointerId of [9, 1]) hear('pointermove', { pointerId, timeStamp: 1120, clientY });
  assert.equal(list.scrollTop, 40);
});

test('a list knows whether it fits, also when something comes, grows or ends its way in', () => {
  const watched = new Set();
  let [sized, changed] = [];
  globalThis.ResizeObserver = class { constructor(look) { sized = look; } observe(el) { watched.add(el); } };
  globalThis.MutationObserver = class { constructor(look) { changed = look; } observe() {} };
  const list = rolls(document.createElement('div'));
  const fits = (scrollHeight, say) => { Object.assign(list, { clientHeight: 300, scrollHeight }); say(); return list.classList.contains('fits'); };
  assert.equal(fits(300, sized), true);
  const late = document.createElement('p');
  list.append(late);
  changed();
  assert.ok(watched.has(list) && watched.has(late));
  assert.equal(fits(330, sized), false);
  assert.equal(fits(300, () => list.heard.animationend.forEach((look) => look())), true);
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
  button = under = makeButton({}, 'a');
  hear('pointerdown');
  hear('contextmenu');
  hear('pointerup', { timeStamp: 900 });
  assert.equal(clicks.length, 0);
});

test('the second tap of a double tap does not press what has just appeared in its place', () => {
  assert.equal(tap(1000), true);
  button = under = makeButton();
  assert.equal(tap(1300), false);
  assert.equal(tap(1550, { clientX: 52 }), false, 'nor the third');
  assert.equal(clicks.length, 1);
  assert.equal(tap(2100), true, 'after a pause it is a new tap');
});

test('whoever insists is heard', () => {
  tap(1000);
  button = under = makeButton();
  assert.deepEqual([1250, 1450, 1650].map((at) => tap(at)), [false, false, true]);
});

test('a quick second tap counts on the same button, and on another one somewhere else', () => {
  assert.equal(tap(1000), true);
  assert.equal(tap(1200), true);
  button = under = makeButton();
  assert.equal(tap(1400, { clientX: 140 }), true);
});

test('two rocks of the same pile break as fast as anybody can tap, also when one is drawn again', () => {
  const pile = {};
  assert.deepEqual([1000, 1150, 1300].map((at, i) => { button = under = makeButton(pile); return tap(at, { clientY: 60 + 20 * i }); }), [true, true, true]);
});

test('a tap that misses the button by little is not the first of a double tap', () => {
  tap(1000, { target: nothing });
  assert.equal(tap(1250), true);
});

test('a click counts only on what its finger went down on', () => {
  hear('pointerdown', { timeStamp: 1000 });
  button = under = makeButton();
  hear('pointerup', { timeStamp: 1300 });
  assert.equal(hear('click', { timeStamp: 1300, detail: 1 }), false, 'the card went away under a slow finger');
  assert.equal(tap(1500), true);
});

test('on a phone that finds a button near the finger, the click is right and the first touch is not', () => {
  hear('pointerdown', { timeStamp: 1000, target: nothing });
  assert.equal(hear('click', { timeStamp: 1060, detail: 1 }), true);
});

test('each click belongs to its own finger, whatever the phone hears first', () => {
  const pile = {};
  const [one, other] = [makeButton(pile), makeButton(pile)];
  hear('pointerdown', { timeStamp: 1000, pointerId: 2, target: one });
  hear('pointerdown', { timeStamp: 1100, pointerId: 3, target: other, clientX: 200 });
  assert.equal(hear('click', { timeStamp: 1060, detail: 1, pointerId: 2, target: one }), true);
  assert.equal(hear('click', { timeStamp: 1160, detail: 1, pointerId: 3, target: other }), true);
});

test('the second tap of a double tap is caught also when the phone hears it before the first click', () => {
  hear('pointerdown', { timeStamp: 1000, pointerId: 2 });
  hear('pointerdown', { timeStamp: 1200, pointerId: 3 });
  assert.equal(hear('click', { timeStamp: 1060, detail: 1, pointerId: 2 }), true);
  button = under = makeButton();
  assert.equal(hear('click', { timeStamp: 1260, detail: 1, pointerId: 3 }), false);
});

test('a page that does not say whose click it is takes the last finger', () => {
  assert.equal(hear('pointerdown', { timeStamp: 1000 }) && hear('click', { timeStamp: 1060, detail: 1, pointerId: undefined }), true);
  button = under = makeButton();
  hear('pointerdown', { timeStamp: 1200 });
  assert.equal(hear('click', { timeStamp: 1260, detail: 1, pointerId: undefined }), false);
});

test('fast taps on a busy phone are all heard, also where nobody says whose click it is', () => {
  const pile = {};
  const rocks = Array.from({ length: 6 }, () => makeButton(pile));
  const down = (i) => hear('pointerdown', { timeStamp: 1000 + 100 * i, pointerId: 10 + i, target: rocks[i], clientX: 40 * i });
  const up = (i) => { under = rocks[i]; hear('pointerup', { timeStamp: 1060 + 100 * i, pointerId: 10 + i, target: rocks[i], clientX: 40 * i }); };
  const click = (i) => hear('click', { timeStamp: 1060 + 100 * i, detail: 1, pointerId: undefined, target: rocks[i], clientX: 40 * i });
  // The click of each one comes when the next finger is already down.
  down(0);
  const heard = rocks.map((_, i) => { up(i); if (i < 5) down(i + 1); return click(i); });
  assert.deepEqual(heard, Array(6).fill(true));
  assert.equal(hear('pointerdown', { timeStamp: 3000, pointerId: 20, target: nothing }) && hear('click', { timeStamp: 3060, detail: 1, pointerId: undefined, target: rocks[2] }), true, 'near a button is as good as on it');
});

test('a late click is of the finger that left from that button and still waits for it', () => {
  const pile = {};
  const [one, other] = [makeButton(pile), makeButton(pile)];
  const press = (target, pointerId, timeStamp, ms = 60) => { under = target; for (const [type, at] of [['pointerdown', 0], ['pointerup', ms]]) hear(type, { target, pointerId, timeStamp: timeStamp + at }); };
  const click = (target, timeStamp) => hear('click', { target, pointerId: undefined, detail: 1, timeStamp });
  press(one, 1, 1000);
  press(other, 2, 1200);
  assert.deepEqual([click(one, 1400), click(other, 1400)], [true, true], 'both had already gone');
  press(one, 3, 5000, 700);
  assert.equal(clicks.length, 3, 'a long press gets its click from here, and no other one may ever come');
  press(one, 4, 9000);
  assert.equal(click(one, 9060), true);
});

test('a tap that never got its click does not take the one of the next', () => {
  const [first, next] = [makeButton(), makeButton()];
  tap(1000, { target: first });
  // The second of a double tap falls on what has just appeared, slides, and the phone sends no click for it.
  hear('pointerdown', { target: next, pointerId: 1100, timeStamp: 1100 });
  hear('pointerup', { target: next, pointerId: 1100, timeStamp: 1160, clientY: 100 });
  assert.equal(hear('pointerdown', { target: next, pointerId: 2000, timeStamp: 2000 }), true);
  hear('pointerup', { target: next, pointerId: 2000, timeStamp: 2060 });
  assert.equal(hear('click', { target: next, pointerId: undefined, detail: 1, timeStamp: 2060 }), true);
});

test('nor does it lend it to the second of a double tap that falls on the same place', () => {
  const [station, shade] = [makeButton(), makeButton()];
  hear('pointerdown', { target: station, pointerId: 1, timeStamp: 1000 });
  hear('pointerup', { target: station, pointerId: 1, timeStamp: 1080, clientY: 90 });
  tap(5000, { target: shade, pointerId: 2 });
  hear('pointerdown', { target: station, pointerId: 3, timeStamp: 5150 });
  hear('pointerup', { target: station, pointerId: 3, timeStamp: 5200 });
  assert.equal(hear('click', { target: station, pointerId: undefined, detail: 1, timeStamp: 5200 }), false);
});

test('a key that stays down presses once', () => {
  const stopped = (rest) => { let seen = false; hear('keydown', { ...rest, preventDefault() { seen = true; } }); return seen; };
  assert.deepEqual([stopped({ key: 'Enter' }), stopped({ key: 'Enter', repeat: true }), stopped({ key: 'Tab', repeat: true })], [false, true, false]);
});

test('a key pressed twice in a row does not press what the first one has just brought', () => {
  assert.equal(hear('click', { timeStamp: 1000, detail: 0 }), true);
  assert.equal(hear('click', { timeStamp: 1190, detail: 0 }), true, 'the same button may be pressed as fast as anybody can');
  button = makeButton();
  assert.equal(hear('click', { timeStamp: 1380, detail: 0 }), false);
  assert.equal(hear('click', { timeStamp: 1800, detail: 0 }), true, 'there has been time to look');
});

test('whoever insists with a key is heard', () => {
  hear('click', { timeStamp: 1000, detail: 0 });
  button = makeButton();
  assert.deepEqual([1200, 1400, 1600].map((timeStamp) => hear('click', { timeStamp, detail: 0 })), [false, false, true]);
});

test('two thumbs at once press both rocks: the browser sends no click for either', () => {
  const pile = {};
  const [left, right] = [makeButton(pile), makeButton(pile)];
  const heard = [];
  for (const rock of [left, right]) rock.dispatchEvent = () => heard.push(rock);
  hear('pointerdown', { target: left, pointerId: 1, timeStamp: 1000, clientX: 40 });
  hear('pointerdown', { target: right, pointerId: 2, timeStamp: 1072, clientX: 300 });
  under = right;
  hear('pointerup', { target: right, pointerId: 2, timeStamp: 1133, clientX: 300 });
  under = left;
  hear('pointerup', { target: left, pointerId: 1, timeStamp: 1194, clientX: 40 });
  assert.deepEqual(heard, [right, left]);
  // A browser that does send them is not heard twice.
  assert.equal(hear('click', { target: right, pointerId: 2, timeStamp: 1200, detail: 1 }), false);
  assert.equal(hear('click', { target: left, pointerId: 1, timeStamp: 1200, detail: 1 }), false);
  // One thumb after the other is left to the browser again.
  assert.equal(tap(2000, { target: left, pointerId: 3 }), true);
  assert.equal(heard.length, 2);
});

/** A finger of the other hand while a thumb rests on the screen: the browser sends no click for either. @returns how many presses it got */
function tapBeside(at, pointerId, { ms = 60, on = makeButton() } = {}) {
  let presses = 0;
  on.dispatchEvent = () => { presses += 1; };
  hear('pointerdown', { target: on, pointerId, timeStamp: at, clientX: 300 });
  under = on;
  hear('pointerup', { target: on, pointerId, timeStamp: at + ms, clientX: 300 });
  return presses;
}

test('a thumb that rests on the screen does not make the game deaf, however long the other hand plays', () => {
  hear('pointerdown', { target: nothing, pointerId: 1, timeStamp: 1000 });
  const presses = Array.from({ length: 30 }, (_, i) => tapBeside(2000 + 700 * i, 2 + i, { ms: i % 3 ? 60 : 800 }));
  assert.deepEqual(presses, Array(30).fill(1), 'the quick ones and the slow ones');
});

test('nor does one that was there before the game', () => {
  const on = makeButton();
  let presses = 0;
  on.dispatchEvent = () => { presses += 1; };
  under = on;
  for (const at of [1000, 1700]) {
    hear('pointerdown', { target: on, pointerId: at, isPrimary: false, timeStamp: at });
    hear('pointerup', { target: on, pointerId: at, isPrimary: false, timeStamp: at + 60 });
  }
  assert.equal(presses, 2);
});

test('the thumb that was resting presses nothing when it goes away', () => {
  const card = makeButton();
  const heard = [];
  card.dispatchEvent = () => heard.push(card);
  hear('pointerdown', { target: card, pointerId: 1, timeStamp: 1000 });
  assert.equal(tapBeside(2000, 2), 1);
  under = card;
  hear('pointerup', { target: card, pointerId: 1, timeStamp: 4000 });
  assert.equal(heard.length, 0);
  hear('pointerdown', { target: card, pointerId: 3, timeStamp: 6000 });
  hear('pointerup', { target: card, pointerId: 3, timeStamp: 8000 });
  assert.equal(heard.length, 1, 'alone it is a slow tap again');
  hear('pointerdown', { target: card, pointerId: 4, timeStamp: 10_000 });
  assert.equal(tapBeside(10_200, 5), 1);
  under = card;
  hear('pointerup', { target: card, pointerId: 4, timeStamp: 10_700 });
  assert.equal(heard.length, 2, 'and so is a thumb that takes its time while the other one is quick');
});

test('a mouse and a finger may take turns, also in a browser that does not say whose click it is', () => {
  const heard = [['mouse', 1], ['touch', 2], ['mouse', 1], ['touch', 3], ['mouse', 1]].map(([pointerType, pointerId], i) => {
    button = under = makeButton();
    const at = 1000 * (i + 1);
    hear('pointerdown', { pointerType, pointerId, timeStamp: at });
    hear('pointerup', { pointerType, pointerId, timeStamp: at + 60 });
    return hear('click', { timeStamp: at + 60, detail: 1, pointerId: undefined });
  });
  assert.deepEqual(heard, Array(5).fill(true));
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
