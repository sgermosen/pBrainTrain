/**
 * Presses buttons on pointerdown. `:active` arrives about 100 ms late on touch screens, because the browser
 * first rules out a scroll. The action itself still runs on click, so keyboards and screen readers work.
 */
export function squash(root) {
  let pressed = null;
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
  });
  for (const name of ['pointerup', 'pointercancel']) root.addEventListener(name, release);
}
