// The faces of the cards: what the game already draws, each thing in its own box, and the back that hides them.
import { figure, nameOf } from './cast.js';
import { spark } from './logo.js';
import { RIVAL_BOX, rival } from './rivals.js';
import { balloon, boat, BRAND, coin, FLAVORS, flame, gumdrop, house, lighthouse, loco, lollipop, palm, star, starfish, svg, ticket, umbrella } from './sprites.js';
import { chest, TOOLS, wagonArt } from './yard.js';

const THINGS = {
  palm: ['Palmera', () => palm(), [-44, -116, 116, 122]],
  lollipop: ['Paleta', () => lollipop(), [-26, -84, 52, 90]],
  gumdrop: ['Gomita', () => gumdrop(), [-24, -30, 48, 36]],
  house: ['Casita', () => house(), [-42, -70, 84, 78]],
  boat: ['Barco', () => boat(), [-30, -48, 60, 58]],
  umbrella: ['Sombrilla', () => umbrella(), [-32, -52, 64, 58]],
  starfish: ['Estrella de mar', () => starfish(), [-13, -13, 26, 26]],
  balloon: ['Globo', () => balloon(), [-34, -90, 68, 92]],
  star: ['Estrella', () => star(), [-18, -18, 36, 36]],
  coin: ['Moneda', () => coin(), [-14, -14, 28, 28]],
  ticket: ['Boleto', () => ticket(), [-20, -16, 40, 32]],
  lighthouse: ['Faro', () => lighthouse(), [-32, -116, 64, 124]],
  chest: ['Cofre', () => chest(), [-17, -25, 34, 32]],
  train: ['Tren', () => loco('happy'), [-6, -84, 128, 90]],
  flame: ['Fogata', () => flame(), [-15, -17, 30, 34]],
  prisa: ['Colibrí', () => rival('prisa'), [RIVAL_BOX.x, RIVAL_BOX.y, RIVAL_BOX.w, RIVAL_BOX.h]],
};
const MOODS = { ask: 'en calma', happy: 'de risa' };

/**
 * @param key a thing; «who:mood»; «wagon:topic»; with «<» at the end, seen from the other side
 * @returns {{ name: string, art: string, isTurned: boolean }} its name is for whoever cannot see it: look-alikes are told apart
 */
export function face(key) {
  const [what, which] = key.replace('<', '').split(':');
  const isTurned = key.endsWith('<');
  const draw = {
    wagon: () => [`Vagón de ${FLAVORS[which].name}`, wagonArt(which)],
    whistle: () => ['Silbato', TOOLS.whistle.art],
  }[what] ?? (() => {
    if (!THINGS[what]) return [which ? `${nameOf(what)}, ${MOODS[which]}` : nameOf(what), figure(what, which)];
    const [name, sprite, [x, y, w, h]] = THINGS[what];
    return [name, svg(sprite(), { x, y, w, h })];
  });
  const [name, art] = draw();
  return { name: isTurned ? `${name}, al revés` : name, art, isTurned };
}

/** What every card looks like until it is turned over. */
export const BACK = svg(`<g opacity=".95">${spark(BRAND.sun, BRAND.sunLight)}</g>`, { x: -34, y: -34, w: 68, h: 68 });

/** Two cards, one of them face up: the door of «Vagón de juegos». */
export const PAIR = svg(`<g transform="rotate(-10)"><rect x="-19" y="-17" width="24" height="33" rx="5" fill="#fff" stroke="#D3C3E8" stroke-width="1.6"/><rect x="-16.5" y="-14.5" width="19" height="28" rx="3.5" fill="${BRAND.grape}"/></g>
  <g transform="rotate(8)"><rect x="-5" y="-16" width="25" height="34" rx="5.5" fill="#fff" stroke="#D3C3E8" stroke-width="1.6"/><g transform="translate(7.5 1.6) scale(.68)">${star()}</g></g>`, { x: -23, y: -22, w: 46, h: 44 });
