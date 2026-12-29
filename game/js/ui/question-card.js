// One question on a card: it rises, takes one answer and then tells why.
import { FLAVORS, icon, svg } from '../art/sprites.js';
import { h, reducedMotion, rolls } from './dom.js';

const LETTERS = ['A', 'B', 'C', 'D'];
const CHECK = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5,12.5 L10,17.5 L19,7" fill="none" stroke="currentColor" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"/></svg>';
const CROSS = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7,7 L17,17 M17,7 L7,17" fill="none" stroke="currentColor" stroke-width="4" stroke-linecap="round"/></svg>';
/** A tap that comes sooner was meant for the question. */
const SKIP_AFTER = 400;

const sized = (text) => (text.length > 95 ? 'long' : text.length > 60 ? 'mid' : '');
const colours = ({ base, dark, light }) => ({ '--c': base, '--cd': dark, '--cl': light });

/** A name with its emblem, in the colour of the topic. */
export const topicChip = (topic, label = FLAVORS[topic].name) => h('div', { class: 'chip', style: colours(FLAVORS[topic]) },
  h('span', { svg: svg(icon(FLAVORS[topic].icon, '#fff', 3), { x: -13, y: -13, w: 26, h: 26 }) }), label);

/** A card that covers the field and gives its content time to arrive before it can be touched. */
export class Card {
  constructor(cls, top, content, foot = null) {
    this.roll = rolls(h('div', { class: 'card-roll' }, content));
    this.element = h('div', { class: `card ${cls} arriving` }, top, this.roll, foot);
  }

  async rise(field) {
    field.append(this.element);
    await Promise.all(this.element.getAnimations().map((a) => a.finished.catch(() => {})));
    this.element.classList.remove('arriving');
  }

  sink() {
    this.element.classList.add('sink');
    setTimeout(() => this.element.remove(), reducedMotion() ? 0 : 200);
  }
}

export class QuestionCard extends Card {
  /**
   * @param ask { topic, label, note, question: { text, options, hidden } }
   * @param onChoose called once with the option and the milliseconds it took
   */
  constructor({ topic, label, note, question, tools = null }, onChoose) {
    const text = h('h1', { class: `question ${sized(question.text)}`, tabindex: '-1' }, question.text);
    const options = question.options.map((option, i) => h('button', { class: 'option', 'data-i': i, onclick: () => this.choose(i) },
      h('span', { class: 'badge', 'aria-hidden': true }, LETTERS[i]), h('span', { class: 'label' }, option), h('span', { class: 'mark', 'aria-hidden': true })));
    const ask = h('div', { class: 'ask' }, note ?? null, text);
    super('question-card', topicChip(topic, label), [ask, h('div', { class: 'options' }, options)], tools);
    Object.assign(this, { ask, text, options, onChoose, open: false });
    question.hidden.forEach((i) => this.hide(i));
  }

  async rise(field) {
    // Nothing has it when a ride goes on at this very question.
    const keys = document.activeElement === document.body || field.contains(document.activeElement);
    await super.rise(field);
    this.unlock();
    if (keys) this.text.focus({ preventScroll: true });
  }

  unlock() {
    this.asked = performance.now();
    this.open = true;
    this.element.classList.remove('locked');
  }

  choose(i) {
    if (!this.open || this.options[i].disabled) return;
    this.open = false;
    this.element.classList.add('locked');
    this.options[i].classList.add('chosen');
    this.onChoose(i, Math.round(performance.now() - this.asked));
  }

  hide(i) {
    this.options[i].className = 'option gone';
    this.options[i].disabled = true;
  }

  /** @param correct nothing for whoever does not want to be told */
  resolve(chosen, correct) {
    this.element.classList.remove('locked');
    this.element.classList.add('answered');
    if (correct !== undefined) this.mark(correct, 'right', CHECK);
    if (chosen !== correct) this.mark(chosen, 'wrong', CROSS);
  }

  mark(i, name, sign) {
    this.options[i].classList.add(name);
    this.options[i].querySelector('.mark').innerHTML = sign;
  }

  /** The question turns into its own fact and stays until a tap: everybody reads at their own pace, and large letters have to roll. */
  tell(why, note = null) {
    this.ask.replaceChildren(note ?? '', h('p', { class: `question fact ${sized(why) || 'mid'}` }, why), h('button', { class: 'skip' }, 'Toca para seguir'));
    return new Promise((done) => { setTimeout(() => this.element.addEventListener('click', done, { once: true }), SKIP_AFTER); });
  }
}
