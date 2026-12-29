// «Parejas», the memory game: its worlds, what each table holds and what the stars ask for. Pure functions of their
// tables and a random source. Only the slips count, a pair missed with a card that had been seen already: what is turned
// over for the first time is luck, and luck takes no stars.
import { shuffled } from '../core/random.js';
import { HALVES } from './content.js';

const THINGS = ['palm', 'lollipop', 'gumdrop', 'house', 'boat', 'umbrella', 'starfish', 'balloon', 'star', 'coin', 'ticket', 'lighthouse', 'chest', 'train', 'whistle', 'flame'];
const PEOPLE = ['tata', 'guirero', 'refran', 'cajera', 'diva', 'manager', 'farero', 'pirata', 'capitana'];
const WAGONS = ['sabor', 'musica', 'deporte', 'mundo', 'palabras', 'ingenio', 'ciencia', 'historia', 'pantalla'];
/** What does not look the same from the other side. */
const SIDED = ['boat', 'train', 'palm', 'prisa', 'soleno'];

const some = (list, many, random) => shuffled(list, random).slice(0, many);
const twice = (face) => [{ face }, { face }];
/** Each deck gives so many pairs. Look-alikes come together, or nobody could mistake them. */
const DECKS = {
  things: (pairs, random) => some(THINGS, pairs, random).map(twice),
  wagons: (pairs, random) => some(WAGONS, pairs, random).map((topic) => twice(`wagon:${topic}`)),
  moods: (pairs, random) => some(PEOPLE, pairs / 2, random).flatMap((who) => [twice(`${who}:ask`), twice(`${who}:happy`)]),
  sides: (pairs, random) => some(SIDED, pairs / 2, random).flatMap((it) => [twice(it), twice(`${it}<`)]),
  halves: (pairs, random, key) => some(HALVES.find((set) => set.key === key).pairs, pairs, random).map((pair) => pair.map((text) => ({ text }))),
};

/** pairs: how many in each level. deck: one for all, or one for each. swap: turns after which two cards change places. */
export const WORLDS = [
  { key: 'playa', name: 'La Playa', rule: 'Voltea dos. Si son iguales, se quedan.', host: 'capitana', thanks: 'Todo en su sitio, como en mi barco.', deck: 'things', pairs: [3, 4, 6, 8, 10, 12] },
  { key: 'gemelos', name: 'Los Gemelos', rule: 'Se parecen, pero no todas son iguales.', host: 'soleno', thanks: 'A mí tampoco se me cuela nadie con cara de otro.', deck: ['moods', 'wagons', 'sides', 'moods', 'sides', 'moods'], pairs: [4, 6, 6, 8, 8, 10] },
  { key: 'naranjas', name: 'Medias Naranjas', rule: 'No son iguales: se completan.', host: 'refran', thanks: 'Cada oveja con su pareja.', deck: ['halves:cosas', 'halves:duplas', 'halves:refranes', 'halves:capitales', 'halves:autores', 'halves:mas-refranes'], pairs: [4, 4, 5, 6, 6, 6] },
  { key: 'traviesos', name: 'Los Traviesos', rule: 'El Despiste cambia dos de lugar. No las pierdas de vista.', host: 'pirata', thanks: 'Ni a mí me escondían tan bien el tesoro.', deck: 'things', pairs: [4, 6, 6, 8, 8, 10], swap: [4, 4, 3, 3, 2, 2] },
];
export const LEVELS = 6;
/** Levels of a world that open the next one. */
const OPENS = 3;

const isText = (deck) => deck.startsWith('halves');
/** Words need wide cards. The rest fills a phone held upright. */
const columnsFor = (pairs, deck) => (isText(deck) ? (pairs > 5 ? 3 : 2) : pairs === 3 || pairs === 6 ? 3 : 4);
/** The most slips for three stars and for two. test/cards.test.js plays them with a short memory and with a good one. */
const slipsFor = (pairs) => { const three = Math.max(1, Math.floor(pairs / 3)); return [three, three + Math.ceil(pairs / 2)]; };

/** One level, as a station of its own: it has no way to be lost. */
export function cardsLevel(key, level) {
  const world = WORLDS.find((it) => it.key === key);
  if (!world?.pairs[level - 1]) return null;
  const { name, rule, host, thanks, deck, pairs, swap } = world;
  const many = pairs[level - 1];
  return { type: 'cards', title: `${name} ${level}`, world: key, stage: level, rule, goal: many, slips: slipsFor(many), says: [host, rule, thanks], tables: [{ pairs: many, deck: Array.isArray(deck) ? deck[level - 1] : deck, swap: swap?.[level - 1] ?? 0 }] };
}

/** The same game with the clock on: one table after another. It is what the train meets on the open line. */
export const CARDS_CLOCK = {
  type: 'cards', title: 'Parejas contra reloj', rule: 'Voltea dos. Si son iguales, se quedan.', goal: 8, seconds: 60, marks: [12, 15],
  says: ['diva', 'Se me mezclaron las fotos de mis admiradores. ¿Las juntas?', 'Todas juntas. Y todas me adoran.'],
  tables: [3, 4, 6, 6, 8, 8].map((pairs) => ({ pairs, deck: 'things', swap: 0 })),
};

/** @returns the tables of a game, dealt. `pair` says which card goes with which. */
export const dealFor = ({ tables }, random) => tables.map(({ pairs, deck, swap }) => {
  const [name, key] = deck.split(':');
  return { columns: columnsFor(pairs, deck), swap, cards: shuffled(DECKS[name](pairs, random, key).flatMap((two, pair) => two.map((card) => ({ pair, ...card }))), random) };
});

/** What the player has of each world. A level opens with the one before it, and a world with some levels of the one before. @param album stars by world */
export function shelves(album) {
  const starsOf = (key, level) => album[key]?.[level - 1] ?? 0;
  return WORLDS.map(({ key, name, rule, pairs }, i) => {
    const before = WORLDS[i - 1];
    const isOpen = !before || before.pairs.filter((_, at) => starsOf(before.key, at + 1)).length >= OPENS;
    return { key, name, rule, isOpen, after: before ? `${OPENS} niveles de ${before.name}` : null, levels: pairs.map((many, at) => ({ level: at + 1, pairs: many, stars: starsOf(key, at + 1), isOpen: isOpen && (!at || starsOf(key, at) > 0) })) };
  });
}

/** What comes after a level: the next one or, at the end of a world, the first one of the next that is still to be done. */
export function nextLevel(album, key, level) {
  const all = shelves(album);
  const at = all.findIndex((world) => world.key === key);
  const next = all[at].levels[level] ? { world: key, level: level + 1 } : { world: all[at + 1]?.key, level: 1 };
  return all.find((world) => world.key === next.world)?.levels[next.level - 1].isOpen ? next : null;
}
