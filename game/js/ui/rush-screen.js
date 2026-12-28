// Against the clock: which one is older, bigger or farther north, and the counter of the shop, where every sum is a
// customer who wants to go home. The answers are already here: a good answer must not wait for anything.
import { figure, SHOPPERS } from '../art/cast.js';
import { star, svg } from '../art/sprites.js';
import { announce, h, pulse, reducedMotion, rolls, wait } from './dom.js';
import { Stage } from './stage.js';

/** A phone may stop the page without saying so. A tick longer than this is an absence, not time to think. */
const STOPPED_MS = 1000;

const RULES = {
  pairs: { lost: 4, right: 760, wrong: 1500, cheers: ['¡Bien!', '¡Eso es!', '¡Buen ojo!', '¡Vas volando!'] },
  till: { lost: 3, right: 420, wrong: 1300, cheers: ['¡Cobrado!', '¡Exacto!', '¡El siguiente!', '¡Qué rapidez!'] },
};

export class RushScreen extends Stage {
  constructor(run, deps) {
    super(run, deps);
    const { goal, seconds } = run.level;
    Object.assign(this, { rules: RULES[run.type], step: 0, right: 0, wrong: 0, combo: 0, locked: true, left: seconds * 1000, slips: [] });
    this.fill = h('i');
    this.score = h('b', {}, '0');
    this.target = h('small', {}, `/ ${goal}`);
    this.meter = h('div', { class: 'meter', role: 'status' }, h('span', { class: 'meter-bar' }, this.fill), this.score, this.target);
    this.clock = h('div', { class: 'clock', role: 'timer' }, String(seconds));
    this.hud.append(this.meter, this.clock);
    this.ask = h('h1', { class: 'rush-ask', tabindex: '-1' });
    this.choices = h('div', { class: `rush-options ${run.type}` });
    this.shopper = run.type === 'till' ? h('div', { class: 'shopper', 'aria-hidden': true }) : null;
    this.board.append(rolls(h('div', { class: `rush is-${run.type}` }, this.shopper ? h('div', { class: 'counter' }, h('div', { class: 'shopper-says' }, this.ask), this.shopper) : this.ask, this.choices)));
  }

  async mount() {
    await super.mount({ topics: ['mundo', 'musica', 'sabor'], train: [{ topic: 'mundo' }, { topic: 'musica' }, { topic: 'sabor' }] });
    this.setCombo(2);
    this.ask.textContent = this.run.type === 'pairs' ? this.run.rounds[0].ask : 'Salí un momento. ¡Cobra tú!';
    if (this.shopper) this.shopper.innerHTML = figure('cajera');
    for (const n of ['3', '2', '1']) {
      this.shout(n);
      this.deps.sound.tick();
      await wait(reducedMotion() ? 200 : 600);
      if (this.gone) return;
    }
    this.shout('¡Vámonos!');
    this.last = performance.now();
    this.timer = setInterval(() => this.tick(), 100);
    this.show();
  }

  unmount() {
    clearInterval(this.timer);
    super.unmount();
  }

  /** The clock stands still while the game is paused or nobody looks. */
  tick() {
    const now = performance.now();
    if (!this.paused && !this.deps.away()) this.left -= Math.min(now - this.last, STOPPED_MS);
    this.last = now;
    const seconds = Math.max(0, Math.ceil(this.left / 1000));
    if (this.clock.textContent !== String(seconds)) {
      this.clock.textContent = String(seconds);
      if (seconds <= 5 && seconds > 0) { this.deps.sound.tick(); this.clock.classList.add('low'); }
    }
    if (this.left <= 0) this.end('¡Tiempo!');
  }

  show() {
    const round = this.run.rounds[this.step];
    if (!round) { this.end('¡Todas!'); return; }
    const pairs = this.run.type === 'pairs';
    if (pairs && this.step && round.ask !== this.run.rounds[this.step - 1].ask) { pulse(this.ask, 'fresh'); this.deps.sound.whistle(false); }
    this.ask.textContent = pairs ? round.ask : round.text;
    if (this.shopper) this.serve();
    this.options = round.options.map((text, i) => h('button', { class: `rush-option at-${i}`, onclick: () => this.choose(i) }, h('b', {}, text), pairs ? h('small', { 'aria-hidden': true }, ' ') : null));
    this.choices.replaceChildren(...this.options);
    this.locked = false;
    announce(`${this.ask.textContent} ${round.options.join(', ')}`);
  }

  /** The next customer of the line, never the same one twice in a row. */
  serve() {
    this.guest = SHOPPERS[(this.step * 5 + this.run.rounds.length) % SHOPPERS.length];
    this.shopper.innerHTML = figure(this.guest);
    pulse(this.shopper, 'fresh');
  }

  /** Two bars as long as what they stand for, so a year or a size stays in the eyes. */
  bars({ values }) {
    if (!values) return;
    const most = Math.max(...values);
    this.options.forEach((el, i) => el.append(h('i', { class: 'bar-fill', 'aria-hidden': true, style: { '--to': String(Math.max(0.04, values[i] / most)) } })));
  }

  ready() { return this.locked ? [] : this.options; }

  async choose(i) {
    if (this.locked || this.paused) return;
    this.locked = true;
    const round = this.run.rounds[this.step];
    const good = i === round.right;
    const { sound, haptics } = this.deps;
    this.options[round.right].classList.add('right');
    round.notes?.forEach((note, n) => { this.options[n].querySelector('small').textContent = note; });
    this.bars(round);
    if (good) {
      this.right += 1;
      this.combo += 1;
      if (this.shopper) this.shopper.innerHTML = figure(this.guest, 'happy');
      sound.right(this.combo);
      haptics.light();
      this.scene.burst(8);
      if (this.combo % 3 === 0) this.shout(this.rules.cheers[(this.combo / 3) % this.rules.cheers.length], '', Math.min(3, this.combo / 3));
      this.count();
    } else {
      this.wrong += 1;
      this.combo = 0;
      const { text, options, notes, right } = round;
      this.slips.push({ right: options[right], text: notes ? `${round.ask} ${notes[right][0].toUpperCase()}${notes[right].slice(1)}. ${options[1 - right]}: ${notes[1 - right]}.` : text });
      this.left -= this.rules.lost * 1000;
      this.options[i].classList.add('wrong');
      sound.wrong();
      haptics.error();
      this.shout(`−${this.rules.lost} s`);
      pulse(this.clock, 'hit');
    }
    this.setCombo(2 + Math.min(this.combo, 5));
    this.step += 1;
    await wait(good ? this.rules.right : this.rules.wrong);
    if (!this.gone && !this.finished && !this.over) this.show();
  }

  /** The bar fills up to the goal, and then again up to each star. */
  count() {
    const { goal, marks } = this.run.level;
    const steps = [goal, ...marks];
    const reached = steps.filter((n) => this.right >= n).length;
    const [from, to] = [steps[reached - 1] ?? 0, steps[reached] ?? steps.at(-1)];
    this.score.textContent = String(this.right);
    this.target.replaceChildren(`/ ${to}`, reached ? h('i', { svg: svg(star(), { x: -16, y: -16, w: 32, h: 32 }) }) : '');
    this.fill.style.transform = `scaleX(${reached === steps.length ? 1 : (this.right - from) / (to - from)})`;
    if (!steps.includes(this.right)) return;
    this.meter.classList.add('met');
    this.shout(...[['¡Meta!', `Con ${to} son dos estrellas`], ['¡Dos estrellas!', `Con ${to} son tres`], ['¡Tres estrellas!', '']][reached - 1], 3);
    this.deps.sound.gold();
  }

  async end(word) {
    if (this.over) return;
    this.over = true;
    this.locked = true;
    clearInterval(this.timer);
    this.shout(word);
    this.options?.forEach((el) => { el.disabled = true; });
    const reply = await this.send(() => this.deps.api.finish(this.run.runId, { right: this.right, wrong: this.wrong }));
    if (reply && !this.gone) this.finish(reply.result);
  }
}
