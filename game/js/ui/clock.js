// The clock and the bar of what is played against it.
import { star, svg } from '../art/sprites.js';
import { h, pulse } from './dom.js';

/** A phone may stop the page without saying so. A tick longer than this is an absence, not time to think. */
const STOPPED_MS = 1000;

/** It stands still while the game is paused or nobody looks, and ends the game when it runs out. */
export class Clock {
  constructor(stage, seconds) {
    Object.assign(this, { stage, left: seconds * 1000 });
    this.element = h('div', { class: 'clock', role: 'timer' }, String(seconds));
  }

  start() {
    this.last = performance.now();
    this.timer = setInterval(() => this.tick(), 100);
  }

  stop() { clearInterval(this.timer); }

  /** A mistake costs seconds. */
  take(seconds) { this.left -= seconds * 1000; pulse(this.element, 'hit'); }

  tick() {
    const { stage, element } = this;
    const now = performance.now();
    if (!stage.paused && !stage.deps.away()) this.left -= Math.min(now - this.last, STOPPED_MS);
    this.last = now;
    const seconds = String(Math.max(0, Math.ceil(this.left / 1000)));
    if (element.textContent !== seconds) {
      element.textContent = seconds;
      if (seconds <= 5 && seconds > 0) { stage.deps.sound.tick(); element.classList.add('low'); }
    }
    if (this.left <= 0) stage.end('¡Tiempo!');
  }
}

/** The bar fills up to the goal, and then again up to each star. */
export class Goal {
  constructor(stage, { goal, marks }) {
    Object.assign(this, { stage, steps: [goal, ...(marks ?? [])] });
    this.fill = h('i');
    this.score = h('b', {}, '0');
    this.target = h('small', {}, `/ ${goal}`);
    this.element = h('div', { class: 'meter', role: 'status' }, h('span', { class: 'meter-bar' }, this.fill), this.score, this.target);
  }

  count(right) {
    const { steps, stage } = this;
    const reached = steps.filter((n) => right >= n).length;
    const [from, to] = [steps[reached - 1] ?? 0, steps[reached] ?? steps.at(-1)];
    this.score.textContent = String(right);
    this.fill.style.transform = `scaleX(${reached === steps.length ? 1 : (right - from) / (to - from)})`;
    // Where nothing hurries, the end of the game says it all.
    if (steps.length === 1) return;
    this.target.replaceChildren(`/ ${to}`, reached ? h('i', { svg: svg(star(), { x: -16, y: -16, w: 32, h: 32 }) }) : '');
    if (!steps.includes(right)) return;
    this.element.classList.add('met');
    stage.shout(...[['¡Meta!', `Con ${to} son dos estrellas`], ['¡Dos estrellas!', `Con ${to} son tres`], ['¡Tres estrellas!', '']][reached - 1], 3);
    stage.deps.sound.gold();
  }
}
