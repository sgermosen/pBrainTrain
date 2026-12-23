// Everybody who speaks at a station, by key: their name and how they look.
import { CUSTOMERS, customer } from './customers.js';
import { embuste } from './rivals.js';
import { chispa, soleno, svg } from './sprites.js';

const HOUSE = {
  chispa: ['Chispa', (mood) => chispa(mood === 'happy' ? 'joy' : 'happy'), { x: -44, y: -86, w: 88, h: 92 }],
  soleno: ['Don Soleno', soleno, { x: -52, y: -100, w: 118, h: 106 }],
  embuste: ['Don Embuste', (mood) => embuste(mood === 'happy' ? 'bow' : 'smug'), { x: -48, y: -124, w: 98, h: 132 }],
};
const cast = (key) => HOUSE[key] ?? [CUSTOMERS[key], (mood) => customer(key, mood), { x: -48, y: -104, w: 96, h: 110 }];

export const nameOf = (key) => cast(key)[0];

/** @param mood 'ask' | 'happy' */
export function figure(key, mood = 'ask') {
  const [, draw, box] = cast(key);
  return svg(draw(mood), box);
}

/** The ones who come to the counter of the shop. */
export const SHOPPERS = Object.keys(CUSTOMERS).filter((key) => key !== 'cajera');
