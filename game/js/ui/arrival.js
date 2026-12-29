// The platform: what is left of the coal lights the stars, and what the player has learned goes with them.
import { figure, nameOf } from '../art/cast.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { chispa, coin, FLAVORS, icon, star, svg } from '../art/sprites.js';
import { goldWagon, lump } from '../art/yard.js';
import { doubleUp, rescueCard } from './booth-sheets.js';
import { dayStrip, teaserCard } from './day.js';
import { announce, fly, h, number, plural, pulse, reducedMotion, wait } from './dom.js';
import { shareOne, shareStrip, versusTable } from './share.js';
import { heldText, lineTitle, lostText, reached, rematchText, wonText } from './verdict.js';

const lit = () => svg(star(), { x: -17, y: -17, w: 34, h: 34 });
const unlit = () => svg(star('#E9DDF7', '#CDBBE8'), { x: -17, y: -17, w: 34, h: 34 });
const chispaFace = (mood) => h('div', { class: 'arrival-face', svg: svg(chispa(mood), { x: -44, y: -86, w: 88, h: 92 }) });
const prize = (art, box, text) => h('li', {}, h('span', { svg: svg(art, box) }), text);
const cta = (...buttons) => h('footer', { class: 'cta' }, buttons);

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

/** Who comes back tomorrow with what was missed. */
function held(facts) {
  const { keeper, text } = heldText(facts) ?? {};
  return text ? h('div', { class: 'held' }, h('span', { svg: svg(rival(keeper), RIVAL_BOX) }), h('p', {}, text)) : null;
}

/** Whoever asked for the order says thanks. */
const thanks = ([key, , line]) => h('div', { class: 'thanks' }, h('span', { class: 'thanks-who', svg: figure(key, 'happy') }), h('p', { class: 'bubble' }, h('b', {}, nameOf(key)), line));

const prizes = ({ coins, gold, profile }) => {
  const items = [coins ? prize(coin(), { x: -13, y: -13, w: 26, h: 26 }, `+${number(coins)}`) : null, gold ? prize(goldWagon('musica'), { x: -2, y: -60, w: 60, h: 62 }, plural(gold, 'vagón de oro', 'vagones de oro')) : null].filter(Boolean);
  const label = [coins ? `Ganas ${coins} monedas. Tienes ${profile.coins}.` : null, gold ? plural(gold, 'vagón de oro', 'vagones de oro') : null].filter(Boolean).join(' ');
  return items.length ? h('ul', { class: 'prizes', 'aria-label': label }, items) : null;
};

/** What to say and show for each way a run can end. */
function views({ run, state, slips = [] }, result, { onNext, onRetry, onMap, ...deps }) {
  const { kind, won, stars, facts, recovered, record, marks, points, versus, dayMet, greatDay, newcomer, teaser, profile } = result;
  const go = (text, onclick) => h('button', { class: 'btn sun big', onclick }, text);
  const quiet = (text, onclick) => h('button', { class: 'btn quiet', onclick }, text);
  const back = go(newcomer ? 'Subir al tren' : 'Volver al mapa', onMap);
  // The first rides of all have enough to say already: on that day, the week and tomorrow's question wait for the third.
  const started = profile.days > 1 || profile.today.rides >= profile.today.great;
  const day = started ? [dayStrip(profile), (profile.days > 1 ? dayMet : greatDay) ? teaserCard(teaser) : null] : null;
  if (kind === 'one') {
    const [it] = facts;
    return { title: it.missed ? 'Esta vez te ganó' : '¡Te la sabías!', face: it.missed ? 'oops' : 'joy',
      body: [fact({ ...it, dare: null }, deps, true), h('p', { class: 'arrival-note' }, '¿A quién se la harías tú?'), shareOne(it, deps)], foot: [back] };
  }
  if (kind === 'promise') {
    const [it] = facts;
    return { title: it.missed ? 'Ahora ya la sabes' : '¡La tenías bien pensada!', face: it.missed ? 'think' : 'joy',
      body: [fact(it, deps, true), it.missed ? held(facts) : null], foot: [go('Seguir el viaje', onNext)] };
  }
  if (kind === 'daily' || kind === 'duel') {
    return { title: lineTitle(result), face: versus && points < versus.points ? 'oops' : marks.filter(Boolean).length > marks.length / 2 ? 'joy' : 'happy',
      body: [versus ? versusTable(result, versus) : null, shareStrip(result, deps, newcomer ? 'btn soft' : undefined), day, held(facts), learned(facts, 'Lo que te llevas', deps)], foot: [newcomer ? back : h('button', { class: 'btn soft', onclick: onMap }, 'Volver al mapa')] };
  }
  if (kind === 'rematch') {
    const [title, text] = rematchText(result);
    return { title, face: recovered ? 'joy' : 'oops', body: [h('p', { class: 'arrival-note' }, text), prizes(result), doubleUp(result, deps), day, learned(facts, 'Lo que jugaste', deps)], foot: [back] };
  }
  const beaten = record?.before ? h('p', { class: 'record' }, `¡Récord! Antes, ${record.before}.`) : null;
  if (kind === 'game') {
    const [title, text] = won ? [reached(run.level), wonText(result, run.level)] : lostText(result, run.level, state);
    const again = stars < 3 ? 'Otra vez, por las tres estrellas' : 'Otra vez';
    return { title, stars: won, face: 'oops', body: [h('p', { class: 'arrival-note' }, text), beaten, won ? thanks(run.level.says) : null, prizes(result), dayMet ? day : null, held(facts), learned(facts.filter((f) => f.missed), 'Para la próxima', deps), slipped(slips)],
      foot: [won && result.next ? go('Siguiente nivel', onNext) : go('Otra vez', onRetry), won && result.next ? quiet(again, onRetry) : null, quiet('Más juegos', onMap)] };
  }
  if (!won) {
    const [title, text] = lostText(result, run.level, state);
    return { title, face: 'oops', body: [rescueCard(result, deps), h('p', { class: 'arrival-note' }, text), beaten, dayMet ? day : null, learned(facts.filter((f) => f.missed), 'Para la próxima', deps), slipped(slips)], foot: [go('Otra vez', onRetry), quiet('Volver al mapa', onMap)] };
  }
  return { title: reached(run.level), stars: true,
    body: [h('p', { class: 'arrival-note' }, wonText(result, run.level)), beaten, thanks(run.level.says), prizes(result), doubleUp(result, deps), day, held(facts), learned(facts, 'Lo que te llevas', deps), slipped(slips)],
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
