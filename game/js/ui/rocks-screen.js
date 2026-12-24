// A landslide: break only the rocks that belong to what is asked. No clock: reading is the whole game.
import { figure } from '../art/cast.js';
import { pick, rock } from '../art/rock.js';
import { announce, h, pulse, reducedMotion, wait } from './dom.js';
import { Stage } from './stage.js';

const CHEERS = ['¡Pum!', '¡Eso!', '¡Dulce!', '¡Fuera!', '¡Crac!'];

export class RocksScreen extends Stage {
  constructor(run, deps) {
    super(run, deps);
    const { picks, waves } = run.level;
    Object.assign(this, { wave: 0, right: 0, wrong: 0, combo: 0, slips: [] });
    this.picks = Array.from({ length: picks }, () => h('span', { class: 'pick', svg: pick }));
    this.lives = h('div', { class: 'picks', role: 'img' }, this.picks);
    this.waves = Array.from({ length: waves }, () => h('i'));
    this.hud.append(h('div', { class: 'steps', 'aria-hidden': true }, this.waves), this.lives);
    this.ask = h('h1', { tabindex: '-1' });
    this.pile = h('div', { class: 'pile', onscroll: () => this.peek() });
    this.who = h('span', { class: 'order-who', svg: figure('soleno') });
    this.board.append(h('div', { class: 'rocks-ask' }, this.ask, this.who), this.pile);
    this.count();
  }

  count() { this.lives.setAttribute('aria-label', `Fallos que te quedan: ${this.run.level.picks - this.wrong}`); }

  /** With very large letters some rocks stay under the edge, and the pile says so. */
  peek() { this.pile.classList.toggle('more', this.pile.scrollHeight - this.pile.scrollTop - this.pile.clientHeight > 16); }

  resized() { this.peek(); }

  async mount() {
    await super.mount({ topics: ['palabras'], train: [{ topic: 'palabras' }] });
    this.setCombo(0);
    await wait(reducedMotion() ? 60 : 500);
    this.fall();
  }

  fall() {
    if (this.gone) return;
    const { ask, rocks } = this.run.rounds[this.wave];
    this.waves.forEach((el, i) => { el.className = i < this.wave ? 'ok' : i === this.wave ? 'now' : ''; });
    this.ask.textContent = ask;
    this.who.innerHTML = figure('soleno');
    this.left = rocks.filter((r) => r.hit).length;
    this.rocks = rocks.map((rocky, i) => h('button', { class: 'rock', style: { '--i': i, '--tilt': `${((i * 37) % 7) - 3}deg` }, onclick: (e) => this.hit(e.currentTarget, rocky) }, h('span', { class: 'rock-art', svg: rock(i + this.wave * 2) }), h('b', {}, rocky.text)));
    this.pile.replaceChildren(...this.rocks);
    this.pile.scrollTop = 0;
    this.peek();
    this.deps.sound.crack();
    this.scene.shake = 1;
    announce(`${ask}. Hay ${rocks.length} piedras.`);
  }

  async hit(el, { text, hit: good, note }) {
    if (this.paused || this.locked || el.disabled) return;
    el.disabled = true;
    const { sound, haptics } = this.deps;
    if (!good) {
      this.wrong += 1;
      this.combo = 0;
      el.classList.add('wrong');
      if (note) { el.append(h('small', {}, note)); this.slips.push({ right: text, text: `${note}.` }); }
      const broken = this.picks[this.picks.length - this.wrong];
      broken?.classList.add('broken');
      this.count();
      sound.wrong();
      haptics.error();
      this.shout('¡Esa no!');
      announce(`${text}: esa no. ${note ?? ''}`);
      if (this.wrong >= this.run.level.picks) this.end();
      return;
    }
    this.right += 1;
    this.combo += 1;
    this.left -= 1;
    el.classList.add('broken');
    sound.crack();
    if (this.combo > 1) sound.right(this.combo);
    haptics.light();
    this.scene.burst(10);
    this.setCombo(Math.min(6, this.combo));
    this.shout(CHEERS[this.right % CHEERS.length], '', Math.min(3, Math.floor(this.combo / 2)));
    announce(`${text}: rota. ${this.left === 1 ? 'Queda' : 'Quedan'} ${this.left}.`);
    if (this.left) return;
    this.locked = true;
    this.who.innerHTML = figure('soleno', 'happy');
    pulse(this.who, 'jump');
    await wait(reducedMotion() ? 100 : 480);
    this.pile.classList.add('roll');
    this.waves[this.wave].className = 'ok';
    sound.whistle(false);
    await wait(reducedMotion() ? 100 : 620);
    this.pile.classList.remove('roll');
    this.locked = false;
    this.wave += 1;
    if (this.wave < this.run.rounds.length) { this.fall(); pulse(this.ask, 'fresh'); } else this.end();
  }

  async end() {
    this.locked = true;
    await wait(reducedMotion() ? 60 : 700);
    const reply = await this.send(() => this.deps.api.finish(this.run.runId, { right: this.right, wrong: this.wrong }));
    if (reply && !this.gone) this.finish(reply.result);
  }
}
