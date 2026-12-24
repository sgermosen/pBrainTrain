const LONG_MS = 500;

/**
 * Presses buttons on pointerdown. `:active` arrives about 100 ms late on touch screens, because the browser
 * first rules out a scroll. The action itself still runs on click, so keyboards and screen readers work.
 *
 * A phone sends no click for a finger that stays (0.4 s on Android, and a slow phone counts badly): it takes it for
 * a long press. In a game a slow finger is as good as a quick one, so the button gets its click from here.
 */
export function squash(root) {
  let pressed = null;
  let finger = null;
  let clicked = false;
  const release = () => {
    const button = pressed;
    pressed = null;
    // Even the fastest tap gets to show it.
    if (button) setTimeout(() => button.classList.remove('down'), 70);
  };
  root.addEventListener('pointerdown', (event) => {
    release();
    pressed = event.target.closest?.('button:not(:disabled), a.btn');
    pressed?.classList.add('down');
    finger = pressed && event.pointerType !== 'mouse' ? { button: pressed, id: event.pointerId, since: event.timeStamp, long: false } : null;
    clicked = false;
  });
  root.addEventListener('contextmenu', () => { if (finger) finger.long = true; });
  // When the page is late the browser gives the touch up, but after a long press the finger is still there.
  root.addEventListener('pointercancel', () => { release(); if (!finger?.long) finger = null; });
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
    if (clicked && event.isTrusted && event.detail) { event.stopImmediatePropagation(); event.preventDefault(); }
  }, { capture: true });
}
