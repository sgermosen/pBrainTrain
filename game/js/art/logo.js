// The name is the game: "Mentales" is a wagon of its own, rolling on peppermint wheels, and the i of "Chispas" throws a spark.
import { at, BRAIN, BRAND, chispaHead, INK, wheel } from './sprites.js';

export const NAME = 'Chispas Mentales';

const word = (text, x, y, { size, fill, light, dy, rotate, id }) => {
  const letters = (extra, shift = 0) => `<text x="${x}" y="${y + shift}" dy="${dy}" rotate="${rotate}" font-family="'Lilita One', 'Arial Rounded MT Bold', sans-serif" font-size="${size}" text-anchor="middle" letter-spacing="1" ${extra}>${text}</text>`;
  return `${letters(`fill="#fff" stroke="#fff" stroke-width="30" stroke-linejoin="round"`, 5)}
    ${letters(`fill="${INK}" stroke="${INK}" stroke-width="18" stroke-linejoin="round"`, 7)}
    ${letters(`fill="${INK}" stroke="${INK}" stroke-width="16" stroke-linejoin="round"`)}
    ${letters(`fill="${fill}"`)}
    <clipPath id="${id}"><rect x="-240" y="${y - size * 1.04}" width="480" height="${size * 0.69}"/></clipPath><g clip-path="url(#${id})">${letters(`fill="${light}"`)}</g>`;
};

const CAP = 'M-19,-20 C-22,-38 22,-38 19,-20 Z';
const SPARK = 'M0,-17 Q3.4,-3.4 17,0 Q3.4,3.4 0,17 Q-3.4,3.4 -17,0 Q-3.4,-3.4 0,-17 Z';
const cut = (d, color, width) => `<path d="${d}" fill="${color}" stroke="${color}" stroke-width="${width}" stroke-linejoin="round"/>`;

/** Chispa's head cut out like a sticker. */
export const sticker = (mood) => `${cut(BRAIN, '#fff', 11)}${cut(CAP, '#fff', 11)}${cut(BRAIN, INK, 4.6)}${cut(CAP, INK, 4.6)}${chispaHead(mood)}`;

/** A spark cut out like a sticker. */
export const spark = (fill = BRAND.sun, light = BRAND.sunLight) => `${cut(SPARK, '#fff', 21)}${cut(SPARK, INK, 9)}<path d="${SPARK}" fill="${fill}"/><path d="M0,-11 Q-1.8,-2.6 -9,-0.6" fill="none" stroke="${light}" stroke-width="3" stroke-linecap="round"/>`;

/** Drawn around (0, 0). */
export const logo = () => `
  ${at(42, -80, sticker('joy'), 1.34, { rotate: 5 })}
  ${word('Chıspas', 0, 4, { id: 'logo-a', size: 94, fill: '#FF6FB3', light: '#FF9CCB', dy: '2 -6 3 3 -5 4 -3', rotate: '-6 2 -2 3 -2 3 5' })}
  ${at(-46, -76, spark(), 0.92, { rotate: 8 })}${at(114, -100, spark(), 0.6, { rotate: -10 })}${at(-16, -122, spark(), 0.5, { rotate: 14 })}
  <path d="M-172,106 H172" stroke="#fff" stroke-width="32" stroke-linecap="round"/><path d="M-172,106 H172" stroke="${INK}" stroke-width="18" stroke-linecap="round"/><path d="M172,106 H194" stroke="${INK}" stroke-width="10" stroke-linecap="round"/>
  ${word('Mentales', 0, 92, { id: 'logo-b', size: 82, fill: BRAND.sun, light: '#FFE07A', dy: '0 3 -5 4 -3 3 -4 3', rotate: '3 -3 2 -3 3 -2 3 -3' })}
  ${[-132, -46, 46, 132].map((x) => `<circle cx="${x}" cy="120" r="27" fill="#fff"/>${at(x, 120, wheel(20))}`).join('')}`;

export const LOGO_BOX = { x: -212, y: -150, w: 424, h: 304 };
