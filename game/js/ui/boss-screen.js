// Don Embuste talks. The player says whether each thing is true, and the rope moves to one side or the other.
import { embuste } from '../art/rivals.js';
import { chispaHead, svg } from '../art/sprites.js';
import { goldWagon } from '../art/yard.js';
import { announce, h, peek, pulse, reducedMotion, rolls, wait } from './dom.js';
import { Stage } from './stage.js';

const BOX = { x: -48, y: -124, w: 98, h: 132 };
/** Lower than this he is a green spot. */
const SMALLEST = 48;
/** What he says about his own words, once the player has judged them. */
const REPLIES = {
  caught: ['¡Me agarraste!', '¿Cómo lo supiste?', 'Bueno… casi era verdad.', '¡Shhh, no lo digas tan alto!'],
  fooled: ['¡Ja! ¿Y te lo creíste?', 'Lo digo con tanta seguridad…'],
  honest: ['Hasta a mí se me escapa una verdad.', 'Una de cada diez, para despistar.'],
  doubted: ['¡Para una vez que no miento!', 'Y luego dicen que el desconfiado soy yo.'],
  close: ['Una más y me llevo tu tren.'],
};

export class BossScreen extends Stage {
  constructor(run, deps) {
    super(run, deps);
    this.state = run.state;
    const { pull, slack } = this.state;
    this.wagon = h('span', { class: 'tug-wagon', svg: svg(goldWagon('musica'), { x: -2, y: -60, w: 60, h: 62 }) });
    this.tug = h('div', { class: 'tug', role: 'status' }, h('span', { class: 'tug-end', svg: svg(chispaHead('joy'), { x: -34, y: -42, w: 68, h: 66 }) }),
      h('span', { class: 'tug-rope' }, Array.from({ length: pull + slack - 1 }, () => h('i')), this.wagon), h('span', { class: 'tug-end', svg: svg(embuste('smug'), { x: -28, y: -122, w: 70, h: 72 }) }));
    this.hud.append(this.tug);
    this.face = h('div', { class: 'boss-face' });
    this.bubble = h('div', { class: 'boss-bubble' });
    this.answers = h('div', { class: 'boss-answers' });
    this.roll = rolls(h('div', { class: 'boss-roll', onscroll: () => peek(this.roll) }, this.bubble, this.face, this.answers));
    this.foot = h('div', { class: 'boss-foot' });
    this.ring = h('div', { class: 'boss' }, this.roll, this.foot);
    this.board.append(this.ring);
  }

  async mount() {
    await super.mount({ topics: ['musica', 'sabor'], train: [{ topic: 'musica' }, { topic: 'sabor' }] });
    this.setCombo(1);
    this.pull();
    this.mood('bow');
    this.bubble.replaceChildren(h('p', { class: 'question mid' }, 'Yo nunca miento. Esa fue la primera.'));
    const start = h('button', { class: 'btn sun big', onclick: () => { this.deps.sound.tap(); this.say(); } }, 'A ver, habla');
    this.foot.replaceChildren(start);
    this.deps.sound.rival('embuste');
    announce('Don Embuste: yo nunca miento. Esa fue la primera.');
  }

  resized() { this.fit(); }

  /** What stays under the edge is announced, and Don Embuste steps aside when the words leave him no room. */
  fit() {
    peek(this.roll);
    this.face.classList.toggle('tiny', this.face.clientHeight < SMALLEST);
  }

  mood(mood) { this.face.innerHTML = svg(embuste(mood), BOX); pulse(this.face, 'jump'); }

  /** The wagon stands closer to whoever is winning. */
  pull() {
    const { rope, pull, slack } = this.state;
    this.wagon.style.left = `${((pull - rope) / (pull + slack)) * 100}%`;
    const left = Math.max(0, pull - rope);
    this.tug.setAttribute('aria-label', `Te ${left === 1 ? 'falta' : 'faltan'} ${left} para ganarle. A él, ${Math.max(0, rope + slack)}.`);
  }

  ready() { return this.foot.childElementCount ? this.foot.children : this.locked ? [] : this.buttons ?? []; }

  say() {
    if (this.gone) return;
    const { big, claims, step, rounds } = this.state;
    const turn = step + 1 === rounds ? 'Último turno' : `Turno ${step + 1} de ${rounds}`;
    this.locked = false;
    this.mood('smug');
    this.face.hidden = false;
    this.foot.replaceChildren();
    this.ring.classList.remove('told');
    this.bubble.className = 'boss-bubble';
    this.ring.classList.toggle('is-big', big);
    if (big) {
      this.bubble.replaceChildren(h('small', {}, turn), h('p', { class: 'boss-lead' }, '¡Gran embuste!'), h('p', {}, 'Tres son verdad. ¿Cuál es la mentira?'));
      this.answers.className = 'boss-answers four';
      this.buttons = claims.map((text, i) => h('button', { class: 'option', onclick: () => this.judge(i) }, h('span', { class: 'label' }, text)));
      this.deps.sound.drumroll();
    } else {
      this.bubble.replaceChildren(h('small', {}, turn), h('p', { class: `question ${claims[0].length > 62 ? 'mid' : ''}` }, claims[0]));
      this.answers.className = 'boss-answers two';
      this.buttons = [h('button', { class: 'verdict lie', onclick: () => this.judge(0) }, '¡Embuste!'), h('button', { class: 'verdict truth', onclick: () => this.judge(1) }, '¡Verdad!')];
    }
    this.answers.replaceChildren(...this.buttons);
    this.roll.scrollTop = 0;
    this.fit();
    pulse(this.answers, 'enter');
    announce(`${turn}. ${big ? `Gran embuste. Una es mentira: ${claims.join(' ')}` : `Don Embuste dice: ${claims[0]}`}`);
  }

  async judge(choice) {
    if (this.locked || this.paused) return;
    this.locked = true;
    const { api, sound, haptics } = this.deps;
    const { step, big } = this.state;
    sound.lock();
    haptics.light();
    this.buttons[choice].classList.add('chosen');
    const [feedback] = await Promise.all([this.send(() => api.judge(this.run.runId, step, choice)), wait(420)]);
    if (this.gone || !feedback) return;
    const { wasCorrect, answer, lie, truth, why, state, result } = feedback;
    this.state = state;
    this.buttons.forEach((el, i) => { el.classList.add(i === answer ? 'right' : i === choice ? 'wrong' : 'dim'); el.disabled = true; });
    this.pull();
    this.combo = wasCorrect ? (this.combo ?? 0) + 1 : 0;
    this.setCombo(Math.min(6, this.combo + 1));
    this.mood(wasCorrect ? 'beaten' : 'smug');
    if (wasCorrect) { sound.right(this.combo); haptics.success(); this.scene.burst(big ? 40 : 14); this.shout(big ? '¡Vale por dos!' : '¡No te engaña!', '', big ? 3 : Math.min(3, this.combo - 1)); }
    else { sound.wrong(); haptics.error(); this.scene.shake = 1; setTimeout(() => sound.rival('embuste'), 500); }
    const verdict = big ? (wasCorrect ? '¡Esa era! La verdad es esta:' : 'Era la tachada. La verdad es esta:') : lie ? `${wasCorrect ? '¡Era embuste!' : 'Te engañó.'} La verdad es esta:` : wasCorrect ? '¡Sí, era verdad!' : 'Pues era verdad';
    const said = REPLIES[!wasCorrect && !result && state.rope - 1 <= -state.slack ? 'close' : lie ? (wasCorrect ? 'caught' : 'fooled') : wasCorrect ? 'honest' : 'doubted'];
    this.bubble.className = `boss-bubble ${wasCorrect ? 'good' : 'bad'}`;
    // Among four, the words need the room of the face and of the ones that were true.
    this.face.hidden = big;
    this.ring.classList.add('told');
    this.bubble.replaceChildren(h('p', { class: 'boss-lead' }, verdict), h('p', { class: 'boss-truth' }, truth), h('p', {}, why), h('small', {}, `—${said[step % said.length]}`));
    this.fit();
    announce(`${wasCorrect ? 'Correcto' : 'No era así'}. ${verdict} ${truth} ${why}`);
    await new Promise((done) => {
      const next = h('button', { class: 'btn sun big', onclick: () => { sound.tap(); done(); } }, result ? (result.won ? '¡A la estación!' : 'Seguir') : 'Que siga hablando');
      setTimeout(() => { if (!this.gone) { this.foot.append(next); this.roll.scrollTop = 0; this.fit(); next.focus({ preventScroll: true }); } }, reducedMotion() ? 100 : 500);
    });
    if (this.gone) return;
    if (result) this.finish(result); else this.say();
  }
}
