// «Parejas»: turn two over and, if they go together, they stay. A level has no clock and cannot be lost: only the slips
// take stars, a pair missed with a card that had been seen already. On the open line the clock is on, table after table.
import { BACK, face } from '../art/cards.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { chispaHead, star, svg } from '../art/sprites.js';
import { shuffled } from '../core/random.js';
import { Clock, Goal } from './clock.js';
import { announce, h, hop, reducedMotion, wait } from './dom.js';
import { Stage } from './stage.js';

const CHEERS = ['¡Pareja!', '¡Eso es!', '¡Otra más!', '¡Vas volando!'];
/** Two that do not go together stay in sight this long. Whoever is faster just turns the next one over. */
const LOOK_MS = 1200;
const SWAP_MS = 820;
const DEALT = [{ transform: 'translateY(40px) rotate(-8deg) scale(.7)', opacity: 0 }, { transform: 'none', opacity: 1 }];
const HEAD = svg(chispaHead('happy'), { x: -34, y: -42, w: 68, h: 66 });

export class CardsScreen extends Stage {
  constructor(run, deps) {
    super(run, deps);
    const { seconds, rule, world } = run.level;
    Object.assign(this, { table: 0, right: 0, wrong: 0, combo: 0, turns: 0, open: [], cards: [], locked: true });
    this.goal = new Goal(this, run.level);
    this.clock = seconds ? new Clock(this, seconds) : null;
    this.lights = seconds ? [] : [0, 1, 2].map(() => h('i', { svg: svg(star(), { x: -16, y: -16, w: 32, h: 32 }) }));
    this.hud.append(this.goal.element, this.clock?.element ?? h('div', { class: 'lights', role: 'img', 'aria-label': 'Tres estrellas' }, this.lights));
    this.felt = h('div', { class: `felt is-${world ?? 'playa'}` });
    this.tip = h('p', { class: 'tip', role: 'status' }, rule);
    this.head = h('span', { class: 'foot-face', svg: HEAD });
    this.board.append(this.felt, h('footer', { class: 'foot' }, this.head, this.tip));
    this.deal();
  }

  async mount() {
    await super.mount({ topics: ['musica', 'mundo'], train: [{ topic: 'musica' }, { topic: 'mundo' }] });
    if (this.gone) return;
    this.setCombo(this.clock ? 2 : 0);
    for (const n of this.clock ? ['3', '2', '1'] : []) {
      this.shout(n);
      this.deps.sound.tick();
      await wait(reducedMotion() ? 200 : 600);
      if (this.gone) return;
    }
    if (this.clock) this.shout('¡Vámonos!');
    this.clock?.start();
    this.locked = false;
  }

  unmount() {
    this.clock?.stop();
    clearTimeout(this.timer);
    super.unmount();
  }

  deal() {
    const { columns, cards } = this.run.rounds[this.table];
    this.cards = cards.map((card) => {
      const { name, art, isTurned } = card.text ? { name: card.text } : face(card.face);
      const front = h('span', { class: `flip-front${art ? '' : ' is-text'}${isTurned ? ' turned' : ''}`, svg: art }, art ? null : card.text);
      const it = { pair: card.pair, name, isSeen: false, isOpen: false, isOut: false };
      it.el = h('button', { class: 'memo', onclick: () => this.turn(it) }, h('span', { class: 'flip' }, h('span', { class: 'flip-back', svg: BACK }), front));
      return it;
    });
    this.felt.classList.toggle('wide', columns === 2);
    this.felt.style.setProperty('--cols', columns);
    this.felt.style.setProperty('--rows', Math.ceil(cards.length / columns));
    this.felt.replaceChildren(...this.cards.map(({ el }) => el));
    this.cards.forEach((it, i) => {
      this.name(it);
      if (!reducedMotion()) it.el.animate(DEALT, { duration: 300, delay: i * 26, easing: 'cubic-bezier(.2, 1.3, .4, 1)', fill: 'backwards' });
    });
  }

  /** What a card says to whoever cannot see it. */
  name(it) { it.el.setAttribute('aria-label', `Carta ${this.cards.indexOf(it) + 1}: ${it.isOut ? `${it.name}, ya tiene pareja` : it.isOpen ? it.name : 'tapada'}`); }

  face(it, isOpen) {
    it.isOpen = isOpen;
    it.el.classList.toggle('open', isOpen);
    this.name(it);
  }

  /** @param art who says it: Chispa, unless it is somebody else */
  tell(text, art = HEAD) {
    this.tip.textContent = text;
    this.head.innerHTML = art;
  }

  ready() { return this.locked ? [] : this.cards.filter((it) => !it.isOut && !it.isOpen).slice(0, 8).map(({ el }) => el); }

  turn(it) {
    if (this.paused || this.locked) return;
    if (this.open.length === 2) { this.cover(); if (this.locked) return; }
    if (it.isOut || it.isOpen) { hop([it.el]); return; }
    const [first] = this.open;
    const wasSeen = it.isSeen;
    it.isSeen = true;
    this.face(it, true);
    this.open.push(it);
    if (!first) {
      this.deps.sound.flip();
      this.couldKnow = this.cards.some((other) => other !== it && other.pair === it.pair && other.isSeen);
      announce(it.name);
      return;
    }
    this.turns += 1;
    if (first.pair === it.pair) this.match(first, it); else this.miss(first, it, this.couldKnow || wasSeen);
  }

  miss(first, it, isSlip) {
    const { sound, haptics } = this.deps;
    if (isSlip) {
      this.wrong += 1;
      this.combo = 0;
      this.setCombo(this.clock ? 2 : 0);
      sound.wrong();
      haptics.error();
      it.el.classList.add('slip');
      if (!this.clock) this.dim();
    } else sound.flip();
    if (!this.clock) this.tell(isSlip ? 'Un descuido: ya habías visto una de esas.' : 'Primera vez que las ves: no cuenta como fallo.');
    announce(`${first.name} y ${it.name}: no van juntas.${isSlip ? ' Un descuido.' : ''}`);
    this.look();
  }

  /** While the game is paused or nobody looks, they stay: what comes next has to be seen. */
  look() { this.timer = setTimeout(() => { if (this.paused || this.deps.away()) this.look(); else this.cover(); }, LOOK_MS); }

  /** The stars that this game is still heading for. */
  dim() {
    const left = 1 + this.run.level.slips.filter((most) => this.wrong <= most).length;
    this.lights.forEach((el, i) => el.classList.toggle('lost', i >= left));
    this.lights[0].parentElement.setAttribute('aria-label', left === 1 ? 'Una estrella' : `${left === 2 ? 'Dos' : 'Tres'} estrellas`);
  }

  cover() {
    clearTimeout(this.timer);
    for (const it of this.open.splice(0)) { this.face(it, false); it.el.classList.remove('slip'); }
    this.trick();
  }

  async match(first, it) {
    const { sound, haptics } = this.deps;
    this.open = [];
    for (const one of [first, it]) { one.isOut = true; one.el.classList.add('out'); this.name(one); }
    this.right += 1;
    this.combo += 1;
    const left = this.cards.filter((one) => !one.isOut).length / 2;
    sound.right(this.combo);
    haptics.light();
    this.scene.burst(10);
    this.setCombo(Math.min(6, this.combo + (this.clock ? 2 : 0)));
    this.shout(CHEERS[(this.right - 1) % CHEERS.length], '', Math.min(3, Math.floor(this.combo / 2)));
    this.goal.count(this.right);
    announce(`${first.name === it.name ? it.name : `${first.name} ${it.name}`}: pareja. ${left === 1 ? 'Queda' : 'Quedan'} ${left}.`);
    if (left) {
      if (!this.clock) this.tell(left === 1 ? 'Queda una pareja.' : `Quedan ${left} parejas.`);
      this.trick();
      return;
    }
    this.locked = true;
    await wait(reducedMotion() ? 100 : 700);
    if (this.gone || this.over) return;
    this.table += 1;
    if (!this.run.rounds[this.table]) { this.end(this.clock ? '¡Todas!' : '¡Completo!'); return; }
    sound.whistle(false);
    this.deal();
    this.locked = false;
  }

  /** El Despiste changes two cards of place, in sight: whoever follows them loses nothing. */
  async trick() {
    const { swap } = this.run.rounds[this.table];
    const down = this.cards.filter((it) => !it.isOut);
    if (!swap || this.turns % swap || down.length < 4) return;
    this.locked = true;
    const [a, b] = shuffled(down, Math.random);
    const [from, to] = [a, b].map(({ el }) => el.getBoundingClientRect());
    const [i, j] = [a, b].map((it) => this.cards.indexOf(it));
    [this.cards[i], this.cards[j]] = [b, a];
    this.felt.replaceChildren(...this.cards.map(({ el }) => el));
    [a, b].forEach((it) => { this.name(it); it.el.classList.add('moved'); });
    this.tell('El Despiste cambió esas dos de lugar.', svg(rival('despiste'), RIVAL_BOX));
    this.deps.sound.rival('despiste');
    announce(`El Despiste cambió la carta ${i + 1} con la ${j + 1}.`);
    const slide = ({ el }, x, y, lift) => el.animate([{ transform: `translate(${x}px, ${y}px)` }, { transform: `translate(${x / 2 + lift}px, ${y / 2 + lift}px) scale(1.12)` }, { transform: 'none' }], { duration: SWAP_MS, easing: 'ease-in-out' });
    if (!reducedMotion()) { slide(a, from.left - to.left, from.top - to.top, 16); slide(b, to.left - from.left, to.top - from.top, -16); }
    await wait(SWAP_MS);
    [a, b].forEach(({ el }) => el.classList.remove('moved'));
    if (!this.over) this.locked = false;
  }

  async end(word) {
    if (this.over) return;
    this.over = true;
    this.locked = true;
    this.clock?.stop();
    clearTimeout(this.timer);
    this.shout(word, '', 3);
    const reply = await this.send(() => this.deps.api.finish(this.run.runId, { right: this.right, wrong: this.wrong }));
    if (reply && !this.gone) this.finish(reply.result);
  }
}
