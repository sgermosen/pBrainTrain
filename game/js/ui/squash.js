const LONG_MS = 500;
/** A finger that stays this long while others come and go is only the hand that holds the phone: it presses nothing. */
const REST_MS = 1000;
/** Taps in one place, each this close to the one before, are one gesture. */
const AGAIN_MS = 350;
const AGAIN_PX = 32;
/** Whoever insists this long means it. */
const BURST_MS = 600;
/** What takes a tap: the card goes away wherever it is touched, and the shade closes its sheet. */
const TAKES = 'button, a, summary, .card, .shade';
/** A finger that left without a click (a slide) is forgotten when this many have come after it. */
const FINGERS = 8;

const takerOf = (target) => target?.closest?.(TAKES) ?? null;

/**
 * Presses buttons on pointerdown. `:active` arrives about 100 ms late on touch screens, because the browser
 * first rules out a scroll. The action itself still runs on click, so keyboards and screen readers work.
 *
 * A phone sends no click for a finger that stays (0.4 s on Android, and a slow phone counts badly): it takes it for
 * a long press. Neither does it for two fingers at once, and whoever plays with both thumbs lifts one after the other
 * has come down. In a game they are as good as a quick finger alone, so what they press gets its click from here.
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
    const { target, pointerId, pointerType, clientX: x, clientY: y, timeStamp } = event;
    const on = takerOf(target);
    const again = soon(burst, timeStamp) && Math.hypot(x - burst.x, y - burst.y) < AGAIN_PX;
    // Neighbours were there together: only what belongs to something else can have just appeared.
    const stray = again && on?.parentNode !== burst.group;
    if (stray) Object.assign(burst, { x, y, heard: timeStamp });
    else burst = on && { x, y, group: on.parentNode, since: timeStamp, heard: timeStamp };
    const others = [...fingers.values()].filter((finger) => finger.down);
    // The last one to come down is the last of the list, also a mouse, which has always the same number.
    fingers.delete(pointerId);
    fingers.set(pointerId, { on, stray, touch: pointerType !== 'mouse', since: timeStamp, down: true, together: others.length > 0, holds: false, long: false, clicked: false });
    for (const other of others) Object.assign(other, { together: true, holds: true });
    if (fingers.size > FINGERS) fingers.delete([...fingers].find(([, finger]) => !finger.down)?.[0]);
    if (stray) event.stopImmediatePropagation();
  }, { capture: true });
  root.addEventListener('pointerdown', (event) => {
    release();
    pressed = event.target.closest?.('button:not(:disabled), a.btn');
    pressed?.classList.add('down');
  });
  root.addEventListener('contextmenu', () => { const finger = [...fingers.values()].at(-1); if (finger) finger.long = finger.touch; });
  // When the page is late the browser gives the touch up, but after a long press the finger is still there.
  root.addEventListener('pointercancel', ({ pointerId }) => {
    release();
    burst = null;
    const finger = fingers.get(pointerId);
    if (finger?.long) finger.down = false; else fingers.delete(pointerId);
  });
  root.addEventListener('pointerup', ({ pointerId, timeStamp, clientX, clientY }) => {
    release();
    const finger = fingers.get(pointerId);
    if (!finger) return;
    finger.down = false;
    const ms = timeStamp - finger.since;
    if (!finger.touch || finger.stray || (finger.holds && ms >= REST_MS) || !(finger.together || finger.long || ms >= LONG_MS)) return;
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
  const strayTap = ({ target, pointerId }) => {
    // Where the browser does not say whose click it is, it is of the last one.
    const id = pointerId ?? [...fingers.keys()].at(-1);
    const finger = fingers.get(id);
    fingers.delete(id);
    return Boolean(finger) && (finger.clicked || finger.stray || (finger.on !== null && finger.on !== takerOf(target)));
  };
  root.addEventListener('click', (event) => {
    if (event.isTrusted && (event.detail ? strayTap(event) : strayKey(event))) { event.stopImmediatePropagation(); event.preventDefault(); }
  }, { capture: true });
  // A slow phone answers late, and until then nobody knows that the first tap was enough.
  root.addEventListener('click', () => { if (burst) burst.since = burst.heard = Math.max(burst.heard, now()); });
  // A key that stays down presses once, not everything that comes after.
  root.addEventListener('keydown', (event) => { if (event.repeat && event.key === 'Enter') event.preventDefault(); }, { capture: true });
}
