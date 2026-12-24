const LONG_MS = 500;
/** Taps in one place, each this close to the one before, are one gesture. */
const AGAIN_MS = 400;
const AGAIN_PX = 32;
/** What takes a tap: the card goes away wherever it is touched, and the shade closes its sheet. */
const TAKES = 'button, a, summary, .card, .shade';

/**
 * Presses buttons on pointerdown. `:active` arrives about 100 ms late on touch screens, because the browser
 * first rules out a scroll. The action itself still runs on click, so keyboards and screen readers work.
 *
 * A phone sends no click for a finger that stays (0.4 s on Android, and a slow phone counts badly): it takes it for
 * a long press. In a game a slow finger is as good as a quick one, so the button gets its click from here.
 *
 * And whoever taps twice means it once: the second tap does not press what has just appeared in the place of the
 * first, which nobody has read yet.
 */
export function squash(root, now = () => performance.now()) {
  let pressed = null;
  let finger = null;
  let clicked = false;
  let last = null;
  let stray = false;
  const release = () => {
    const button = pressed;
    pressed = null;
    // Even the fastest tap gets to show it.
    if (button) setTimeout(() => button.classList.remove('down'), 70);
  };
  root.addEventListener('pointerdown', (event) => {
    const { target, clientX: x, clientY: y, timeStamp } = event;
    const on = target.closest?.(TAKES) ?? null;
    const again = last !== null && timeStamp - last.heard < AGAIN_MS && Math.hypot(x - last.x, y - last.y) < AGAIN_PX;
    stray = again && on !== last.on;
    last = { x, y, on: again ? last.on : on, heard: timeStamp };
    if (stray) event.stopImmediatePropagation();
  }, { capture: true });
  root.addEventListener('pointerdown', (event) => {
    release();
    pressed = event.target.closest?.('button:not(:disabled), a.btn');
    pressed?.classList.add('down');
    finger = pressed && event.pointerType !== 'mouse' ? { button: pressed, id: event.pointerId, since: event.timeStamp, long: false } : null;
    clicked = false;
  });
  root.addEventListener('contextmenu', () => { if (finger) finger.long = true; });
  // When the page is late the browser gives the touch up, but after a long press the finger is still there.
  root.addEventListener('pointercancel', () => { release(); last = null; if (!finger?.long) finger = null; });
  root.addEventListener('pointerup', ({ pointerId, timeStamp, clientX, clientY }) => {
    release();
    if (finger?.id !== pointerId) return;
    const { button, since, long } = finger;
    finger = null;
    if (!long && timeStamp - since < LONG_MS) return;
    if (button.disabled || root.elementFromPoint(clientX, clientY)?.closest('button') !== button) return;
    clicked = true;
    button.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, detail: 1, clientX, clientY }));
  });
  // The browser may still send its own click for that same finger. Those of a keyboard have no detail.
  root.addEventListener('click', (event) => {
    if ((clicked || stray) && event.isTrusted && event.detail) { event.stopImmediatePropagation(); event.preventDefault(); }
  }, { capture: true });
  // A slow phone answers late, and until then nobody knows that the first tap was enough.
  root.addEventListener('click', () => { if (last) last.heard = Math.max(last.heard, now()); });
}
