// The yard: an order, up to three sidings and some coal. Only the front wagon of a siding can be taken, and
// every question burns one lump, right or wrong. The screen draws the state that the server sends and nothing
// else, so a run can be left and taken up again at any point.
import { figure, nameOf } from '../art/cast.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { chispaHead, FLAVORS, icon, soleno, star, svg } from '../art/sprites.js';
import { cargo, cargoBox, goldWagon, lump, slotArt, TOOLS, wagonArt } from '../art/yard.js';
import { chain, isFree } from '../core/yard.js';
import { BALLOONS } from '../engine/inspector.js';
import { OPTIONS_LEFT } from '../engine/world.js';
import { announce, fly, h, hop, plural, pulse, reducedMotion, shrug, wait } from './dom.js';
import { asks, lack } from './order.js';
import { Card, QuestionCard } from './question-card.js';
import { gives, RIVALS, takes } from './rivals.js';
import { Stage } from './stage.js';

const TUNNEL_MS = 460;
const CHEERS = [['¡Bien!', '¡Eso!', '¡Así es!'], ['¡Dulce!', '¡Sabroso!'], ['¡Vas volando!', '¡Qué vapor!'], ['¡Imparable!', '¡Ingenio puro!']];
const COLORS = { Rojo: '#FF4668', Azul: '#2C93FF', Verde: '#35BF5C', Amarillo: '#FFC531' };
const HAND = '<svg viewBox="0 0 48 56" aria-hidden="true"><path d="M17,53 C11,46 6,39 4,33 C3,29 8,27 11,30 L16,35 V9 C16,3 25,3 25,9 V24 C26,20 33,21 33,26 C34,22 41,24 41,29 C42,27 46,29 46,33 C46,42 43,48 40,53 Z" fill="#fff" stroke="#2B1650" stroke-width="3" stroke-linejoin="round"/></svg>';
const LESSONS = {
  1: ['Toca el vagón y responde.', 'Cada respuesta gasta 1 de carbón.', 'El carbón que te sobra se vuelve estrellas.'],
  2: ['Dos vías. Solo sale el vagón de delante: tú eliges de cuál.', 'Si fallas, un rival se lleva el vagón. Pronto te lo trae.'],
  3: ['Lo que te piden puede venir detrás: abre paso.', 'Tres iguales seguidos hacen un vagón de oro, y te devuelve 1 de carbón.'],
  5: ['Mira el pedido y lo que viene detrás antes de elegir vía.'],
  7: ['La Diva pide oro: tres iguales seguidos.'],
  8: ['Los vagones dobles valen por dos, pero traen preguntas más difíciles.'],
  10: ['Los cofres vienen detrás: hay que sacar lo de delante.'],
};
/** A wagon of another day. It is no joker: that is the help that removes an option. */
const WILD = 'Los vagones de otro día valen por cualquier tema que te falte.';
const SKY = 'Mira el cielo: Don Soleno pregunta después.';
/** How many misses offer not to be told the answer. After that, the switch of the pause is enough. */
const OFFERS = 3;
/** How big the first, second and third wagon of a siding are, and where their art starts and ends. */
const SCALE = [1, 0.6, 0.48];
const EDGE = { left: 13, single: 70, double: 126 };
const end = (wagon) => (wagon.double ? EDGE.double : EDGE.single);

/** A wagon that is behind another is explained this many times in a ride; the front one stays ready for this long. */
const CALLS = 2;
const CALLED_MS = 4000;
/** A second joker this soon is a finger that hurries, not somebody who wants another one. */
const AGAIN_MS = 600;
/** A star that is lost, with something to read beside it and without. */
const FALL_MS = { told: 3200, plain: 1100 };

const STARS = [0, 1, 2];
const heat = (combo) => (combo >= 5 ? 3 : combo >= 3 ? 2 : combo === 2 ? 1 : 0);
const face = (key, mood = 'smug') => svg(rival(key, mood), RIVAL_BOX);
/** A dot of the colour, the emblem of the topic, or nothing when the answer is a number. */
function swatchArt(name) {
  if (COLORS[name]) return h('i', { style: { '--c': COLORS[name] } });
  const topic = Object.values(FLAVORS).find((f) => f.name === name);
  return topic ? h('i', { class: 'emblem', style: { '--c': topic.base }, svg: svg(icon(topic.icon, '#fff', 3), { x: -13, y: -13, w: 26, h: 26 }) }) : null;
}

export class YardScreen extends Stage {
  constructor(run, deps) {
    super(run, deps);
    this.state = run.state;
    this.line = run.type === 'line';
    this.busy = true;
    this.cars = new Map();
    this.places = [];
    this.calls = 0;
    this.build();
  }

  build() {
    const { state } = this;
    if (this.line) {
      this.steps = h('div', { class: 'steps', role: 'img' }, Array.from({ length: this.run.level.questions }, () => h('i')));
      this.hud.append(this.steps);
    } else {
      this.heap = h('span', { class: 'heap' });
      this.count = h('b');
      this.stars = STARS.map(() => h('i', { svg: svg(star(), { x: -16, y: -16, w: 32, h: 32 }) }));
      this.coal = h('div', { class: 'coal', role: 'img' }, this.heap, this.count, h('span', { class: 'ahead' }, this.stars));
      this.lumps = [];
      this.hud.append(this.coal);
      this.slots = state.order.map(({ kind }) => h('li', { class: 'slot', svg: slotArt(kind) }));
      [this.customer] = this.run.level.says;
      this.who = h('span', { class: 'order-who', svg: figure(this.customer) });
      this.order = h('div', { class: 'order' }, h('ul', { class: 'slots', 'aria-label': `Pedido de ${nameOf(this.customer)}` }, this.slots), this.who);
    }
    this.sidings = h('div', { class: `sidings${state.lanes.length === 1 ? ' one' : ''}` }, state.lanes.map((_, i) => h('button', { class: 'siding', onclick: (e) => this.pick(i, e) }, h('span', { class: 'plate' }))));
    this.tip = h('p', { class: 'tip', role: 'status' });
    this.foot = h('footer', { class: 'foot' }, h('span', { class: 'foot-face', svg: svg(chispaHead('happy'), { x: -34, y: -42, w: 68, h: 66 }) }), this.tip);
    if (this.run.level.tools?.includes('shunt') && state.lanes.length > 1) {
      this.shuntTool = this.tool('shunt', () => this.armShunt());
      this.foot.append(this.shuntTool);
    }
    this.field = h('div', { class: 'field' }, this.sidings, this.foot);
    this.board.append(...[this.order, this.field].filter(Boolean));
  }

  async mount() {
    const { state } = this;
    const topics = new Set([...state.lanes.flat(), ...state.train].map((w) => w.topic));
    state.order.forEach(({ kind }) => { if (FLAVORS[kind]) topics.add(kind); });
    await super.mount({ topics: [...topics], train: state.train });
    this.draw();
    this.setCombo(state.combo);
    if (this.run.fed) await this.stoke(); else await wait(reducedMotion() ? 60 : 560);
    this.next();
  }

  /** A lost ride goes on: its new coal is counted into the heap. */
  async stoke() {
    this.shout('¡Más carbón!', `+${this.run.fed}`, 1);
    for (let coal = this.state.coal - this.run.fed; coal <= this.state.coal; coal++) {
      this.drawCoal(coal);
      this.deps.sound.coal();
      await wait(reducedMotion() ? 0 : 170);
    }
  }

  resized() { this.draw(); }

  /* ---------- Drawing the state ---------- */

  draw() {
    this.hush();
    this.called = null;
    this.drawCoal();
    this.drawStars();
    this.drawOrder();
    this.state.lanes.forEach((wagons, i) => this.drawSiding(i, wagons));
    this.drawFoot();
  }

  drawCoal(coal = this.state.coal) {
    if (this.line) { this.drawSteps(); return; }
    while (this.lumps.length < Math.max(coal, this.run.level.coal)) {
      const el = h('span', { class: 'lump', svg: lump() });
      this.lumps.push(el);
      this.heap.append(el);
    }
    this.lumps.forEach((el, i) => el.classList.toggle('on', i < coal));
    this.count.textContent = String(coal);
    this.coal.classList.toggle('low', coal <= 2);
  }

  /** The stars that this ride is still heading for. One that is lost falls off the bar. @param why what took it, when it was not a mistake */
  drawStars(why = '') {
    if (!this.stars) return;
    const { coal, ahead } = this.state;
    this.stars.forEach((el, i) => {
      if (el.classList.contains('on') && i >= ahead) this.drop(el, i === ahead ? why : '');
      el.classList.toggle('on', i < ahead);
    });
    this.coal.setAttribute('aria-label', `Carbón: ${coal}. Vas para ${plural(ahead, 'estrella', 'estrellas')}.`);
  }

  /** It falls to the rails. With something to say it hangs for as long as it takes to read it. */
  drop(el, why) {
    if (reducedMotion() && !why) return;
    const [seat, box, sky] = [el, this.element, this.canvas].map((place) => place.getBoundingClientRect());
    const fallen = h('span', { class: `fallen${why ? ' told' : ''}`, 'aria-hidden': true, style: {
      left: `${seat.left - box.left}px`, top: `${seat.top - box.top}px`, width: `${seat.width}px`, height: `${seat.height}px`, '--fall': `${sky.bottom - 62 - seat.top}px`,
    } }, h('i', { svg: svg(star(), { x: -16, y: -16, w: 32, h: 32 }) }), why ? h('b', { class: 'tag' }, why) : null);
    this.element.append(fallen);
    setTimeout(() => fallen.remove(), FALL_MS[why ? 'told' : 'plain']);
  }

  drawSteps() {
    const { marks, doubleAt } = this.state;
    [...this.steps.children].forEach((el, i) => { el.className = `${i < marks.length ? (marks[i] ? 'ok' : 'bad') : i === marks.length ? 'now' : ''}${i === doubleAt ? ' twice' : ''}`; });
    this.steps.setAttribute('aria-label', `Pregunta ${Math.min(marks.length + 1, this.steps.children.length)} de ${this.steps.children.length}`);
  }

  drawOrder() {
    this.slots?.forEach((el, i) => {
      const { kind, full } = this.state.order[i];
      el.classList.toggle('full', full);
      const name = { any: 'Cualquier tema', gold: 'Vagón de oro', chest: 'Cofre' }[kind] ?? FLAVORS[kind].name;
      el.setAttribute('aria-label', full ? `${name}, listo` : name);
    });
  }

  drawSiding(i, wagons) {
    const el = this.sidings.children[i];
    const [front, second, third] = wagons;
    el.classList.toggle('empty', !front);
    el.setAttribute('aria-disabled', String(!front));
    const { clientWidth: width, clientHeight: height } = el;
    const unit = Math.min(this.state.lanes.length === 1 ? 2.3 : 1.62, Math.max(1, height / 84));
    const size = (w, at) => unit * SCALE[at] * (w.double ? 0.74 : 1);
    const places = [];
    this.places[i] = places;
    if (front) places[0] = { x: -2, k: size(front, 0) };
    if (third) places[2] = { x: width - 10 - end(third) * size(third, 2), k: size(third, 2) };
    if (second) places[1] = { x: (third ? places[2].x + EDGE.left * places[2].k - 5 : width - 10) - end(second) * size(second, 1), k: size(second, 1) };

    const ids = new Set(wagons.map((w) => w.id));
    el.querySelectorAll('.car').forEach((car) => { if (!ids.has(Number(car.dataset.id))) { this.cars.delete(Number(car.dataset.id)); car.remove(); } });
    wagons.forEach((wagon, at) => this.drawCar(el, wagon, places[at], at, width));

    const plate = el.firstChild;
    if (this.run.level.number === 1 && !this.state.step && !this.hand) { this.hand = h('i', { class: 'hand', svg: HAND }); el.append(this.hand); }
    if (!front) { plate.replaceChildren(); el.setAttribute('aria-label', `Vía ${i + 1}: vacía`); return; }
    const { name, base, dark, light } = FLAVORS[front.topic];
    for (const [key, value] of Object.entries({ '--c': base, '--cd': dark, '--cl': light })) el.style.setProperty(key, value);
    plate.style.left = `${places[0].x + end(front) * places[0].k + 8}px`;
    plate.style.right = `${second ? width - places[1].x - EDGE.left * places[1].k + 4 : 14}px`;
    const [reason, kind] = this.reason(wagons, i);
    plate.replaceChildren(h('b', {}, name), reason ? h('small', { class: kind ?? '' }, reason) : '');
    el.querySelectorAll('.away').forEach((chip) => chip.remove());
    this.state.away.filter((a) => a.lane === i).forEach((a, n) => el.append(h('span', { class: 'away', style: { '--n': n } }, h('span', { svg: face(a.wagon.rival) }), `vuelve en ${a.turns}`)));
    const behind = [second, third].filter(Boolean).map((w) => FLAVORS[w.topic].name).join(' y ');
    el.setAttribute('aria-label', `Vía ${i + 1}: ${name}${reason ? `, ${reason}` : ''}.${behind ? ` Detrás: ${behind}.` : ''}`);
  }

  /** Wagons keep their element while they are on a siding, so they roll to their next place by themselves. */
  drawCar(el, wagon, { x, k }, at, width) {
    const look = [wagon.topic, wagon.rival, wagon.chest, wagon.double].join();
    let car = this.cars.get(wagon.id);
    if (!car) {
      const box = cargoBox(wagon);
      car = h('span', { class: 'car', 'data-id': wagon.id, style: { width: `${box.w}px`, height: `${box.h}px`, transform: `translateX(${at === 0 && wagon.again ? -150 : width + 24}px) scale(${k})` } });
      this.cars.set(wagon.id, car);
    }
    if (car.look !== look) { car.look = look; car.innerHTML = svg(cargo(wagon), cargoBox(wagon)); }
    if (car.parentElement !== el) { el.append(car); void car.offsetWidth; }
    car.dataset.at = at;
    car.style.transform = `translateX(${x}px) scale(${k})`;
  }

  /** What is true about the front wagon. The first stations also say what it is good for; later, that is the game. */
  reason([front, ...behind], lane) {
    const { good, lanes, order } = this.state;
    if (front.wild) return [front.promised ? 'la que te prometí: vale por cualquiera' : 'gratis y vale por cualquiera', 'hot'];
    if (front.again) return [isFree(this.state, front) ? 'gratis si aciertas' : 'todavía hace falta', 'hot'];
    // Where there is no order, there is nothing that it could stand for.
    if (front.promised) return ['la que te prometí', 'hot'];
    if (front.rival) return [`la trae ${RIVALS[front.rival].name}`, 'hot'];
    const advice = this.run.level.hints && (good?.includes(lane) ? this.advice(front, behind) : lanes.length > 1 && asks(order, front.topic) && ['está en el pedido']);
    if (advice) return advice;
    if (front.chest) return ['lleva un cofre', 'gold'];
    return [front.double ? 'vale por dos' : ''];
  }

  /** Why this siding is one of the best. With a single one there is nothing to choose: it only says what comes. */
  advice(front, behind) {
    const { order, train, lanes } = this.state;
    const alone = lanes.length === 1;
    const links = train.at(-1)?.topic === front.topic ? chain(train) : 0;
    if (links === 2 || (links === 1 && front.double)) return [alone ? '¡da oro!' : '¡este da el vagón de oro!', 'gold'];
    if (alone) return links ? ['¡van dos!'] : null;
    if (front.chest) return ['lleva un cofre', 'gold'];
    if (asks(order, 'chest') && behind[0]?.chest) return ['detrás viene un cofre'];
    if (asks(order, front.topic)) return [links ? 'está en el pedido: ¡van dos!' : 'está en el pedido'];
    const next = behind.find((w) => asks(order, w.topic));
    if (next) return [`abre paso a ${FLAVORS[next.topic].name}`];
    return asks(order, 'chest') && behind.some((w) => w.chest) ? ['abre paso a un cofre'] : null;
  }

  drawFoot() {
    const text = this.line ? '' : this.arming ? 'Toca una vía: su primer vagón se va al final.' : this.advise();
    // It speaks to screen readers too, and drawing the yard again must not repeat it.
    if (this.tip.textContent !== text) this.tip.textContent = text;
    if (this.shuntTool) this.drawTool(this.shuntTool, 'shunt');
  }

  /** One sentence at a time: the lesson of the station, or what is missing. */
  advise() {
    const { step, order, coal, best, over, lanes } = this.state;
    const { text, one } = lack(order);
    const need = `${one ? 'Falta' : 'Faltan'} ${text}`;
    const lesson = LESSONS[this.run.level.number]?.[step] ?? (this.run.shows?.some((s) => s.step === step) ? SKY : null) ?? (step < 2 && lanes.some(([w]) => w?.wild) && order.some(({ kind, full }) => !full && FLAVORS[kind]) ? WILD : null);
    if (lesson) return lesson;
    if (over) return 'El carbón ya no da. Lo que aprendas sí cuenta.';
    if (best === null) return `${need}, y con lo que se ve no alcanza. ¡A buscar!`;
    return best ? `${need}. Te queda carbón para ${coal}.` : `Carbón justo: cada una cuenta. ${need}.`;
  }

  /* ---------- Tools ---------- */

  tool(key, onclick) {
    const { name, hint, art } = TOOLS[key];
    const el = h('button', { class: `tool tool-${key}`, onclick }, h('span', { class: 'art', svg: art }), h('span', { class: 'words' }, h('b', {}, name), h('small', {}, hint)), h('i', { class: 'count' }));
    this.drawTool(el, key);
    return el;
  }

  /** Why a tool rests, if it does. Three in one ride at most, and none is sold here: help is not a shop. */
  rests(key) {
    const { helped, options = [], hidden = [] } = this.question ?? {};
    const isJoker = key === 'whistle';
    if (isJoker && options.length - hidden.length <= OPTIONS_LEFT) return 'Ya solo quedan dos';
    if (key !== 'shunt' && helped && !(isJoker && helped === key)) return 'Esta pregunta ya tiene ayuda';
    if (!this.state.toolsLeft) return 'Ya usaste tres en este viaje';
    return this.run.profile.tools[key] ? null : 'Se te acabaron: hay más antes de subir';
  }

  drawTool(el, key) {
    const many = this.run.profile.tools[key];
    const armed = key === 'brake' && Boolean(this.question?.brake);
    const why = this.rests(key);
    const hint = armed ? 'Listo: puedes fallar una vez' : why ?? TOOLS[key].hint;
    el.querySelector('.count').textContent = String(many);
    el.querySelector('small').textContent = hint;
    el.classList.toggle('armed', armed);
    el.classList.toggle('rest', Boolean(why) && !armed);
    el.setAttribute('aria-disabled', String(Boolean(why)));
    el.setAttribute('aria-label', `${TOOLS[key].name}: ${hint}. Te ${many === 1 ? 'queda' : 'quedan'} ${many}`);
  }

  async spend(use) {
    this.deps.haptics.light();
    try {
      const reply = await use(this.deps.api);
      this.run.profile = reply.profile;
      this.state.toolsLeft -= 1;
      return reply;
    } catch { this.deps.sound.tick(); return null; }
  }

  questionTools() {
    if (this.state.canDouble) return this.doubleTool();
    const owned = ['whistle', 'brake'].filter((key) => this.run.level.tools?.includes(key));
    if (this.run.kind !== 'level' || this.state.lastStop || !owned.length) return null;
    this.whistle = owned.includes('whistle') ? this.tool('whistle', () => this.useWhistle()) : null;
    this.brake = owned.includes('brake') ? this.tool('brake', () => this.useBrake()) : null;
    return h('div', { class: 'tools' }, this.whistle, this.brake);
  }

  drawTools() {
    if (this.whistle) this.drawTool(this.whistle, 'whistle');
    if (this.brake) this.drawTool(this.brake, 'brake');
  }

  /** The daily express has one double wagon, and the player chooses where it goes: knowing what you know pays. */
  doubleTool() {
    const last = this.state.lanes[0].length === 1;
    this.double = last;
    const words = (on) => (last ? ['Este va doble', 'Era el último: vale por dos'] : on ? ['¡Este va doble!', 'Vale por dos si aciertas'] : ['Ponle el doble', '¿Te la sabes? Vale por dos']);
    const [name, hint] = [h('b'), h('small')];
    const art = `${wagonArt(this.state.lanes[0][0].topic)}`;
    const flip = () => {
      if (last) { this.refuse(el, this.ready()); return; }
      this.double = !this.double;
      this.deps.sound.couple();
      this.deps.haptics.light();
      draw();
    };
    const el = h('button', { class: 'tool tool-double', 'aria-disabled': String(last), onclick: flip }, h('span', { class: 'art twins' }, h('i', { svg: art }), h('i', { svg: art })), h('span', { class: 'words' }, name, hint));
    const draw = () => {
      [name.textContent, hint.textContent] = words(this.double);
      el.setAttribute('aria-pressed', String(this.double));
    };
    draw();
    return h('div', { class: 'tools' }, el);
  }

  async useWhistle() {
    const { question } = this;
    if (!this.card.open) return;
    if (performance.now() - this.jokedAt < AGAIN_MS) { hop(this.ready()); return; }
    if (this.rests('whistle')) { this.refuse(this.whistle, this.ready()); return; }
    const { helped } = question;
    this.jokedAt = performance.now();
    question.helped = 'whistle';
    this.deps.sound.flip();
    const reply = await this.spend((api) => api.whistle(this.run.runId, this.state.step, this.lane));
    if (!reply) { question.helped = helped; return; }
    question.hidden = reply.hidden;
    reply.hidden.forEach((i) => this.card.hide(i));
    this.drawTools();
  }

  async useBrake() {
    const { question } = this;
    if (!this.card.open) return;
    if (this.rests('brake')) { this.refuse(this.brake, this.ready()); return; }
    question.helped = 'brake';
    this.deps.sound.tick();
    if (!await this.spend((api) => api.brake(this.run.runId, this.state.step, this.lane))) { question.helped = false; return; }
    question.brake = true;
    this.drawTools();
  }

  armShunt(on = !this.arming) {
    if (this.busy) return;
    if (this.rests('shunt')) { this.refuse(this.shuntTool, this.fronts()); return; }
    this.hush();
    this.arming = on;
    this.deps.sound.tick();
    this.element.classList.toggle('shunting', on);
    this.drawFoot();
  }

  async useShunt(i) {
    this.armShunt(false);
    this.busy = true;
    this.deps.sound.roll();
    const reply = await this.spend((api) => api.shunt(this.run.runId, this.state.step, i));
    if (reply) { this.state = reply.state; this.draw(); announce(`El vagón se fue al final de la vía ${i + 1}.`); }
    this.busy = false;
  }

  /* ---------- One question ---------- */

  /** The yard waits for the player, unless somebody else has something to say first. */
  next() {
    if (this.gone) return;
    const { state } = this;
    if (state.visit) { this.inspect(state.visit); return; }
    this.run.shows?.filter((s) => s.step === state.step && !s.shown).forEach((s) => { s.shown = true; setTimeout(() => this.pass(s.sight), 500); });
    if (state.lastStop) { this.lastStop(state.lastStop); return; }
    this.busy = false;
    if (this.line) this.take(0);
    // The question takes the focus with it.
    else if (document.activeElement === document.body || this.card?.element.contains(document.activeElement)) this.sidings.querySelector('.siding:not(.empty)')?.focus({ preventScroll: true });
  }

  /** A balloon that Don Soleno will ask about: it is heard, and the foot says where to look. */
  pass(sight) {
    if (this.gone) return;
    this.scene.pass(sight, 8);
    this.deps.sound.balloon();
    announce(`Un globo ${BALLOONS[sight].toLowerCase()} cruza el cielo.`);
  }

  /** The wagons that can leave now. */
  fronts() { return this.state.lanes.flatMap(([front]) => (front ? [this.cars.get(front.id)] : [])); }

  ready() {
    if (!this.busy) return this.fronts();
    if (this.card?.open) return this.card.options.filter((el) => !el.disabled);
    return [...this.element.querySelectorAll('.swatch:not(:disabled), .skip, .why .btn')];
  }

  /**
   * A tap on a siding takes its front wagon. Where the screen gives hints, a wagon that is behind and carries something
   * else answers first: see `call`. It does it once in a row for each siding, and twice in a ride.
   */
  pick(i, { detail, clientX, clientY }) {
    const [front, ...behind] = this.state.lanes[i];
    if (!front) { this.idle(i); return; }
    // The box of a wagon has room to spare around the drawing: over it hangs the name of the front one.
    const under = ({ id }) => {
      const { left, top, width, height } = this.cars.get(id).getBoundingClientRect();
      const [x, y] = [(clientX - left) / width, (clientY - top) / height];
      return x > 0.15 && x < 0.95 && y > 0.32;
    };
    // A key press has no place on the screen (detail is 0): it always means the siding.
    const listens = detail && this.run.level.hints && !this.busy && !this.arming && this.called !== i && this.calls < CALLS;
    const eager = listens && behind.find((w) => w.topic !== front.topic && under(w));
    if (eager) this.call(i, eager); else this.take(i);
  }

  /** The wagon rolls up to the front one, which goes first and says so, and each one shows its turn: how many questions away it is. */
  call(i, wagon) {
    this.hush();
    const wagons = this.state.lanes[i];
    const spots = this.places[i].map(({ x, k }, n) => ({ x, k, left: x + EDGE.left * k, right: x + end(wagons[n]) * k }));
    const el = this.sidings.children[i];
    this.calls += 1;
    this.called = i;
    el.classList.add('called');
    el.append(h('b', { class: 'tag', style: { left: `${spots[0].right - 30}px` } }, '¡Yo primero!'), ...spots.map(({ left, right }, n) => h('i', { class: 'turn', style: { left: `${(left + right) / 2}px`, '--n': n } }, String(n + 1))));
    this.hushing = setTimeout(() => this.hush(), CALLED_MS);
    this.deps.sound.roll();
    this.deps.haptics.light();
    const [first, ...next] = wagons.map(({ topic }) => FLAVORS[topic].name);
    announce(`Primero sale ${first}. Después, ${next.join(' y ')}.`);
    if (reducedMotion()) return;
    let edge = spots[0].right;
    for (let n = 1; n <= wagons.indexOf(wagon); n++) {
      const { x, k, left, right } = spots[n];
      const at = (shift) => ({ transform: `translateX(${x - shift}px) scale(${k})` });
      const way = left - edge;
      this.cars.get(wagons[n].id).animate([{ ...at(0), easing: 'cubic-bezier(.5, 0, .9, .7)' }, { ...at(way), offset: 0.36, easing: 'ease-out' }, { ...at(way * 0.86), offset: 0.5, easing: 'ease-in-out' }, at(0)], { duration: 760 });
      edge = right - way;
    }
  }

  /** The siding stops calling. A second tap on it still means yes. */
  hush() {
    clearTimeout(this.hushing);
    this.sidings.querySelector('.called')?.classList.remove('called');
    this.sidings.querySelectorAll('.tag, .turn').forEach((el) => el.remove());
  }

  /** Nothing waits there: the wagons that can leave hop. */
  idle(i) {
    if (this.busy) return;
    this.deps.sound.tick();
    this.deps.haptics.light();
    shrug(this.sidings.children[i]);
    hop(this.fronts());
    announce(`La vía ${i + 1} está vacía.`);
  }

  async take(i) {
    if (this.busy || this.paused) return;
    const [wagon] = this.state.lanes[i];
    if (!wagon) return;
    if (this.arming) { this.useShunt(i); return; }
    this.busy = true;
    this.lane = i;
    this.hush();
    this.hand?.remove();
    const { sound, haptics } = this.deps;
    sound.tap();
    sound.roll();
    haptics.light();
    this.leave(this.cars.get(wagon.id));
    this.scene.bring(wagon);
    await wait(reducedMotion() ? 0 : 230);
    if (!this.gone) this.ask(wagon);
  }

  /** The wagon climbs from its siding to the main track. */
  leave(car) {
    if (!car || reducedMotion()) return;
    const from = car.style.transform;
    const up = car.getBoundingClientRect().bottom - this.canvas.getBoundingClientRect().bottom + 50;
    car.animate([{ transform: from }, { transform: `translateY(-16px) ${from} scale(1.05)`, offset: 0.3 }, { transform: `translate(-30px, ${-up}px) ${from} scale(.5)`, opacity: 0 }],
      { duration: 360, easing: 'cubic-bezier(.5, 0, .8, .7)', fill: 'forwards' });
  }

  async ask(wagon) {
    const { topic, double, question } = wagon;
    const { name } = FLAVORS[topic];
    this.question = question;
    this.card = new QuestionCard({ topic, question, label: double ? `${name} · vale por dos` : name, note: this.noteFor(wagon), tools: this.questionTools() }, (option, ms) => this.choose(option, ms));
    announce(`${name}. ${question.text}`);
    await this.card.rise(this.field);
  }

  noteFor({ id, rival: rider, free, since, wins, need, again, promised, warm, cloudy, turned, tried }) {
    const note = (text, key) => h('p', { class: 'note' }, key ? h('span', { svg: face(key) }) : null, text);
    if (id === 'last') return note(`${tried ? 'La que tocaste no era.' : turned ? 'La de antes, con otra cara.' : 'Esta ya la viste.'} Si aciertas, llegas.`, rider);
    // Whatever it was before, it has just been missed.
    if (again && rider) return note(tried ? 'La que tocaste no era. ¿Cuál será?' : turned ? 'La de antes, con otra cara. ¡Recupérala!' : 'Ya viste la respuesta: recupéralo.', rider);
    if (promised) return note('La pregunta que te prometí');
    if (warm) return note(`La acertaste hace ${plural(since, 'día', 'días')}. ¿Sigue ahí?`);
    if (rider && (free || since)) return note(`${RIVALS[rider].name} ${cloudy ? 'te nubló este vagón' : 'se la llevó'} ${since === 1 ? 'ayer' : `hace ${since} días`}.${wins === need - 1 && since >= 7 ? ' Con esta es tuya.' : ''}`, rider);
    return null;
  }

  async choose(option, elapsedMs) {
    const { api, sound, haptics } = this.deps;
    const { step } = this.state;
    sound.lock();
    haptics.light();
    this.scene.enterTunnel();
    const [feedback] = await Promise.all([this.send(() => api.answer(this.run.runId, { step, lane: this.lane, option, elapsedMs, double: this.double })), wait(TUNNEL_MS)]);
    if (this.gone || !feedback) return;
    this.scene.leaveTunnel(feedback.wasCorrect);
    const before = this.state;
    this.state = feedback.state;
    if (!feedback.resolved) { this.forgive(option); return; }
    this.card.resolve(option, feedback.correctOption);
    if (!feedback.freed && !before.lastStop) sound.coal();
    this.drawCoal(before.lastStop ? before.coal : before.coal - (feedback.freed ? 0 : 1));
    // The best siding answered right never costs a star: if one is lost, there was a shorter way.
    this.drawStars(feedback.wasCorrect ? 'camino largo' : '');
    this.heading = this.state.ahead && this.state.ahead < before.ahead ? ` Ahora vas para ${plural(this.state.ahead, 'estrella', 'estrellas')}.` : '';
    if (feedback.wasCorrect) await this.celebrate(feedback, before); else await this.stumble(feedback, elapsedMs);
    if (this.gone) return;
    this.card.sink();
    if (feedback.result) { this.finish(feedback.result); return; }
    this.draw();
    this.next();
  }

  /** The brake was on: the wrong option disappears and the question stays. */
  forgive(option) {
    this.shout('¡Freno!');
    this.deps.sound.wrong();
    this.card.hide(option);
    this.question.brake = false;
    this.drawTools();
    this.card.unlock();
    announce('No era esa, pero el freno te salvó. Elige otra.');
  }

  async celebrate({ why, gold, freed, recovered, repaired, from, steel, since, result }, before) {
    const { sound, haptics } = this.deps;
    const { state } = this;
    const last = Boolean(before.lastStop);
    this.scene.couple({ steel });
    this.scene.dusk(false);
    this.setCombo(last ? 5 : state.combo);
    if (last) sound.startRide();
    sound.right(last ? 5 : state.combo);
    haptics.success();
    if (from && !last) sound.tumble();
    const words = CHEERS[heat(state.combo)];
    const extra = this.unneeded(before, freed);
    if (steel) this.steel(since);
    else this.shout(last ? '¡Llegamos!' : recovered ? '¡Recuperado!' : repaired ? '¡Arreglado!' : words[(state.step + state.combo) % words.length], extra, recovered || last ? 3 : repaired ? 2 : heat(state.combo), extra ? 2200 : undefined);
    announce(`Correcto. ${extra && `${extra}. `}${why}${this.heading}`);
    this.fill(before);
    const note = from && !last ? h('p', { class: 'note' }, h('span', { svg: face(from, 'beaten') }), `«${gives(from)}»`) : null;
    await Promise.all([this.card.tell(why, note), gold ? this.fuse() : null, result && this.slots ? wait(700) : null]);
  }

  /** A right answer that fills no place of the order says why: otherwise it looks as if it had not counted. */
  unneeded(before, freed) {
    const { order } = this.state;
    const wagon = before.lanes[this.lane]?.[0];
    if (!this.slots || before.lastStop || !wagon || order.some(({ full }, i) => full && !before.order[i].full)) return '';
    const { name } = FLAVORS[wagon.topic];
    const { text, one } = lack(order);
    const reason = wagon.wild ? `Ya solo ${one ? 'falta' : 'faltan'} ${text}` : order.some(({ kind }) => kind === wagon.topic) ? `De ${name} ya no falta` : `El pedido no lleva ${name}`;
    return freed ? `${reason}: no gasta carbón` : reason;
  }

  /** The promise of the game kept: something missed long ago is known for good. */
  steel(since) {
    this.deps.sound.gold();
    this.scene.burst(40);
    announce('Vagón de acero.');
    this.word('¡Vagón de acero!', `Se te fue hace ${plural(since, 'día', 'días')}. Ya es tuyo.`, 2400);
  }

  /** Where the last wagon of the train is on the screen. */
  tail() {
    const { left, top } = this.canvas.getBoundingClientRect();
    return { left: left + Math.max(10, this.scene.tailX()), top: top + this.scene.rail - 46, width: 46, height: 44 };
  }

  /** What has just been won flies to its place in the order. */
  fill(before) {
    if (!this.slots) return;
    const filled = this.state.order.flatMap((slot, i) => (slot.full && !before.order[i].full ? [i] : []));
    filled.forEach(async (i, n) => {
      const { kind } = this.state.order[i];
      if (kind === 'gold') await wait(1100); else await wait(n * 160);
      const art = kind === 'gold' ? svg(goldWagon('musica'), { x: -2, y: -58, w: 60, h: 60 }) : kind === 'any' ? wagonArt(this.state.train.at(-1).topic) : slotArt(kind);
      await fly(this.element, art, this.tail(), this.slots[i], { lift: 20 });
      this.slots[i].classList.add('full');
      this.deps.sound.tap();
      this.thank();
    });
  }

  /** Whoever asked for it jumps for joy. */
  thank() {
    clearTimeout(this.joy);
    this.who.innerHTML = figure(this.customer, 'happy');
    pulse(this.who, 'jump');
    if (this.state.status === 'active') this.joy = setTimeout(() => { this.who.innerHTML = figure(this.customer); }, 1300);
  }

  /** The word goes over the train, never over what the player is reading, and the coal is seen to come out of the wagon. */
  async fuse() {
    await wait(reducedMotion() ? 0 : 640);
    if (this.gone) return;
    const { sound, haptics } = this.deps;
    sound.gold();
    haptics.success();
    await this.scene.melt(this.state.train);
    this.shout('¡Vagón de oro!', this.line ? 'Tres iguales' : 'Tres iguales: +1 de carbón', 3, 2600);
    announce(`¡Vagón de oro! Tres iguales seguidos.${this.line ? '' : ' Te devuelve un carbón.'}`);
    if (this.line) return;
    await fly(this.element, lump(), this.tail(), this.lumps[this.state.coal - 1] ?? this.coal, { ms: 620, lift: 20 });
    this.drawCoal();
    pulse(this.coal, 'bump');
  }

  /** Whoever does not want to be told finds out when they get it right, or on the platform. */
  async stumble({ rival: taker, told, right, why, state, result }, elapsedMs) {
    const { sound, haptics } = this.deps;
    this.scene.lose(taker);
    this.setCombo(0);
    sound.wrong();
    haptics.error();
    const line = takes(taker, elapsedMs);
    const mine = state.lastStop ? null : state.away.at(-1);
    const back = mine && `El vagón vuelve en ${plural(mine.turns, 'pregunta', 'preguntas')}`;
    const note = result && !this.line ? '' : this.line ? 'Mañana te lo trae de vuelta.' : !back ? '' : !told ? `${back}, sin la que tocaste.` : mine.wagon.turned ? `${back}, y la pregunta cambia de cara.` : `${back}. Ya sabes la respuesta.`;
    const [answer, reason] = told ? [right, why] : ['Esa no era', back && !result ? 'Piénsala con calma.' : state.lastStop ? 'Piénsala: te va a hacer falta.' : 'Al llegar ves cuál era.'];
    announce(`No era esa. ${told ? `La respuesta es ${right}.` : ''} ${[reason, note].filter(Boolean).join(' ')}${this.heading}`);
    await wait(reducedMotion() ? 60 : 560);
    if (this.gone) return;
    sound.rival(taker);
    this.card.element.classList.add('told');
    await new Promise((done) => {
      const next = h('button', { class: 'btn sun', onclick: () => { sound.tap(); sheet.remove(); done(); } }, 'Seguir');
      const sheet = h('aside', { class: 'why' },
        h('div', { class: 'taker' }, h('span', { class: 'taker-face', svg: face(taker) }), h('p', { class: 'bubble' }, h('b', {}, RIVALS[taker].name), line)),
        h('div', { class: 'why-body' }, h('p', { class: told ? 'why-right' : 'why-right hushed' }, answer), h('p', {}, reason), note ? h('p', { class: 'why-note' }, note) : null), next, told ? this.offer() : null);
      this.element.append(sheet);
      next.focus({ preventScroll: true });
    });
  }

  /** Not everybody likes to be told. The first misses ask, and later the switch waits in the pause. */
  offer() {
    const { api } = this.deps;
    const { offers = 0 } = api.settings();
    if (offers >= OFFERS) return null;
    api.set({ offers: offers + 1 });
    const el = h('button', { class: 'btn quiet', onclick: () => {
      api.set({ answers: false, offers: OFFERS });
      this.deps.sound.tick();
      el.replaceWith(h('p', { class: 'why-note', role: 'status' }, 'Hecho: la próxima no te la digo. En la pausa lo cambias.'));
    } }, 'La próxima vez no me la digas');
    return el;
  }

  /* ---------- Special moments ---------- */

  /** Out of coal and one piece short: the question just learned is one more chance. */
  async lastStop(wagon) {
    const { sound } = this.deps;
    this.busy = true;
    this.lane = -1;
    sound.stopRide();
    sound.drumroll();
    this.scene.dusk(true);
    const { text } = lack(this.state.order);
    announce(`Última oportunidad. No queda carbón y falta ${text}.`);
    await this.word('¡Última oportunidad!', `Sin carbón, y falta ${text}`, 2300);
    if (this.gone) return;
    this.scene.bring(wagon);
    this.ask(wagon);
  }

  /** Don Soleno asks about what has just happened. */
  async inspect({ ask, options, prize }) {
    this.busy = true;
    this.scene.clearSights();
    const { sound, haptics, api } = this.deps;
    const art = (mood) => svg(soleno(mood), { x: -52, y: -100, w: 118, h: 106 });
    const who = h('div', { class: 'inspector-art', svg: art('ask') });
    const stake = h('p', { class: 'stake' }, prize ? `Si aciertas, ${prize} monedas. Si no, no pierdes nada.` : 'No gasta carbón ni quita estrellas.');
    sound.tick();
    announce(`Don Soleno, el revisor, pregunta: ${ask}`);
    const choice = await new Promise((done) => {
      this.swatches = options.map((name, i) => h('button', { class: 'swatch', onclick: () => done(i) }, swatchArt(name), name));
      this.card = new Card('inspector-card', h('div', { class: 'chip plain' }, 'Pregunta del revisor'),
        [h('div', { class: 'inspector' }, who, h('div', { class: 'bubble' }, h('h1', { class: 'question mid', tabindex: '-1' }, ask))),
          stake, h('div', { class: 'swatches' }, this.swatches)]);
      this.card.rise(this.field);
    });
    this.swatches.forEach((el) => { el.disabled = true; });
    sound.tap();
    const { wasCorrect, correctOption, coins, profile, state } = await api.inspect(this.run.runId, choice);
    if (this.gone) return;
    this.run.profile = profile;
    this.state = state;
    this.swatches[correctOption].classList.add('right');
    const was = `${Number(options[correctOption]) > 1 ? 'Eran' : 'Era'} ${options[correctOption]}`;
    if (wasCorrect) {
      who.innerHTML = art('happy');
      sound.coin();
      haptics.success();
      this.shout('¡Buen ojo!', '', 2);
      if (coins) { stake.style.minHeight = `${stake.offsetHeight}px`; stake.replaceChildren(h('b', {}, `+${coins} monedas`)); }
    } else {
      this.swatches[choice].classList.add('wrong');
      sound.tick();
      this.shout(was);
    }
    announce(wasCorrect ? `Buen ojo.${coins ? ` Ganas ${coins} monedas.` : ''}` : `${was}.`);
    await wait(1500);
    if (this.gone) return;
    this.card.sink();
    this.next();
  }
}
