// The yard: an order, up to three sidings and some coal. Only the front wagon of a siding can be taken, and
// every question burns one lump, right or wrong. The screen draws the state that the server sends and nothing
// else, so a run can be left and taken up again at any point.
import { figure, nameOf } from '../art/cast.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { chispaHead, FLAVORS, icon, soleno, star, svg } from '../art/sprites.js';
import { cargo, cargoBox, goldWagon, lump, slotArt, TOOLS, wagonArt } from '../art/yard.js';
import { chain, coalAtBest, missing } from '../core/yard.js';
import { announce, fly, h, pulse, reducedMotion, wait } from './dom.js';
import { Card, QuestionCard } from './question-card.js';
import { gives, RIVALS, takes } from './rivals.js';
import { Stage } from './stage.js';

const TUNNEL_MS = 460;
const CHEERS = [['¡Bien!', '¡Eso!', '¡Así es!'], ['¡Dulce!', '¡Sabroso!'], ['¡Vas volando!', '¡Qué vapor!'], ['¡Imparable!', '¡Ingenio puro!']];
const COLORS = { Rojo: '#FF4668', Azul: '#2C93FF', Verde: '#35BF5C', Amarillo: '#FFC531' };
const HAND = '<svg viewBox="0 0 48 56" aria-hidden="true"><path d="M17,53 C11,46 6,39 4,33 C3,29 8,27 11,30 L16,35 V9 C16,3 25,3 25,9 V24 C26,20 33,21 33,26 C34,22 41,24 41,29 C42,27 46,29 46,33 C46,42 43,48 40,53 Z" fill="#fff" stroke="#2B1650" stroke-width="3" stroke-linejoin="round"/></svg>';
const LESSONS = {
  1: ['Toca el vagón y responde.', 'Cada respuesta gasta 1 de carbón.', 'El carbón que te sobra se vuelve estrellas.'],
  2: ['Ahora hay dos vías. Tú decides cuál tomas.', 'Si fallas, un rival se lleva el vagón. Pronto te lo trae.'],
  3: ['Tres iguales seguidos hacen un vagón de oro.', 'Y el vagón de oro te devuelve 1 de carbón.'],
  5: ['Mira el pedido y el carbón antes de elegir vía.'],
  7: ['La Diva pide oro: tres iguales seguidos.'],
  8: ['Los vagones dobles valen por dos.'],
  10: ['Los cofres vienen detrás: hay que sacar lo de delante.'],
};
/** How big the first, second and third wagon of a siding are, and where their art starts and ends. */
const SCALE = [1, 0.6, 0.48];
const EDGE = { left: 13, single: 70, double: 126 };

const heat = (combo) => (combo >= 5 ? 3 : combo >= 3 ? 2 : combo === 2 ? 1 : 0);
const face = (key, mood = 'smug') => svg(rival(key, mood), RIVAL_BOX);
const plural = (n, one, many) => `${n} ${n === 1 ? one : many}`;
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
      this.coal = h('div', { class: 'coal', role: 'img' }, this.heap, this.count);
      this.lumps = [];
      this.hud.append(this.coal);
      this.slots = state.order.map(({ kind }) => h('li', { class: 'slot', svg: slotArt(kind) }));
      [this.customer] = this.run.level.says;
      this.who = h('span', { class: 'order-who', svg: figure(this.customer) });
      this.order = h('div', { class: 'order' }, h('ul', { class: 'slots', 'aria-label': `Pedido de ${nameOf(this.customer)}` }, this.slots), this.who);
    }
    this.sidings = h('div', { class: `sidings${state.lanes.length === 1 ? ' one' : ''}` }, state.lanes.map((_, i) => h('button', { class: 'siding', onclick: () => this.take(i) }, h('span', { class: 'plate' }))));
    this.tip = h('p', { class: 'tip' });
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
    await wait(reducedMotion() ? 60 : 560);
    this.next();
  }

  resized() { this.draw(); }

  /* ---------- Drawing the state ---------- */

  draw() {
    this.drawCoal();
    this.drawOrder();
    this.state.lanes.forEach((wagons, i) => this.drawSiding(i, wagons));
    this.drawFoot();
  }

  drawCoal(coal = this.state.coal) {
    if (this.line) { this.drawSteps(); return; }
    const marked = Math.min(2, this.state.spare);
    while (this.lumps.length < Math.max(coal, this.run.level.coal)) {
      const i = this.lumps.length;
      const el = h('span', { class: 'lump' }, h('span', { svg: lump() }), i < marked ? h('i', { svg: svg(star(), { x: -16, y: -16, w: 32, h: 32 }) }) : null);
      this.lumps.push(el);
      this.heap.append(el);
    }
    this.lumps.forEach((el, i) => el.classList.toggle('on', i < coal));
    this.count.textContent = String(coal);
    this.coal.classList.toggle('low', coal <= 2);
    this.coal.setAttribute('aria-label', `Carbón: ${coal}. Con ${this.state.spare} o más al llegar ganas tres estrellas.`);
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
    el.disabled = !front;
    const { clientWidth: width, clientHeight: height } = el;
    const unit = Math.min(this.state.lanes.length === 1 ? 2.3 : 1.62, Math.max(1, height / 84));
    const size = (w, at) => unit * SCALE[at] * (w.double ? 0.74 : 1);
    const end = (w) => (w.double ? EDGE.double : EDGE.single);
    const places = [];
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
    const [reason, kind] = this.reason(wagons);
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

  /** What is true about the front wagon. The first stations also say why it is a good choice; later, that is the game. */
  reason([front, ...behind]) {
    if (front.promised) return ['la pregunta que te prometí', 'hot'];
    if (front.warm) return ['para calentar: no gasta carbón', 'hot'];
    if (front.free) return [`${RIVALS[front.rival].name} te lo trae: no gasta carbón`, 'hot'];
    if (front.again) return ['ya viste la respuesta', 'hot'];
    const advice = this.run.level.hints && this.advice(front, behind);
    if (advice) return advice;
    if (front.chest) return ['lleva un cofre', 'gold'];
    return [front.double ? 'vale por dos' : ''];
  }

  advice(front, behind) {
    const { order, train } = this.state;
    const wants = (kind) => order.some((s) => s.kind === kind && !s.full);
    const links = train.at(-1)?.topic === front.topic ? chain(train) : 0;
    if (links === 2 || (links === 1 && front.double)) return ['¡este te da el vagón de oro!', 'gold'];
    if (wants('chest') && behind.some((w) => w.chest)) return ['detrás viene un cofre'];
    if (links === 1 && (wants('gold') || wants(front.topic) || this.run.level.number === 1)) return ['con este van dos iguales'];
    return wants(front.topic) ? ['está en el pedido'] : null;
  }

  drawFoot() {
    const { state } = this;
    const lesson = LESSONS[this.run.level.number]?.[state.step];
    const left = missing(state);
    const tight = !this.line && state.coal <= left && coalAtBest(state) === 0;
    this.tip.textContent = this.line ? '' : this.arming ? 'Toca una vía: su primer vagón se va al final.' : lesson
      ?? (tight ? 'Carbón justo. ¡Ni un fallo más!'
        : state.coal < left ? `Te faltan ${left} y te queda carbón para ${state.coal}.${this.run.level.hints ? ' ¡Busca el vagón de oro!' : ''}`
          : `Te ${left === 1 ? 'falta 1 vagón' : `faltan ${left} vagones`} y te queda carbón para ${state.coal}.`);
    if (this.shuntTool) this.drawTool(this.shuntTool, 'shunt');
  }

  /* ---------- Tools ---------- */

  tool(key, onclick) {
    const { name, hint, art } = TOOLS[key];
    const el = h('button', { class: `tool tool-${key}`, onclick }, h('span', { class: 'art', svg: art }), h('span', { class: 'words' }, h('b', {}, name), h('small', {}, hint)), h('i', { class: 'count' }));
    this.drawTool(el, key);
    return el;
  }

  /** Two in one station at most, and none is sold here: help is not a shop. */
  drawTool(el, key) {
    const many = this.run.profile.tools[key];
    el.querySelector('.count').textContent = String(many);
    el.disabled = !many || !this.state.toolsLeft || (key !== 'shunt' && this.state.helped);
    el.setAttribute('aria-label', `${TOOLS[key].name}: ${TOOLS[key].hint}. Te quedan ${many}`);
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
    if (this.state.brake) this.brake.classList.add('armed');
    return h('div', { class: 'tools' }, this.whistle, this.brake);
  }

  closeTools() {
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
    const el = h('button', { class: 'tool tool-double', disabled: last, onclick: () => { this.double = !this.double; this.deps.sound.couple(); this.deps.haptics.light(); draw(); } }, h('span', { class: 'art twins' }, h('i', { svg: art }), h('i', { svg: art })), h('span', { class: 'words' }, name, hint));
    const draw = () => {
      [name.textContent, hint.textContent] = words(this.double);
      el.setAttribute('aria-pressed', String(this.double));
    };
    draw();
    return h('div', { class: 'tools' }, el);
  }

  async useWhistle() {
    if (!this.card.open || this.state.helped) return;
    this.state.helped = true;
    this.deps.sound.whistle(false);
    const reply = await this.spend((api) => api.whistle(this.run.runId, this.state.step, this.lane));
    if (!reply) { this.state.helped = false; return; }
    reply.hidden.forEach((i) => this.card.hide(i));
    this.closeTools();
  }

  async useBrake() {
    if (!this.card.open || this.state.helped) return;
    this.state.helped = true;
    this.deps.sound.tick();
    if (!await this.spend((api) => api.brake(this.run.runId, this.state.step, this.lane))) { this.state.helped = false; return; }
    this.closeTools();
    this.brake.classList.add('armed');
    this.brake.querySelector('small').textContent = 'Listo: puedes fallar una vez';
  }

  armShunt(on = !this.arming) {
    if (this.busy) return;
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
    this.run.shows?.filter((s) => s.step === state.step && !s.shown).forEach((s) => { s.shown = true; setTimeout(() => this.scene.pass(s.sight, 8), 500); });
    if (state.lastStop) { this.lastStop(state.lastStop); return; }
    this.busy = false;
    if (this.line) this.take(0);
  }

  async take(i) {
    if (this.busy || this.paused) return;
    const [wagon] = this.state.lanes[i];
    if (!wagon) return;
    if (this.arming) { this.useShunt(i); return; }
    this.busy = true;
    this.lane = i;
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
    this.card = new QuestionCard({ topic, question, label: double ? `${name} · vale por dos` : name, note: this.noteFor(wagon), tools: this.questionTools() }, (option, ms) => this.choose(option, ms));
    announce(`${name}. ${question.text}`);
    await this.card.rise(this.field);
  }

  noteFor({ id, rival: rider, free, since, wins, need, again, promised, warm, cloudy }) {
    const note = (text, key) => h('p', { class: 'note' }, key ? h('span', { svg: face(key) }) : null, text);
    if (id === 'last') return note('Esta ya la viste. Si la aciertas, llegas.', rider);
    if (promised) return note('La pregunta de ayer');
    if (warm) return note(`La acertaste hace ${plural(since, 'día', 'días')}. ¿Sigue ahí?`);
    if (free || (rider && since)) return note(`${RIVALS[rider].name} ${cloudy ? 'te nubló este vagón' : 'se la llevó'} ${since === 1 ? 'ayer' : `hace ${since} días`}.${wins === need - 1 && since >= 7 ? ' Con esta es tuya.' : ''}`, rider);
    if (again && rider) return note('Ya viste la respuesta: quítasela.', rider);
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
    this.brake.classList.remove('armed');
    this.card.unlock();
    announce('No era esa, pero el freno te salvó. Elige otra.');
  }

  async celebrate({ why, gold, recovered, repaired, from, steel, result }, before) {
    const { sound, haptics } = this.deps;
    const { state } = this;
    const last = Boolean(before.lastStop);
    this.scene.couple();
    this.scene.dusk(false);
    this.setCombo(last ? 5 : state.combo);
    if (last) sound.startRide();
    sound.right(last ? 5 : state.combo);
    haptics.success();
    if (from && !last) sound.tumble();
    const words = CHEERS[heat(state.combo)];
    this.shout(last ? '¡Llegamos!' : steel ? '¡Ya es tuyo!' : recovered ? '¡Recuperado!' : repaired ? '¡Arreglado!' : words[(state.step + state.combo) % words.length], '', steel || recovered || last ? 3 : repaired ? 2 : heat(state.combo));
    announce(`Correcto. ${why}`);
    this.fill(before);
    const note = from && !last ? h('p', { class: 'note' }, h('span', { svg: face(from, 'beaten') }), steel ? `«${gives(from)}» Ese vagón ya es de acero.` : `«${gives(from)}»`) : null;
    await Promise.all([this.card.tell(why, note), gold ? this.fuse() : null, result && this.slots ? wait(700) : null]);
  }

  /** What has just been won flies to its place in the order. */
  fill(before) {
    if (!this.slots) return;
    const filled = this.state.order.flatMap((slot, i) => (slot.full && !before.order[i].full ? [i] : []));
    const { left, top } = this.canvas.getBoundingClientRect();
    filled.forEach(async (i, n) => {
      const { kind } = this.state.order[i];
      if (kind === 'gold') await wait(1100); else await wait(n * 160);
      const tail = { left: left + Math.max(10, this.scene.tailX()), top: top + this.scene.rail - 46, width: 46, height: 44 };
      const art = kind === 'gold' ? svg(goldWagon('musica'), { x: -2, y: -58, w: 60, h: 60 }) : kind === 'any' ? wagonArt(this.state.train.at(-1).topic) : slotArt(kind);
      await fly(this.element, art, tail, this.slots[i], { lift: 20 });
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

  async fuse() {
    await wait(reducedMotion() ? 0 : 640);
    if (this.gone) return;
    const { sound, haptics } = this.deps;
    sound.gold();
    haptics.success();
    await this.scene.melt(this.state.train);
    if (this.line) { announce('¡Vagón de oro!'); await this.word('¡Vagón de oro!', '', 1200); return; }
    this.drawCoal();
    pulse(this.coal, 'bump');
    announce('¡Vagón de oro! Te devuelve un carbón.');
    await this.word('¡Vagón de oro!', '+1 de carbón', 1300);
  }

  async stumble({ rival: taker, right, why, state, result }, elapsedMs) {
    const { sound, haptics } = this.deps;
    this.scene.lose(taker);
    this.setCombo(0);
    sound.wrong();
    haptics.error();
    const line = takes(taker, elapsedMs);
    const mine = state.away.at(-1);
    const note = result && !this.line ? '' : this.line ? 'Mañana te lo trae de vuelta.' : mine ? `Vuelve a su vía en ${plural(mine.turns, 'pregunta', 'preguntas')}. Ya sabes la respuesta.` : '';
    announce(`No era esa. La respuesta es ${right}. ${why} ${note}`);
    await wait(reducedMotion() ? 60 : 560);
    if (this.gone) return;
    sound.rival(taker);
    this.card.element.classList.add('told');
    await new Promise((done) => {
      const next = h('button', { class: 'btn sun', onclick: () => { sound.tap(); sheet.remove(); done(); } }, 'Seguir');
      const sheet = h('aside', { class: 'why' },
        h('div', { class: 'taker' }, h('span', { class: 'taker-face', svg: face(taker) }), h('p', { class: 'bubble' }, h('b', {}, RIVALS[taker].name), line)),
        h('div', { class: 'why-body' }, h('p', { class: 'why-right' }, right), h('p', {}, why), note ? h('p', { class: 'why-note' }, note) : null), next);
      this.element.append(sheet);
      next.focus({ preventScroll: true });
    });
  }

  /* ---------- Special moments ---------- */

  /** Out of coal and one piece short: the question just learned is the last chance. */
  async lastStop(wagon) {
    const { sound } = this.deps;
    this.busy = true;
    this.lane = -1;
    sound.stopRide();
    sound.drumroll();
    this.scene.dusk(true);
    announce('Última parada. Te falta un vagón y no queda carbón.');
    await this.word('¡Última parada!', 'Sin carbón y te falta 1 vagón', 1900);
    if (this.gone) return;
    this.scene.bring(wagon);
    this.ask(wagon);
  }

  /** Don Soleno asks about what has just happened. */
  async inspect({ ask, options }) {
    this.busy = true;
    this.scene.clearSights();
    const { sound, haptics, api } = this.deps;
    const art = (mood) => svg(soleno(mood), { x: -52, y: -100, w: 118, h: 106 });
    const who = h('div', { class: 'inspector-art', svg: art('ask') });
    sound.tick();
    announce(`Don Soleno, el revisor, pregunta: ${ask}`);
    const choice = await new Promise((done) => {
      this.swatches = options.map((name, i) => h('button', { class: 'swatch', onclick: () => done(i) }, swatchArt(name), name));
      this.card = new Card('inspector-card', h('div', { class: 'chip plain' }, 'Pregunta del revisor'),
        [h('div', { class: 'inspector' }, who, h('div', { class: 'bubble' }, h('h1', { class: 'question mid', tabindex: '-1' }, ask))), h('div', { class: 'swatches' }, this.swatches)]);
      this.card.rise(this.field);
    });
    this.swatches.forEach((el) => { el.disabled = true; });
    sound.tap();
    const { wasCorrect, correctOption, coins, profile, state } = await api.inspect(this.run.runId, choice);
    if (this.gone) return;
    this.run.profile = profile;
    this.state = state;
    this.swatches[correctOption].classList.add('right');
    if (wasCorrect) {
      who.innerHTML = art('happy');
      sound.coin();
      haptics.success();
      this.shout('¡Buen ojo!', `+${coins} monedas`, 2);
    } else {
      this.swatches[choice].classList.add('wrong');
      sound.tick();
      this.shout('Se te pasó');
    }
    announce(wasCorrect ? `Buen ojo. Ganas ${coins} monedas.` : `Se te pasó. Era ${options[correctOption]}.`);
    await wait(1500);
    if (this.gone) return;
    this.card.sink();
    this.next();
  }
}
