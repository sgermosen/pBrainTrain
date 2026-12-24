// The platform: what is left of the coal lights the stars, and what the player has learned goes with them.
import { figure, nameOf } from '../art/cast.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { chispa, coin, FLAVORS, icon, star, svg } from '../art/sprites.js';
import { goldWagon, lump } from '../art/yard.js';
import { dayStrip, teaserCard } from './day.js';
import { announce, fly, h, number, pulse, reducedMotion, wait } from './dom.js';
import { EXTRA_SECONDS } from '../engine/world.js';
import { lack } from './order.js';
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

const NUMBER = { 2: 'dos', 3: 'tres' };

/** Who comes back tomorrow with what was missed, and what it takes to keep it. */
function held(facts) {
  const lostOnes = facts.filter((f) => f.missed && f.rival);
  const keepers = [...new Set(lostOnes.map((f) => f.rival))];
  if (!keepers.length) return null;
  const names = keepers.map((k) => RIVALS[k].name).join(keepers.length === 2 ? ' y ' : ', ');
  const needs = [...new Set(lostOnes.map((f) => f.need))];
  const days = needs.length === 1 ? `en ${NUMBER[needs[0]]} días distintos` : 'en días distintos';
  return h('div', { class: 'held' }, h('span', { svg: svg(rival(keepers[0]), RIVAL_BOX) }),
    h('p', {}, `${names} ${keepers.length === 1 ? 'vuelve' : 'vuelven'} mañana con ${plural(lostOnes.length, 'vagón', 'vagones')}. ${keepers.length > 1 ? 'Gánales' : 'Gánale'} ${days} y ${lostOnes.length > 1 ? 'son tuyos' : 'es tuyo'}.`));
}

/** Whoever asked for the order says thanks. */
const thanks = ([key, , line]) => h('div', { class: 'thanks' }, h('span', { class: 'thanks-who', svg: figure(key, 'happy') }), h('p', { class: 'bubble' }, h('b', {}, nameOf(key)), line));

const prizes = ({ coins, gold, profile }) => {
  const items = [coins ? prize(coin(), { x: -13, y: -13, w: 26, h: 26 }, `+${number(coins)}`) : null, gold ? prize(goldWagon('musica'), { x: -2, y: -60, w: 60, h: 62 }, plural(gold, 'vagón de oro', 'vagones de oro')) : null].filter(Boolean);
  return items.length ? h('ul', { class: 'prizes', 'aria-label': `Ganas ${coins} monedas. Tienes ${profile.coins}.` }, items) : null;
};

/** What the ride was worth, and why it was not worth more. */
const WON = {
  yard(result, { level }) {
    const { saved, stars, coal, right, wrong } = result;
    if (saved) return 'Llegaste con lo último. ¡Qué nervios!';
    if (stars === 3) return 'Te sobró carbón: viaje perfecto.';
    const extra = level.spare - coal;
    const fewest = level.coal - level.gift - level.spare;
    if (!wrong) return `Las acertaste todas en ${plural(right, 'pregunta', 'preguntas')}. Por el mejor camino eran ${fewest}.`;
    return `Te ${coal === 1 ? 'sobró' : 'sobraron'} ${coal} de carbón. ${extra <= wrong ? `Con ${plural(extra, 'fallo', 'fallos')} menos eran tres estrellas.` : `Con ${level.spare} son tres estrellas.`}`;
  },
  boss: ({ stars, wrong }) => (stars === 3 ? 'No te engañó ni una vez.' : `Te engañó ${plural(wrong, 'vez', 'veces')} y aun así se quedó sin mentiras.`),
  rocks: ({ wrong }) => (wrong ? `Vía limpia, con ${plural(wrong, 'fallo', 'fallos')}. Sin fallos son tres estrellas.` : 'Vía limpia y sin un solo fallo.'),
  till: (result, { level }) => `Cobraste bien a ${result.right} clientes.${nextStar(result, level)}`,
  pairs: (result, { level }) => `${result.right} aciertos antes de que se apagara la luz.${nextStar(result, level)}`,
};
const nextStar = ({ stars }, { marks }) => (stars < 3 ? ` Con ${marks[stars - 1]} son ${NUMBER[stars + 1]} estrellas.` : '');

/** What waits for whoever has lost twice in a row. */
const GIFTS = {
  yard: (n) => `te guardé ${n} de carbón de más`, till: (n) => `te guardé ${n * EXTRA_SECONDS} segundos de más`, pairs: (n) => `te guardé ${n * EXTRA_SECONDS} segundos de más`,
  rocks: (n) => `la próxima vez te perdono ${plural(n, 'fallo', 'fallos')} más`, boss: (n) => `la próxima vez te ${n === 1 ? 'hace falta un acierto' : 'hacen falta dos aciertos'} menos`,
};

/** Whoever knew everything and still fell short needs a plan, not an answer. */
const plan = (open) => `Las acertaste todas, pero no eran las del pedido. ${open.includes('gold') ? 'El oro sale con tres iguales, uno detrás del otro.' : open.includes('chest') ? 'Los cofres vienen detrás: saca primero lo de delante.' : 'Mira qué viene detrás antes de elegir vía.'}`;

function lost({ level }, result, state) {
  const { type, short, gift, open, wrong } = result;
  const [title, text] = {
    yard: () => { const { text: what, one } = lack(state.order); return [`Te ${one ? 'faltó' : 'faltaron'} ${what}`, `${short === 1 ? 'Estuviste a nada. ' : ''}${wrong ? 'Lo que fallaste te espera al frente, y ya sabes la respuesta.' : plan(open)}`]; },
    boss: () => ['Don Embuste ganó esta vez', 'Las mentiras que ya oíste no las puede repetir.'],
    rocks: () => ['Esas piedras eran duras', 'Aquí no hay prisa: lee cada una antes de tocarla.'],
    till: () => [`Te ${level.goal - result.right === 1 ? 'faltó' : 'faltaron'} ${plural(level.goal - result.right, 'cliente', 'clientes')}`, 'Redondea primero y ajusta después: es más rápido.'],
    pairs: () => [`Te ${level.goal - result.right === 1 ? 'faltó' : 'faltaron'} ${plural(level.goal - result.right, 'acierto', 'aciertos')}`, 'La próxima vez sale con otras parejas.'],
  }[type]();
  return [title, gift ? `${text} Además, ${GIFTS[type](gift)}.` : text];
}

/** What to say and show for each way a run can end. */
function views({ run, state, slips = [] }, result, { onNext, onRetry, onMap, ...deps }) {
  const { kind, won, stars, facts, recovered, record, marks, points, best, versus, dayMet, greatDay, newcomer, teaser, profile } = result;
  const go = (text, onclick) => h('button', { class: 'btn sun big', onclick }, text);
  const quiet = (text, onclick) => h('button', { class: 'btn quiet', onclick }, text);
  const back = go(newcomer ? 'Subir al tren' : 'Volver al mapa', onMap);
  // The first rides of all have enough to say already: on that day, the week and tomorrow's question wait for the third.
  const started = profile.days > 1 || profile.today.rides >= profile.today.great;
  const day = started ? [dayStrip(profile), (profile.days > 1 ? dayMet : greatDay) ? teaserCard(teaser) : null] : null;
  if (kind === 'one') {
    const [it] = facts;
    return { title: it.missed ? 'A ti también te ganó' : '¡Tú sí la sabías!', face: it.missed ? 'oops' : 'joy',
      body: [fact({ ...it, dare: null }, deps, true), h('p', { class: 'arrival-note' }, '¿A quién se la harías tú?'), shareOne(it, deps)], foot: [back] };
  }
  if (kind === 'promise') {
    const [it] = facts;
    return { title: it.missed ? 'Ahora ya la sabes' : '¡La tenías bien pensada!', face: it.missed ? 'think' : 'joy',
      body: [fact(it, deps, true), it.missed ? held(facts) : null], foot: [go('Seguir el viaje', onNext)] };
  }
  if (kind === 'daily' || kind === 'duel') {
    const title = !versus ? (points === best ? '¡Tren completo!' : `${points} de ${best} vagones`) : points > versus.points ? `¡Ganaste ${points} a ${versus.points}!` : points === versus.points ? `¡Empate a ${points}!` : `Te ganó ${versus.points} a ${points}`;
    return { title, face: versus && points < versus.points ? 'oops' : marks.filter(Boolean).length > marks.length / 2 ? 'joy' : 'happy',
      body: [versus ? versusTable(result, versus) : null, shareStrip(result, deps, newcomer ? 'btn soft' : undefined), day, held(facts), learned(facts, 'Lo que te llevas', deps)], foot: [newcomer ? back : h('button', { class: 'btn soft', onclick: onMap }, 'Volver al mapa')] };
  }
  if (kind === 'rematch') {
    const steel = facts.filter((f) => f.steel).length;
    return { title: recovered ? `¡${plural(recovered, 'vagón recuperado', 'vagones recuperados')}!` : 'Hoy ganaron ellos', face: recovered ? 'joy' : 'oops',
      body: [h('p', { class: 'arrival-note' }, steel ? `${steel === 1 ? 'Uno ya es de acero: lo acertaste' : `${steel} ya son de acero: los acertaste`} en días distintos.` : recovered ? 'Vuelven en unos días, a ver si de verdad te los quedaste.' : 'Vuelven mañana. Esta vez con la respuesta fresca.'), prizes(result), day, learned(facts, 'Lo que jugaste', deps)], foot: [back] };
  }
  const beaten = record?.before ? h('p', { class: 'record' }, `¡Récord! Antes, ${record.before}.`) : null;
  if (!won) {
    const [title, text] = lost(run, result, state);
    return { title, face: 'oops', body: [h('p', { class: 'arrival-note' }, text), beaten, dayMet ? day : null, learned(facts.filter((f) => f.missed), 'Para la próxima', deps), slipped(slips)], foot: [go('Otra vez', onRetry), quiet('Volver al mapa', onMap)] };
  }
  return { title: reached(run.level), stars: true,
    body: [h('p', { class: 'arrival-note' }, WON[result.type](result, run)), beaten, thanks(run.level.says), prizes(result), day, held(facts), learned(facts, 'Lo que te llevas', deps), slipped(slips)],
    foot: [go('Seguir el viaje', onNext), stars < 3 ? quiet('Otra vez, por las tres estrellas', onRetry) : null] };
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
  const strip = stage.desk.querySelector('.day-strip');
  if (strip && (result.dayMet || result.greatDay)) { pulse(strip, 'fresh'); sound.gold(); stage.scene.burst(24); }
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
