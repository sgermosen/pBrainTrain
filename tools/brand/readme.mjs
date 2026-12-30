// Draws what the README shows, with the drawings of the game: a train that never stops and the five rivals.
//   node tools/brand/readme.mjs [folder]
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { rival, RIVAL_BOX } from '../../game/js/art/rivals.js';
import { at, chispa, FLAVORS, LOCO, locoBody, svg, WAGON, wagonBody, wheel } from '../../game/js/art/sprites.js';
import { COSTA, PUFFS } from '../../game/js/art/worlds.js';
import { RIVALS } from '../../game/js/ui/rivals.js';

const out = process.argv[2] ?? fileURLToPath(new URL('../../docs/readme', import.meta.url));
const [W, H, RAIL] = [1000, 250, 206];
/** How long a stretch of a thousand units of the front plane takes to go by, in seconds. */
const PACE = 9;

const rolling = (wheels) => wheels.map(([x, y, r]) => at(x, y, `<g class="roll" style="animation-duration:${(r * 0.095).toFixed(2)}s">${wheel(r)}</g>`)).join('');
const car = (x, body, wheels, i) => at(x, RAIL, `<g class="ride" style="animation-delay:-${i * 0.13}s">${body}</g>${rolling(wheels)}`, 1.12);

/** One strip of the world, laid twice so that it can go round without a seam. */
function strip(name) {
  const { w, h, bottom, speed, draw } = COSTA.strips[name];
  const again = Array.from({ length: Math.ceil(W / w) }, (_, i) => `<use href="#${name}" x="${(i + 1) * w}"/>`).join('');
  const tiles = `<g id="${name}">${draw()}</g>${again}`;
  return `<g transform="translate(0 ${RAIL - bottom - h})"><g class="pass" style="--far:-${w}px;animation-duration:${(w / 1000 / speed * PACE).toFixed(1)}s">${tiles}</g></g>`;
}

function train() {
  const flavors = Object.keys(FLAVORS).filter((key) => key !== 'vista');
  const step = 1.12 * (WAGON.width + 6);
  const start = 118;
  const engine = start + flavors.length * step;
  const cars = flavors.map((key, i) => car(start + i * step, wagonBody(key), WAGON.wheels, i));
  const [sx, sy] = LOCO.stack;
  const smoke = [0, 1, 2, 3].map((i) => at(engine + sx * 1.12, RAIL + sy * 1.12, `<g class="puff" style="animation-delay:-${i * 0.7}s">${PUFFS[i % 2]}</g>`)).join('');
  const [top, middle, low] = COSTA.sky;
  return svg(`<style>
    .pass { animation: pass linear infinite } .roll { animation: roll linear infinite } .ride { animation: ride .52s ease-in-out infinite } .puff { animation: puff 2.8s ease-out infinite }
    @keyframes pass { to { transform: translateX(var(--far)) } }
    @keyframes roll { to { transform: rotate(360deg) } }
    @keyframes ride { 50% { transform: translateY(-1.3px) } }
    @keyframes puff { from { transform: translate(0, 0) scale(.35); opacity: .95 } to { transform: translate(-130px, -62px) scale(1.7); opacity: 0 } }
    @media (prefers-reduced-motion: reduce) { .pass, .roll, .ride, .puff { animation-play-state: paused } }
  </style>
  <defs><linearGradient id="sky" x2="0" y2="1"><stop stop-color="${top}"/><stop offset=".55" stop-color="${middle}"/><stop offset="1" stop-color="${low}"/></linearGradient>
    <linearGradient id="sea" x2="0" y2="1"><stop stop-color="${COSTA.sea[0]}"/><stop offset="1" stop-color="${COSTA.sea[1]}"/></linearGradient>
    <clipPath id="frame"><rect width="${W}" height="${H}" rx="26"/></clipPath></defs>
  <g clip-path="url(#frame)"><rect width="${W}" height="${H}" fill="url(#sky)"/><rect y="${RAIL - 92}" width="${W}" height="100" fill="url(#sea)"/>
    ${['clouds', 'far', 'waves', 'boats', 'coast', 'dunes', 'track'].map(strip).join('')}
    ${smoke}${cars.join('')}${car(engine, locoBody('joy'), LOCO.wheels, flavors.length)}</g>`, { w: W, h: H, label: 'El tren de Chispas Mentales con sus nueve vagones, uno por tema' });
}

/** GitHub has a light side and a dark one: each character brings its own background. */
const card = (inner, { x, y, w, h }, color, label) => {
  const side = Math.max(w, h) + 18;
  const [left, top] = [x - (side - w) / 2, y - (side - h) / 2];
  return svg(`<rect x="${left}" y="${top}" width="${side}" height="${side}" rx="${side * 0.2}" fill="${color}"/>${inner}`, { x: left, y: top, w: side, h: side, label });
};

const files = {
  'train.svg': train(),
  'chispa.svg': card(chispa('joy'), { x: -46, y: -90, w: 92, h: 96 }, '#FFC531', 'Chispa'),
  ...Object.fromEntries(Object.entries({ laguna: '#B9F0C6', prisa: '#FFB499', despiste: '#A9E4FF', embuste: '#FFE08A', olvido: '#8257FF' })
    .map(([key, color]) => [`${key}.svg`, card(rival(key), RIVAL_BOX, color, RIVALS[key].name)])),
};
mkdirSync(out, { recursive: true });
for (const [name, text] of Object.entries(files)) {
  const tidy = text.replace(/\n\s*/g, '');
  writeFileSync(join(out, name), `${tidy}\n`);
  console.log(name, tidy.length);
}
