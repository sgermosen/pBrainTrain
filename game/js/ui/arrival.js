// The platform: what is left of the coal lights the stars, and what the player has learned goes with them.
import { figure, nameOf } from '../art/cast.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { chispa, coin, FLAVORS, icon, star, svg } from '../art/sprites.js';
import { goldWagon, lump } from '../art/yard.js';
import { dayStrip } from './day.js';
import { announce, fly, h, number, pulse, reducedMotion, wait } from './dom.js';
import { EXTRA_SECONDS } from '../engine/world.js';
import { RIVALS } from './rivals.js';
import { shareOne, shareStrip, versusTable } from './share.js';

const plural = (n, one, many) => `${n} ${n === 1 ? one : many}`;
const lit = () => svg(star(), { x: -17, y: -17, w: 34, h: 34 });
const unlit = () => svg(star('#E9DDF7', '#CDBBE8'), { x: -17, y: -17, w: 34, h: 34 });
const chispaFace = (mood) => h('div', { class: 'arrival-face', svg: svg(chispa(mood), { x: -44, y: -86, w: 88, h: 92 }) });
const prize = (art, box, text) => h('li', {}, h('span', { svg: svg(art, box) }), text);
const cta = (...buttons) => h('footer', { class: 'cta' }, buttons);
const reached = ({ title, type, free }) => (free ? '¡Pedido entregado!' : type === 'boss' ? '¡Le ganaste a Don Embuste!' : `¡Llegaste a ${title}!`);

/** One fact on a line: the answer first, the reason one tap away. What beat the player can beat somebody else too. */
function fact(it, deps, open = false) {
  const { topic, text, right, why, missed, recovered, steel, rival: holder, dare } = it;
  const { base, dark, icon: emblem } = FLAVORS[topic];
  return h('details', { class: 'fact-line', open, style: { '--c': base, '--cd': dark } },
    h('summary', {}, h('span', { class: 'fact-icon', svg: svg(icon(emblem, '#fff', 3), { x: -13, y: -13, w: 26, h: 26 }) }), h('span', { class: 'fact-words' }, h('b', {}, right), text ? h('small', {}, text) : null),
      recovered ? h('i', { class: 'fact-back' }, steel ? 'de acero' : 'recuperado') : missed && holder ? h('span', { class: 'fact-holder', svg: svg(rival(holder), RIVAL_BOX) }) : null),
    h('p', {}, why), missed && dare ? shareOne(it, deps) : null);
}

const learned = (facts, title, deps) => (facts.length ? h('section', { class: 'learned' }, h('h2', {}, title), facts.map((f) => fact(f, deps))) : null);

/** What went wrong at a station without wagons, next to what was right. */
const slipped = (slips) => (slips.length ? h('section', { class: 'learned' }, h('h2', {}, slips.length === 1 ? 'La que se te fue' : 'Las que se te fueron'),
  slips.slice(-4).reverse().map(({ right, text }) => h('div', { class: 'slip' }, h('b', {}, right), h('small', {}, text)))) : null);

/** Who comes back tomorrow with what was missed, and what it takes to keep it. */
function held(facts) {
  const lostOnes = facts.filter((f) => f.missed && f.rival);
  const keepers = [...new Set(lostOnes.map((f) => f.rival))];
  if (!keepers.length) return null;
  const names = keepers.map((k) => RIVALS[k].name).join(keepers.length === 2 ? ' y ' : ', ');
  return h('div', { class: 'held' }, h('span', { svg: svg(rival(keepers[0]), RIVAL_BOX) }),
    h('p', {}, `${names} ${keepers.length === 1 ? 'vuelve' : 'vuelven'} mañana con ${plural(lostOnes.length, 'vagón', 'vagones')}. ${keepers.length > 1 ? 'Gánales' : 'Gánale'} dos días distintos y ${lostOnes.length > 1 ? 'son tuyos' : 'es tuyo'}.`));
}

/** Whoever asked for the order says thanks. */
const thanks = ([key, , line]) => h('div', { class: 'thanks' }, h('span', { class: 'thanks-who', svg: figure(key, 'happy') }), h('p', { class: 'bubble' }, h('b', {}, nameOf(key)), line));

const prizes = ({ coins, gold, profile }) => {
  const items = [coins ? prize(coin(), { x: -13, y: -13, w: 26, h: 26 }, `+${number(coins)}`) : null, gold ? prize(goldWagon('musica'), { x: -2, y: -60, w: 60, h: 62 }, plural(gold, 'vagón de oro', 'vagones de oro')) : null].filter(Boolean);
  return items.length ? h('ul', { class: 'prizes', 'aria-label': `Ganas ${coins} monedas. Tienes ${profile.coins}.` }, items) : null;
};

const WON = {
  yard: ({ saved, stars }) => (saved ? 'Llegaste con lo último. ¡Qué nervios!' : stars === 3 ? 'Te sobró carbón: viaje perfecto.' : ''),
  boss: ({ stars }) => (stars === 3 ? 'No te engañó ni una vez.' : 'Se quedó sin mentiras.'),
  rocks: ({ wrong }) => (wrong ? 'Vía limpia.' : 'Vía limpia y ni un pico roto.'),
  till: ({ right }) => `Cobraste bien a ${right} clientes.`,
  pairs: ({ right }) => `${right} aciertos antes de que se apagara la luz.`,
};

/** What waits for whoever has lost twice in a row. */
const GIFTS = {
  yard: (n) => `te guardé ${n} de carbón de más`, till: (n) => `te guardé ${n * EXTRA_SECONDS} segundos de más`, pairs: (n) => `te guardé ${n * EXTRA_SECONDS} segundos de más`,
  rocks: (n) => `te guardé ${plural(n, 'pico', 'picos')} de más`, boss: (n) => `la próxima vez te hace falta ${n === 1 ? 'un acierto' : 'dos aciertos'} menos`,
};

/** Whoever knew everything and still fell short needs a plan, not an answer. */
const plan = (open) => `Las acertaste todas. ${open.includes('gold') ? 'Te faltó el oro: tres iguales, uno detrás del otro.' : open.includes('chest') ? 'Te faltó sacar los cofres: mira quién viene detrás.' : 'Elige la vía por lo que falta en el pedido.'}`;

function lost({ level }, result) {
  const { type, short, gift, open, wrong } = result;
  const [title, text] = {
    yard: () => [`Te ${short === 1 ? 'faltó' : 'faltaron'} ${plural(short, 'vagón', 'vagones')}`, `${short === 1 ? 'Estuviste a nada. ' : ''}${wrong ? 'Lo que fallaste te espera al frente, y ya sabes la respuesta.' : plan(open)}`],
    boss: () => ['Don Embuste ganó esta vez', 'Las mentiras que ya oíste no las puede repetir.'],
    rocks: () => ['Se rompieron los picos', 'Aquí no hay prisa: lee cada piedra antes de tocarla.'],
    till: () => [`Te ${level.goal - result.right === 1 ? 'faltó' : 'faltaron'} ${plural(level.goal - result.right, 'cliente', 'clientes')}`, 'Redondea primero y ajusta después: es más rápido.'],
    pairs: () => [`Te ${level.goal - result.right === 1 ? 'faltó' : 'faltaron'} ${plural(level.goal - result.right, 'acierto', 'aciertos')}`, 'La próxima vez sale con otras parejas.'],
  }[type]();
  return [title, gift ? `${text} Además, ${GIFTS[type](gift)}.` : text];
}

/** What to say and show for each way a run can end. */
function views({ run, slips = [] }, result, { onNext, onRetry, onMap, ...deps }) {
  const { kind, won, facts, recovered, marks, points, best, versus } = result;
  const go = (text, onclick) => h('button', { class: 'btn sun big', onclick }, text);
  const quiet = h('button', { class: 'btn quiet', onclick: onMap }, 'Volver al mapa');
  if (kind === 'one') {
    const [it] = facts;
    return { title: it.missed ? 'A ti también te ganó' : '¡Tú sí la sabías!', face: it.missed ? 'oops' : 'joy',
      body: [h('p', { class: 'arrival-note' }, it.missed ? 'Ya son dos. Pásala y que caiga el siguiente.' : 'Pásala, a ver quién más.'), fact({ ...it, dare: null }, deps, true), shareOne(it, deps, 'btn sun big')], foot: [h('button', { class: 'btn soft', onclick: onMap }, 'Subir al tren')] };
  }
  if (kind === 'daily' || kind === 'duel') {
    const title = !versus ? (points === best ? '¡Tren completo!' : `${points} de ${best} vagones`) : points > versus.points ? `¡Ganaste ${points} a ${versus.points}!` : points === versus.points ? `¡Empate a ${points}!` : `Te ganó ${versus.points} a ${points}`;
    return { title, face: versus && points < versus.points ? 'oops' : marks.filter(Boolean).length > marks.length / 2 ? 'joy' : 'happy',
      body: [versus ? versusTable(result, versus) : null, shareStrip(result, deps), dayStrip(result.profile), held(facts), learned(facts, 'Lo que te llevas', deps)], foot: [h('button', { class: 'btn soft', onclick: onMap }, 'Volver al mapa')] };
  }
  if (kind === 'rematch') {
    const steel = facts.filter((f) => f.steel).length;
    return { title: recovered ? `¡${plural(recovered, 'vagón recuperado', 'vagones recuperados')}!` : 'Hoy ganaron ellos', face: recovered ? 'joy' : 'oops',
      body: [h('p', { class: 'arrival-note' }, steel ? `${steel === 1 ? 'Uno ya es' : `${steel} ya son`} de acero: lo acertaste en días distintos.` : recovered ? 'Vuelven en unos días, a ver si de verdad te los quedaste.' : 'Vuelven mañana. Esta vez con la respuesta fresca.'), prizes(result), dayStrip(result.profile), learned(facts, 'Lo que jugaste', deps)], foot: [go('Volver al mapa', onMap)] };
  }
  if (!won) {
    const [title, text] = lost(run, result);
    return { title, face: 'oops', body: [h('p', { class: 'arrival-note' }, text), learned(facts.filter((f) => f.missed), 'Para la próxima', deps), slipped(slips)], foot: [go('Otra vez', onRetry), quiet] };
  }
  const note = WON[result.type](result);
  return { title: reached(run.level), stars: true,
    body: [note ? h('p', { class: 'arrival-note' }, note) : null, thanks(run.level.says), prizes(result), dayStrip(result.profile), held(facts), learned(facts, 'Lo que te llevas', deps), slipped(slips)], foot: [go('Seguir el viaje', onNext)] };
}

/** Fills the platform of a finished run. */
export async function showArrival(stage, result, deps) {
  const { sound, haptics } = deps;
  const { title, face, stars, body, foot } = views(stage, result, deps);
  const slots = stars ? [0, 1, 2].map((i) => h('span', { class: `big-star ${i === 1 ? 'mid' : ''}`, svg: unlit() })) : [];
  const heading = h('h1', { tabindex: '-1' }, title);
  stage.desk.append(...(stars ? [h('div', { class: 'big-stars', role: 'img', 'aria-label': `${result.stars} de 3 estrellas` }, slots)] : [chispaFace(face)]),
    h('div', { class: 'desk-roll' }, heading, body), cta(foot));
  heading.focus({ preventScroll: true });
  announce(`${title} ${stars ? `${plural(result.stars, 'estrella', 'estrellas')} de 3.` : ''}`);
  if (!result.won || !stars) stage.hud.classList.add('gone');
  if (!result.won) return;
  sound.win();
  await wait(reducedMotion() ? 0 : 420);
  await lightStars(stage, result, slots, deps);
  if (!stars) { haptics.success(); stage.scene.burst(30); }
  if (result.coins) sound.coin();
  if (result.dayMet) { pulse(stage.desk.querySelector('.day-strip'), 'met'); sound.gold(); stage.scene.burst(24); }
}

/** The first stars are for arriving; each marked lump that is left lights one more, and the rest is fireworks. */
async function lightStars(stage, { stars, saved }, slots, { sound, haptics }) {
  const left = stage.lumps?.filter((el) => el.classList.contains('on')) ?? [];
  const forArriving = stage.lumps ? (saved ? 1 : 3 - Math.min(2, stage.state.spare)) : stars;
  const burn = async (target) => {
    const el = left.pop();
    if (!el) return;
    el.classList.remove('on');
    stage.count.textContent = String(left.length);
    sound.coal();
    if (target) await fly(stage.element, lump(), el, target, { ms: 380, lift: 30 });
  };
  for (let i = 0; i < (slots.length ? stars : 0); i++) {
    if (i >= forArriving) await burn(slots[i]);
    slots[i].innerHTML = lit();
    slots[i].classList.add('on');
    sound.star(i);
    haptics.success();
    stage.scene.burst(14);
    await wait(reducedMotion() ? 0 : 260);
  }
  while (left.length) { await burn(null); stage.scene.burst(12); await wait(reducedMotion() ? 0 : 160); }
  stage.hud.classList.add('gone');
}
