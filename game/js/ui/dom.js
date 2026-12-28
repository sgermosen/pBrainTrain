/** Creates an element. Strings become text nodes, so data can never inject markup; `svg` takes our own art. */
export function h(tag, props = {}, ...children) {
  const el = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (value === null || value === undefined || value === false) continue;
    if (key === 'svg') el.innerHTML = value;
    else if (key.startsWith('on')) el.addEventListener(key.slice(2), value);
    else if (key === 'style') for (const [k, v] of Object.entries(value)) el.style.setProperty(k, v);
    else if (key === 'class') el.className = value;
    else el.setAttribute(key, value === true ? '' : value);
  }
  el.append(...children.flat(Infinity).filter((c) => c !== null && c !== undefined && c !== false));
  return el;
}

export const wait = (ms) => new Promise((done) => { setTimeout(done, ms); });

export const nextFrame = () => new Promise((done) => { requestAnimationFrame(() => requestAnimationFrame(done)); });

export const reducedMotion = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;

/** Restarts a CSS animation class. */
export function pulse(el, name) {
  el.classList.remove(name);
  void el.offsetWidth;
  el.classList.add(name);
}

const JUMP = [{ transform: 'none' }, { transform: 'translateY(-14px) scale(.96, 1.06)', offset: 0.3 }, { transform: 'scale(1.05, .95)', offset: 0.6 }, { transform: 'none' }];
const SHAKE = [0, -5, 5, -3, 0].map((x) => ({ transform: `translateX(${x}px)` }));
/** On top of whatever already places it or moves it. */
const move = (el, frames, options) => { if (!reducedMotion()) el.animate(frames, { composite: 'add', ...options }); };

/** What can be touched hops, one after the other. */
export const hop = (els, options) => [...els].forEach((el, i) => move(el, JUMP, { duration: 460, delay: i * 80, ...options }));
export const shrug = (el) => move(el, SHAKE, { duration: 340 });

let refused = null;
/**
 * What cannot do what is asked of it still answers: it shrugs and the few words that say why light up. The same «no» is
 * never given twice in a row: asked again, what can be touched instead hops.
 */
export function refuse(el, others = [el], why = el.querySelector('small'), words = why?.textContent) {
  const again = refused === el;
  refused = again ? null : el;
  if (again) { hop(others); return; }
  shrug(el);
  if (why) pulse(why, 'lit');
  if (words) announce(words);
}

/** Nothing on the screen is painted on a wall: what is drawn or counted there, and is no button, hops when it is touched. */
export const lively = (root) => root.addEventListener('click', ({ target }) => {
  const it = target.closest('svg, .facts li, .week li, .offer.mine');
  if (it && !it.closest('button, a, summary, .ground')) hop([it]);
});

const boxOf = (place) => (place instanceof Element ? place.getBoundingClientRect() : place);

/** Sends a copy of some art from one place of the screen to another, along an arc. Places are elements or boxes. */
export async function fly(root, art, from, to, { ms = 440, lift = 70 } = {}) {
  if (reducedMotion()) return;
  const [a, b, r] = [boxOf(from), boxOf(to), root.getBoundingClientRect()];
  const el = h('span', { class: 'flying', svg: art, style: { width: `${b.width}px`, height: `${b.height}px` } });
  const move = (x, y, scale) => `translate(${x - r.left - b.width / 2}px, ${y - r.top - b.height / 2}px) scale(${scale})`;
  const [x0, y0, x1, y1] = [a.left + a.width / 2, a.top + a.height / 2, b.left + b.width / 2, b.top + b.height / 2];
  root.append(el);
  await el.animate([
    { transform: move(x0, y0, a.width / b.width), easing: 'cubic-bezier(.3, .6, .6, 1)' },
    { transform: move((x0 + x1) / 2, Math.min(y0, y1) - lift, 1.15), offset: 0.55, easing: 'cubic-bezier(.5, 0, .8, .5)' },
    { transform: move(x1, y1, 1) }], { duration: ms }).finished.catch(() => {});
  el.remove();
}

const live = () => document.getElementById('live');
/** Says something to screen readers. */
export const announce = (text) => { const el = live(); if (el) { el.textContent = ''; el.textContent = text; } };

/** Letters with a thick border. The border is a copy behind them, because phones of a few years ago paint it over the letters. */
export const rimmed = (tag, text) => h(tag, { class: 'rimmed', 'data-text': text }, text);

export const number = (n) => new Intl.NumberFormat('es-DO').format(n);
export const plural = (n, one, many) => `${n} ${n === 1 ? one : many}`;

/** Counts from one number to another on an element. */
export function countUp(el, from, to, ms = 700, format = number) {
  if (reducedMotion() || from === to) { el.textContent = format(to); return Promise.resolve(); }
  const start = performance.now();
  return new Promise((done) => {
    const tick = (now) => {
      const t = Math.min(1, (now - start) / ms);
      el.textContent = format(Math.round(from + (to - from) * (1 - (1 - t) ** 3)));
      if (t < 1) requestAnimationFrame(tick); else done();
    };
    requestAnimationFrame(tick);
  });
}

/** Draws the buttons of a group again and leaves the focus on the one that had it, or on the one that takes its place. */
export function redraw(group, buttons) {
  const had = document.activeElement;
  const at = [...group.children].indexOf(had);
  group.replaceChildren(...buttons);
  if (at >= 0) (group.contains(had) ? had : group.children[at])?.focus({ preventScroll: true });
}

/** Says that a list goes on under its edge. */
export const peek = (list) => { list.classList.toggle('more', list.scrollHeight - list.scrollTop - list.clientHeight > 16); };

/**
 * Where a list can roll, a finger that moves a little starts to roll it, and from then on the browser tells the page
 * nothing about any finger until the last one leaves. So a list says when everything is in sight, and then it does not roll.
 */
export function rolls(list) {
  const look = () => { list.classList.toggle('fits', list.scrollHeight <= list.clientHeight); };
  const sizes = new ResizeObserver(look);
  const watch = () => { for (const el of [list, ...list.children]) sizes.observe(el); };
  new MutationObserver(watch).observe(list, { childList: true });
  // What is still on its way in makes the list longer.
  list.addEventListener('animationend', look);
  watch();
  return list;
}

/** What closes each sheet that is open, the newest one at the end. */
const opened = [];
const waiting = [];
/** Whether some sheet covers the screen. */
export const covered = () => opened.length > 0;
/** Whether nothing covers that sheet. @param close what `openSheet` gave for it */
export const isOnTop = (close) => opened.at(-1) === close;
/** Resolves when nothing covers the screen. */
export const uncovered = () => (covered() ? new Promise((done) => { waiting.push(done); }) : Promise.resolve());
/** Takes away whatever covers the screen, as if the player had closed it: nobody is left waiting for an answer. */
export const uncover = () => { for (const close of [...opened].reverse()) close(); };

/**
 * Traps the focus inside a sheet and gives it back when it closes.
 * @param onClose() it is gone @param held() whether the player cannot close it yet
 * @returns what closes it, and tells whether it was still open
 */
export function openSheet(root, sheet, { onClose, held } = {}) {
  const before = document.activeElement;
  // What opened it may be drawn again meanwhile: then it is known by its place.
  const group = before?.parentNode;
  const place = [...(group?.children ?? [])].indexOf(before);
  const shade = h('div', { class: 'shade' });
  const close = () => {
    const at = opened.indexOf(close);
    if (at < 0) return false;
    opened.splice(at, 1);
    shade.remove();
    sheet.classList.add('closing');
    setTimeout(() => sheet.remove(), reducedMotion() ? 0 : 200);
    document.removeEventListener('keydown', keys);
    (before && document.contains(before) ? before : group?.children[place])?.focus?.({ preventScroll: true });
    onClose?.();
    if (!covered()) for (const done of waiting.splice(0)) done();
    return true;
  };
  const leave = () => { if (!held?.()) close(); };
  const keys = (e) => {
    // Under another sheet this one hears nothing: going back closes them one by one.
    if (opened.at(-1) !== close) return;
    if (e.key === 'Escape') { e.preventDefault(); leave(); }
    if (e.key !== 'Tab') return;
    const here = document.activeElement;
    const items = [...sheet.querySelectorAll('button:not([disabled]), a[href]')];
    const at = items.indexOf(here);
    // The focus may also be on something that is only read.
    const more = at >= 0 ? items[at + (e.shiftKey ? -1 : 1)] : items.some((el) => here.compareDocumentPosition(el) & (e.shiftKey ? Node.DOCUMENT_POSITION_PRECEDING : Node.DOCUMENT_POSITION_FOLLOWING));
    // Past the edges it goes round, and from wherever it got lost it comes back in.
    if (!more || !sheet.contains(here)) { e.preventDefault(); items.at(e.shiftKey ? -1 : 0)?.focus(); }
  };
  shade.addEventListener('click', leave);
  document.addEventListener('keydown', keys);
  opened.push(close);
  root.append(shade, sheet);
  sheet.querySelector('[data-focus]')?.focus({ preventScroll: true });
  return close;
}
