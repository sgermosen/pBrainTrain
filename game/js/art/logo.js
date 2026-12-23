// The name is the game: "Train" is a wagon of its own, rolling on peppermint wheels.
import { at, BRAND, chispaHead, INK, wheel } from './sprites.js';

const FONT = "font-family=\"'Lilita One', 'Arial Rounded MT Bold', sans-serif\" font-size=\"96\" text-anchor=\"middle\" letter-spacing=\"1\"";

const word = (text, x, y, { fill, light, dy, rotate, id }) => {
  const letters = (extra, shift = 0) => `<text x="${x}" y="${y + shift}" dy="${dy}" rotate="${rotate}" ${FONT} ${extra}>${text}</text>`;
  return `${letters(`fill="#fff" stroke="#fff" stroke-width="30" stroke-linejoin="round"`, 5)}
    ${letters(`fill="${INK}" stroke="${INK}" stroke-width="18" stroke-linejoin="round"`, 7)}
    ${letters(`fill="${INK}" stroke="${INK}" stroke-width="16" stroke-linejoin="round"`)}
    ${letters(`fill="${fill}"`)}
    <clipPath id="${id}"><rect x="-200" y="${y - 100}" width="400" height="66"/></clipPath><g clip-path="url(#${id})">${letters(`fill="${light}"`)}</g>`;
};

/** Drawn around (0, 0) in a box of 340 × 262. */
export const logo = () => `
  ${at(0, -78, chispaHead('joy'), 1.18, -5)}
  ${word('Brain', 0, 6, { id: 'logo-a', fill: '#FF6FB3', light: '#FF9CCB', dy: '0 -5 4 -3 4', rotate: '-5 2 -2 4 3' })}
  <path d="M-150,112 H150" stroke="#fff" stroke-width="32" stroke-linecap="round"/><path d="M-150,112 H150" stroke="${INK}" stroke-width="18" stroke-linecap="round"/><path d="M150,112 H172" stroke="${INK}" stroke-width="10" stroke-linecap="round"/>
  ${word('Train', 0, 98, { id: 'logo-b', fill: BRAND.sun, light: '#FFE07A', dy: '0 3 -5 4 -3', rotate: '3 -3 2 -3 4' })}
  ${[-112, -38, 38, 112].map((x) => `<circle cx="${x}" cy="126" r="27" fill="#fff"/>${at(x, 126, wheel(20))}`).join('')}`;

export const LOGO_BOX = { x: -190, y: -146, w: 380, h: 304 };
