// «Vagón de juegos»: every kind of challenge from the first day on, with nothing at stake, and the worlds of the cards.
import { PAIR } from '../art/cards.js';
import { figure } from '../art/cast.js';
import { star, svg } from '../art/sprites.js';
import { h, plural, refuse } from './dom.js';
import { dialog, quiet, ticketShape } from './sheets.js';

const lamp = (isLit) => svg(isLit ? star() : star('#E4D9F2', '#C4B2DD'), { x: -16, y: -16, w: 32, h: 32 });
const record = (n) => (n ? `Récord: ${n}` : null);
const row = (art, kind, name, what, extra, onclick, isMain = false) => h('button', { class: `game-row${isMain ? ' main' : ''}`, 'data-focus': isMain, onclick },
  h('span', { class: 'game-art', svg: art }), h('span', { class: 'game-words' }, h('small', { class: 'game-kind' }, kind), h('b', {}, name), h('small', {}, what), extra ? h('small', { class: 'game-best' }, extra) : null));

/** The four that the map brings later on, for whoever wants to meet them now. */
const OTHERS = [
  ['rocks', 'soleno', 'Atención', 'Derrumbe', 'Rompe solo lo que te pidan'],
  ['till', 'cajera', 'Cálculo', 'La caja', 'Cuentas de la calle, y rápido'],
  ['pairs', 'farero', 'Rapidez', 'Contra reloj', 'Compara dos y toca la correcta'],
  ['boss', 'embuste', 'Olfato', 'Don Embuste', '¿Verdad o embuste?'],
];

export function gamesSheet(root, { games, onCards, onPlay }) {
  const levels = games.worlds.flatMap((world) => world.levels);
  const lit = levels.reduce((sum, { stars }) => sum + stars, 0);
  return dialog(root, { cls: 'ticket games', title: 'Vagón de juegos' }, (done, title) => ticketShape(done, [title, h('span', {}, 'Prueba todo: aquí no se pierde nada')], [
    row(PAIR, 'Memoria', 'Parejas', 'Voltea y recuerda dónde están', lit ? `${lit} de ${levels.length * 3} estrellas` : '4 mundos, 24 niveles', () => done(onCards), true),
    OTHERS.map(([key, who, kind, name, what]) => row(figure(who), kind, name, what, record(games.best[key]), () => done(() => onPlay({ game: key }))))], quiet('Volver al mapa', () => done())));
}

/** @param last what has just been played, to go on from there */
export function cardsSheet(root, { games, last, deps, onPlay, onBack }) {
  const next = games.worlds.map(({ key, levels }) => ({ key, level: levels.find((one) => one.isOpen && !one.stars)?.level })).filter(({ level }) => level);
  const { key: at, level: here } = next.find(({ key }) => key === last?.world) ?? next[0] ?? {};
  const open = dialog(root, { cls: 'ticket games', title: 'Parejas' }, (done, title) => {
    const level = (world, { level: n, pairs, stars, isOpen }, why) => {
      const el = h('button', { class: `level${stars ? ' done' : ''}${isOpen ? '' : ' rest'}`, 'aria-disabled': String(!isOpen), 'data-focus': world.key === at && n === here, 'aria-label': `${world.name}, nivel ${n}: ${plural(pairs, 'pareja', 'parejas')}. ${isOpen ? (stars ? `${stars} de 3 estrellas` : 'Sin jugar') : 'Se abre con el anterior'}`,
        onclick: () => {
          if (isOpen) { done(() => onPlay({ game: 'cards', world: world.key, level: n })); return; }
          deps.sound.tick();
          deps.haptics.light();
          why.textContent = `El ${n} se abre con el ${n - 1}.`;
          refuse(el, open.sheet.querySelectorAll('[data-focus]'), why);
        } },
      h('b', {}, String(n)), h('span', { class: 'level-stars', svg: [0, 1, 2].map((i) => lamp(i < stars)).join('') }));
      return el;
    };
    return ticketShape(done, [title, h('span', {}, 'Sin reloj: solo cuentan los descuidos')], [
      games.worlds.map((world) => {
        const line = h('p', { class: 'small' }, world.isOpen ? world.rule : `Se abre con ${world.after}.`);
        return h('section', { class: `shelf is-${world.key}${world.isOpen ? '' : ' closed'}` }, h('h3', {}, world.name), line, world.isOpen ? h('div', { class: 'levels' }, world.levels.map((one) => level(world, one, line))) : null);
      }),
      row(PAIR, 'Rapidez', 'Parejas contra reloj', '60 segundos, mesa tras mesa', record(games.best.cards), () => done(() => onPlay({ game: 'cards' })))], quiet('Otros juegos', () => done(onBack)));
  });
  open.sheet.querySelector('[data-focus]')?.scrollIntoView({ block: 'center' });
  return open;
}
