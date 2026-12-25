const LONG_MS = 500;
/** A finger that stays this long while others come and go is only the hand that holds the phone: it presses nothing. */
const REST_MS = 1000;
/** Taps in one place, each this close to the one before, are one gesture. */
const AGAIN_MS = 350;
const AGAIN_PX = 32;
/** Whoever insists this long means it. */
const BURST_MS = 600;
/** A finger that moves more than this is no tap for the phone. */
const SLIDE_PX = 8;
/** What takes a tap: the card goes away wherever it is touched, and the shade closes its sheet. */
const TAKES = 'button, a, summary, .card, .shade';
/** A finger that left without a click (a slide) is forgotten when this many have come after it. */
const FINGERS = 8;

const takerOf = (target) => target?.closest?.(TAKES) ?? null;

/** The list under a finger that goes on beyond its edge: there a slide is a way of looking. One that fits does not, whatever flies out of it. */
function listOf(target) {
  for (let el = target; el?.parentElement; el = el.parentElement) {
    if (el.scrollHeight > el.clientHeight + 1 && !el.classList.contains('fits') && /auto|scroll/.test(getComputedStyle(el).overflowY)) return el;
  }
  return null;
}

/**
 * Presses buttons on pointerdown. `:active` arrives about 100 ms late on touch screens, because the browser
 * first rules out a scroll. The action itself still runs on click, so keyboards and screen readers work.
 *
 * A phone sends no click for a finger that stays (0.4 s on Android, and a slow phone counts badly): it takes it for
 * a long press. Neither does it for one that slides a little, as they do in a hurry, nor for two fingers at once, and
 * whoever plays with both thumbs lifts one after the other has come down. In a game they are as good as a quick finger
 * alone, so what they press gets its click from here. And where two fingers enlarge nothing (see app.css), the browser
 * rolls nothing for them either: the list follows one of them from here.
 *
 * A click counts only on what its own finger went down on, and the second tap of a double tap does not press what has
 * just appeared in the place of the first: nobody has read it yet. The same goes for a key.
 */
export function squash(root, now = () => performance.now()) {
  let pressed = null;
  let burst = null;
  let stroke = null;
  const fingers = new Map();
  const release = () => {
    const button = pressed;
    pressed = null;
    // Even the fastest tap gets to show it.
    if (button) setTimeout(() => button.classList.remove('down'), 70);
  };
  const soon = (first, at) => first !== null && at - first.heard < AGAIN_MS && at - first.since < BURST_MS;
  root.addEventListener('pointerdown', (event) => {
    const { target, pointerId, pointerType, isPrimary, clientX: x, clientY: y, timeStamp } = event;
    const on = takerOf(target);
    const again = soon(burst, timeStamp) && Math.hypot(x - burst.x, y - burst.y) < AGAIN_PX;
    // Neighbours were there together: only what belongs to something else can have just appeared.
    const stray = again && on?.parentNode !== burst.group;
    if (stray) Object.assign(burst, { x, y, heard: timeStamp });
    else burst = on && { x, y, group: on.parentNode, since: timeStamp, heard: timeStamp };
    const others = [...fingers.values()].filter((finger) => finger.down);
    // A hand that was there before the game is in no list, but the browser knows that this finger is not the first.
    const together = others.length > 0 || isPrimary === false;
    // The last one to come down is the last of the list, also a mouse, which has always the same number.
    fingers.delete(pointerId);
    fingers.set(pointerId, { on, x, y, stray, touch: pointerType !== 'mouse', since: timeStamp, down: true, together, holds: false, long: false, clicked: false });
    for (const other of others) Object.assign(other, { together: true, holds: true });
    if (fingers.size > FINGERS) fingers.delete([...fingers].find(([, finger]) => !finger.down)?.[0]);
    if (stray) event.stopImmediatePropagation();
  }, { capture: true });
  root.addEventListener('pointerdown', (event) => {
    release();
    pressed = event.target.closest?.('button:not(:disabled), a.btn');
    pressed?.classList.add('down');
  });
  root.addEventListener('pointermove', ({ target, pointerId, clientY }) => {
    const finger = fingers.get(pointerId);
    if (!finger?.touch || !finger.down || !finger.together) return;
    if (finger.list === undefined && Math.abs(clientY - finger.y) > SLIDE_PX) {
      const taken = [...fingers.values()].some((other) => other.down && other.list);
      Object.assign(finger, { list: taken ? null : listOf(target), at: finger.y });
    }
    if (finger.list) { finger.list.scrollTop += finger.at - clientY; finger.at = clientY; }
  });
  root.addEventListener('contextmenu', () => { const finger = [...fingers.values()].at(-1); if (finger) finger.long = finger.touch; });
  // When the page is late the browser gives the touch up, but after a long press the finger is still there.
  root.addEventListener('pointercancel', ({ pointerId }) => {
    release();
    burst = null;
    const finger = fingers.get(pointerId);
    if (finger?.long) finger.down = false; else fingers.delete(pointerId);
  });
  root.addEventListener('pointerup', ({ target, pointerId, timeStamp, clientX, clientY }) => {
    release();
    const finger = fingers.get(pointerId);
    if (!finger) return;
    finger.down = false;
    const ms = timeStamp - finger.since;
    const moved = Math.hypot(clientX - finger.x, clientY - finger.y);
    if (!finger.touch || finger.stray || moved > AGAIN_PX || (finger.holds && ms >= REST_MS)) return;
    if (!(finger.together || finger.long || ms >= LONG_MS || moved > SLIDE_PX)) return;
    // After a long press nothing rolls any more: that one only trembles.
    if (finger.list || (moved > SLIDE_PX && !finger.long && listOf(target))) return;
    const { on } = finger;
    // A link has its own menu for a finger that stays.
    if (!on || on.matches('a') || on.disabled || takerOf(root.elementFromPoint(clientX, clientY)) !== on) return;
    finger.clicked = true;
    on.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, detail: 1, clientX, clientY }));
  });
  /** The click of a key or a screen reader has no finger and no detail. */
  const strayKey = ({ target, timeStamp }) => {
    const group = takerOf(target)?.parentNode;
    const stray = soon(stroke, timeStamp) && group !== stroke.group;
    if (stray) stroke.heard = timeStamp; else stroke = { group, since: timeStamp, heard: timeStamp };
    return stray;
  };
  /**
   * Safari does not say whose click it is, and on a busy phone the next finger is already down: it is of the last one
   * that has left, from that same button and without its click if there is any.
   */
  const ownerOf = (on) => {
    const left = [...fingers].filter(([, finger]) => !finger.down);
    const here = left.filter(([, finger]) => finger.on === on);
    return (here.filter(([, finger]) => !finger.clicked).at(-1) ?? here.at(-1) ?? left.at(-1) ?? [...fingers].at(-1))?.[0];
  };
  const strayTap = ({ target, pointerId }) => {
    const on = takerOf(target);
    const id = pointerId ?? ownerOf(on);
    const finger = fingers.get(id);
    fingers.delete(id);
    return Boolean(finger) && (finger.clicked || finger.stray || (finger.on !== null && finger.on !== on));
  };
  root.addEventListener('click', (event) => {
    if (event.isTrusted && (event.detail ? strayTap(event) : strayKey(event))) { event.stopImmediatePropagation(); event.preventDefault(); }
  }, { capture: true });
  // A slow phone answers late, and until then nobody knows that the first tap was enough.
  root.addEventListener('click', () => { if (burst) burst.since = burst.heard = Math.max(burst.heard, now()); });
  // A key that stays down presses once, not everything that comes after.
  root.addEventListener('keydown', (event) => { if (event.repeat && event.key === 'Enter') event.preventDefault(); }, { capture: true });
}
