const LONG_MS = 500;
/** Taps in one place, each this close to the one before, are one gesture. */
const AGAIN_MS = 350;
const AGAIN_PX = 32;
/** Whoever insists this long means it. */
const BURST_MS = 600;
/** What takes a tap: the card goes away wherever it is touched, and the shade closes its sheet. */
const TAKES = 'button, a, summary, .card, .shade';
/** A finger that leaves without a click (a scroll, a slide) is forgotten when this many have come after it. */
const FINGERS = 8;

const takerOf = (target) => target?.closest?.(TAKES) ?? null;

/**
 * Presses buttons on pointerdown. `:active` arrives about 100 ms late on touch screens, because the browser
 * first rules out a scroll. The action itself still runs on click, so keyboards and screen readers work.
 *
 * A phone sends no click for a finger that stays (0.4 s on Android, and a slow phone counts badly): it takes it for
 * a long press. In a game a slow finger is as good as a quick one, so what it presses gets its click from here.
 *
 * A click counts only on what its own finger went down on, and the second tap of a double tap does not press what has
 * just appeared in the place of the first: nobody has read it yet.
 */
export function squash(root, now = () => performance.now()) {
  let pressed = null;
  let burst = null;
  const fingers = new Map();
  const release = () => {
    const button = pressed;
    pressed = null;
    // Even the fastest tap gets to show it.
    if (button) setTimeout(() => button.classList.remove('down'), 70);
  };
  root.addEventListener('pointerdown', (event) => {
    const { target, pointerId, pointerType, clientX: x, clientY: y, timeStamp } = event;
    const on = takerOf(target);
    const again = burst !== null && timeStamp - burst.heard < AGAIN_MS && timeStamp - burst.since < BURST_MS && Math.hypot(x - burst.x, y - burst.y) < AGAIN_PX;
    // Neighbours were there together: only what belongs to something else can have just appeared.
    const stray = again && on?.parentNode !== burst.group;
    if (stray) Object.assign(burst, { x, y, heard: timeStamp });
    else burst = on && { x, y, group: on.parentNode, since: timeStamp, heard: timeStamp };
    fingers.set(pointerId, { on, stray, touch: pointerType !== 'mouse', since: timeStamp, long: false, clicked: false });
    if (fingers.size > FINGERS) fingers.delete(fingers.keys().next().value);
    if (stray) event.stopImmediatePropagation();
  }, { capture: true });
  root.addEventListener('pointerdown', (event) => {
    release();
    pressed = event.target.closest?.('button:not(:disabled), a.btn');
    pressed?.classList.add('down');
  });
  root.addEventListener('contextmenu', () => { const finger = [...fingers.values()].at(-1); if (finger) finger.long = finger.touch; });
  // When the page is late the browser gives the touch up, but after a long press the finger is still there.
  root.addEventListener('pointercancel', ({ pointerId }) => { release(); burst = null; if (!fingers.get(pointerId)?.long) fingers.delete(pointerId); });
  root.addEventListener('pointerup', ({ pointerId, timeStamp, clientX, clientY }) => {
    release();
    const finger = fingers.get(pointerId);
    if (!finger?.touch || finger.stray || !(finger.long || timeStamp - finger.since >= LONG_MS)) return;
    const { on } = finger;
    // A link has its own menu for a finger that stays.
    if (!on || on.matches('a') || on.disabled || takerOf(root.elementFromPoint(clientX, clientY)) !== on) return;
    finger.clicked = true;
    on.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, detail: 1, clientX, clientY }));
  });
  // Those of a keyboard or a screen reader have no finger and no detail.
  root.addEventListener('click', (event) => {
    if (!event.isTrusted || !event.detail) return;
    const finger = fingers.get(event.pointerId) ?? [...fingers.values()].at(-1);
    fingers.delete(event.pointerId);
    if (finger && (finger.clicked || finger.stray || (finger.on && finger.on !== takerOf(event.target)))) { event.stopImmediatePropagation(); event.preventDefault(); }
  }, { capture: true });
  // A slow phone answers late, and until then nobody knows that the first tap was enough.
  root.addEventListener('click', () => { if (burst) burst.since = burst.heard = Math.max(burst.heard, now()); });
  // A key that stays down presses once, not everything that comes after.
  root.addEventListener('keydown', (event) => { if (event.repeat && event.key === 'Enter') event.preventDefault(); }, { capture: true });
}
