// What the platform says about a ride that has ended. Only words, so that test/words.test.js can read every sentence
// with the results of real rides.
import { EXTRA_SECONDS, MISSED_BACK } from '../engine/world.js';
import { plural } from './dom.js';
import { lack } from './order.js';
import { RIVALS } from './rivals.js';

const NUMBER = { 2: 'dos', 3: 'tres' };
const list = new Intl.ListFormat('es');
const short = (n, one, many) => `${n === 1 ? 'faltó' : 'faltaron'} ${plural(n, one, many)}`;

/** On the open line there is no station to reach: what counts is what was done. */
const DONE = { yard: '¡Pedido entregado!', rocks: '¡Vía despejada!', till: '¡Todos cobrados!', pairs: '¡Llegaste a tiempo!', cards: '¡Todas emparejadas!' };
/** A game of «Vagón de juegos» has no number: it leads nowhere either. */
export const reached = ({ number, title, type, free, world }) => (type === 'boss' ? '¡Le ganaste a Don Embuste!' : world ? `¡${title.replace(/ (?=\d)/, '\u00a0')}, completo!` : free || !number ? DONE[type] : `¡Llegaste a ${title}!`);

const nextStar = ({ stars }, { marks }) => (stars < 3 ? ` Con ${marks[stars - 1]} son ${NUMBER[stars + 1]} estrellas.` : '');

/** What the ride was worth, and why it was not worth more. */
const WON = {
  yard({ saved, fuel, stars, coal, right, wrong }, level) {
    if (fuel) return '¡Qué nervios! Con carbón extra se gana una estrella; sin él pueden ser tres.';
    if (saved) return 'Llegaste con lo último. ¡Qué nervios!';
    if (stars === 3) return wrong ? 'Elegiste tan bien que el carbón te sobró.' : 'Te sobró carbón: viaje perfecto.';
    const extra = level.spare - coal;
    const fewest = level.coal - level.gift - level.spare;
    if (!wrong) return `Las acertaste todas en ${plural(right, 'pregunta', 'preguntas')}. Hay un camino de ${fewest}, y da tres estrellas.`;
    const left = coal ? `Te ${coal === 1 ? 'sobró' : 'sobraron'} ${coal} de carbón.` : 'Llegaste con el carbón justo.';
    return `${left} ${extra <= wrong ? `Con ${plural(extra, 'fallo', 'fallos')} menos son tres estrellas.` : `Con ${level.spare} de sobra son tres estrellas.`}`;
  },
  boss: ({ stars, wrong }) => (stars === 3 ? 'No te engañó ni una vez.' : `Te engañó ${plural(wrong, 'vez', 'veces')} y aun así se quedó sin mentiras.`),
  rocks: ({ wrong }) => (wrong ? `Vía limpia, con ${plural(wrong, 'fallo', 'fallos')}. Sin fallos son tres estrellas.` : 'Vía limpia y sin un solo fallo.'),
  till: (result, level) => `Cobraste bien a ${result.right} clientes.${nextStar(result, level)}`,
  pairs: (result, level) => `${result.right} aciertos antes de que se apagara la luz.${nextStar(result, level)}`,
  cards(result, level) {
    const { stars, wrong, right } = result;
    if (!level.slips) return `${right} parejas en ${level.seconds} segundos.${nextStar(result, level)}`;
    if (!wrong) return 'Ni un descuido. Las tenías todas en la cabeza.';
    const most = level.slips[2 - stars];
    return `${plural(wrong, 'descuido', 'descuidos')} en ${right} parejas.${stars < 3 ? ` Con ${most} o menos son ${NUMBER[stars + 1]} estrellas.` : ''}`;
  },
};
export const wonText = (result, level) => WON[result.type](result, level);

/** What waits for whoever has lost twice in a row. @param n more than what this ride already had */
const GIFTS = {
  yard: (n) => `si empiezas otra vez, sales con ${n} de carbón de más`, till: (n) => `te guardé ${n * EXTRA_SECONDS} segundos de más`, pairs: (n) => `te guardé ${n * EXTRA_SECONDS} segundos de más`, cards: (n) => `te guardé ${n * EXTRA_SECONDS} segundos de más`,
  rocks: (n) => `la próxima vez te perdono ${plural(n, 'fallo', 'fallos')} más`, boss: (n) => `la próxima vez te ${n === 1 ? 'hace falta un acierto' : 'hacen falta dos aciertos'} menos`,
};

/** Whoever knew everything and still fell short needs a plan, not an answer. */
const plan = (open) => `Las acertaste todas. El truco está en el pedido: ${open.includes('gold') ? 'el oro sale con tres iguales, uno detrás del otro.' : open.includes('chest') ? 'los cofres vienen detrás, así que saca primero lo de delante.' : 'mira qué viene detrás antes de elegir vía.'}`;

const LOST = {
  yard({ short: left, wrong, open, facts }, level, { order }) {
    const { text, one } = lack(order);
    const what = facts.filter((f) => f.missed).length > MISSED_BACK ? 'Lo último que fallaste' : 'Lo que fallaste';
    return [`Te ${one ? 'faltó' : 'faltaron'} ${text}`, `${left === 1 ? 'Estuviste a nada. ' : ''}${wrong ? `${what} te sale otra vez. Abajo tienes la respuesta.` : plan(open)}`];
  },
  // He takes the wagon away, or his turns run out with the wagon on its way.
  boss: (result, level, { rope, pull, slack, rounds }) => ['Don Embuste ganó esta vez',
    `${rope > -slack ? `Se acabaron los ${rounds} turnos y al vagón le ${short(pull - rope, 'paso', 'pasos')}. ` : ''}Las mentiras que ya oíste no las puede repetir.`],
  rocks: () => ['Esas piedras eran duras', 'Aquí no hay prisa: puedes leerlas todas antes de tocar una.'],
  till: ({ right }, { goal }) => [`Te ${short(goal - right, 'cliente', 'clientes')}`, 'Redondea primero y ajusta después: es más rápido.'],
  pairs: ({ right }, { goal }) => [`Te ${short(goal - right, 'acierto', 'aciertos')}`, 'La próxima vez sale con otras parejas.'],
  cards: ({ right }, { goal }) => [`Te ${short(goal - right, 'pareja', 'parejas')}`, 'Un truco: di en voz baja lo que vas viendo.'],
};
/** @returns a title and what comes under it. What this ride already had is not news. */
export function lostText(result, level, state) {
  const { type, gift } = result;
  const [title, text] = LOST[type](result, level, state);
  return [title, gift > level.gift ? `${text} Además, ${GIFTS[type](gift - level.gift)}.` : text];
}

/** Who comes back tomorrow with what was missed, and what it takes to keep it. */
export function heldText(facts) {
  const gone = facts.filter((f) => f.missed && f.rival);
  if (!gone.length) return null;
  const [keepers, needs] = [[...new Set(gone.map((f) => f.rival))], [...new Set(gone.map((f) => f.need))]];
  const days = needs.length === 1 ? `en ${NUMBER[needs[0]]} días distintos` : 'en días distintos';
  return { keeper: keepers[0], text: `${list.format(keepers.map((k) => RIVALS[k].name))} ${keepers.length === 1 ? 'vuelve' : 'vuelven'} mañana con ${plural(gone.length, 'vagón', 'vagones')}. ${keepers.length > 1 ? 'Gánales' : 'Gánale'} ${days} y ${gone.length > 1 ? 'son tuyos' : 'es tuyo'}.` };
}

/** @returns a title and what comes under it */
export function rematchText({ facts, recovered }) {
  const steel = facts.filter((f) => f.steel).length;
  if (!recovered) return [facts.length === 1 ? `${RIVALS[facts[0].rival].name} ganó esta vez` : 'Hoy ganaron ellos', `${facts.length === 1 ? 'Vuelve' : 'Vuelven'} mañana. Esta vez con la respuesta fresca.`];
  return [`¡${plural(recovered, 'vagón recuperado', 'vagones recuperados')}!`,
    steel ? `${steel === 1 ? 'Uno ya es de acero: lo acertaste' : `${steel} ya son de acero: los acertaste`} en días distintos.`
      : recovered === 1 ? 'Vuelve en unos días, a ver si de verdad te lo quedaste.' : 'Vuelven en unos días, a ver si de verdad te los quedaste.'];
}

/** Against somebody the points decide; alone, how many wagons arrived. */
export const lineTitle = ({ points, best, versus }) => (!versus ? (points === best ? '¡Tren completo!' : `${points} de ${best} vagones`)
  : points > versus.points ? `¡Ganaste ${points} a ${versus.points}!` : points === versus.points ? `¡Empate a ${points}!` : `Te ganó ${versus.points} a ${points}`);
