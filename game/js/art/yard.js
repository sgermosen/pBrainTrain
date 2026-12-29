// The pieces of the yard: golden and steel wagons, coal, chests and the tools. Same convention as sprites.js.
import { at, BRAND, FLAVORS, icon, INK, star, svg, wagon, WAGON, wagonBody, wheel } from './sprites.js';
import { rival } from './rivals.js';

const wheels = WAGON.wheels.map(([x, y, r]) => at(x, y, wheel(r))).join('');

/** Three equal wagons melted into one. A star on top and a ribbon of its topic, so nobody takes it for Sabor. */
export const goldBody = (topic) => `<g transform="translate(26 -47) scale(1.12)">${star('#FFF3B8', '#D98200')}</g>
  <rect x="48" y="-13" width="9" height="3.6" rx="1.8" fill="${INK}"/><path d="M3,-36 H49 V-15 Q49,-8 42,-8 H10 Q3,-8 3,-15 Z" fill="${BRAND.sun}"/><path d="M3,-17 H49 V-15 Q49,-8 42,-8 H10 Q3,-8 3,-15 Z" fill="#E08A00"/>
  <path d="M9,-34 H18 L11,-9 H8 L5,-11 Z M23,-34 H27 L20,-9 H16 Z" fill="#fff" opacity=".6"/><path d="M3,-28 H49 V-20 H3 Z" fill="${FLAVORS[topic].base}"/><path d="M3,-28 H49 V-26.2 H3 Z" fill="#fff" opacity=".4"/>
  <rect x="0" y="-40" width="52" height="8" rx="4" fill="#FFE795"/><rect x="4" y="-38.6" width="26" height="2.4" rx="1.2" fill="#fff" opacity=".85"/><rect x="5" y="-11.5" width="42" height="3.8" rx="1.9" fill="${INK}"/>`;

export const goldWagon = (topic) => goldBody(topic) + wheels;

/** Won back on other days until it stays: steel, with a brass plate. */
export const steelBody = (topic) => `<path d="M8,-38 Q26,-58 44,-38 Z" fill="${FLAVORS[topic].base}"/><path d="M13,-41 Q22,-50 32,-48" fill="none" stroke="#fff" stroke-width="2.2" stroke-linecap="round" opacity=".6"/>
  <rect x="48" y="-13" width="9" height="3.6" rx="1.8" fill="${INK}"/><path d="M4,-34 H48 V-15 Q48,-9 42,-9 H10 Q4,-9 4,-15 Z" fill="#C9D4E3"/><path d="M4,-18 H48 V-15 Q48,-9 42,-9 H10 Q4,-9 4,-15 Z" fill="#93A3B9"/><path d="M10,-34 H20 L12,-9 H10 Q6,-9 5,-12 Z" fill="#fff" opacity=".5"/>
  <rect x="1" y="-38" width="50" height="7.5" rx="3.75" fill="#EEF3F9"/>${[8, 17, 35, 44].map((x) => `<circle cx="${x}" cy="-30.4" r="1.2" fill="#6F7F95"/>`).join('')}
  <rect x="13" y="-28" width="26" height="14" rx="3.5" fill="${BRAND.sun}"/><rect x="13" y="-28" width="26" height="4" rx="2" fill="${BRAND.sunLight}"/><g transform="translate(26 -20.5) scale(.44)">${icon(FLAVORS[topic].icon, '#5B2A00', 3.4)}</g><rect x="5" y="-11.5" width="42" height="3.8" rx="1.9" fill="${INK}"/>`;

export const steelWagon = (topic) => steelBody(topic) + wheels;

/** Any topic will do. */
const ANY = `<rect x="48" y="-13" width="9" height="3.6" rx="1.8" fill="${INK}"/><path d="M4,-34 H48 V-15 Q48,-9 42,-9 H10 Q4,-9 4,-15 Z" fill="#A79DBB"/><path d="M4,-18 H48 V-15 Q48,-9 42,-9 H10 Q4,-9 4,-15 Z" fill="#8A7FA3"/><rect x="1" y="-38" width="50" height="7.5" rx="3.75" fill="#D9D2E6"/><path d="M26,-29.5 V-14.5 M18.5,-22 H33.5" stroke="#fff" stroke-width="4.2" stroke-linecap="round"/>${wheels}`;

export const chest = () => `<rect x="-14" y="-12" width="28" height="16" rx="3.5" fill="#A45A1E"/><path d="M-14,-11 C-14,-24 14,-24 14,-11 Z" fill="#CF8133"/><path d="M4,-20.6 C11,-19 14,-16 14,-11 H7 C8,-15 7,-18 4,-20.6 Z" fill="${INK}" opacity=".18"/>
  <path d="M-14,-10.5 H14" stroke="${BRAND.sun}" stroke-width="3.4"/><path d="M-8.5,-19 V4 M8.5,-19 V4" stroke="${BRAND.sunDark}" stroke-width="2.6"/><rect x="-4" y="-13" width="8" height="8.5" rx="2.4" fill="${BRAND.sun}" stroke="#8A4B00" stroke-width="1.6"/><circle cy="-9.4" r="1.5" fill="#8A4B00"/>`;

/** A lump of coal with the shine of a sweet. */
const LUMP = '<path d="M-9,-8 L-3,-14 L5,-13 L10,-5 L7,2 L-3,3 L-10,-2 Z" fill="#3B2A63"/><path d="M-9,-8 L-3,-14 L1,-7 L-5,-2 Z" fill="#7D63BE"/><path d="M5,-13 L10,-5 L1,-7 Z" fill="#563E8C"/><path d="M-10,-2 L-5,-2 L-3,3 Z" fill="#241547"/><circle cx="-3.6" cy="-10" r="1.5" fill="#fff" opacity=".85"/>';
export const lump = () => svg(LUMP, { x: -11, y: -15, w: 22, h: 19 });

/**
 * A wagon of the yard as it stands on its siding: twins, a chest or the rival who brings it back.
 * @param wagon { topic, double, chest, rival }
 */
export function cargo({ topic, double = false, chest: carries = false, rival: rider = null }, mood = 'smug') {
  const one = wagon(topic, { unknown: Boolean(rider) });
  return `${double ? at(56, 0, one) : ''}${one}${carries ? at(26, -42, chest()) : ''}${rider ? at(24, -36, rival(rider, mood), 0.92) : ''}`;
}

/** Room for a wagon with somebody on top. */
export const cargoBox = ({ double }) => ({ x: -13, y: -92, w: double ? 132 : 76, h: 94 });

/** One place of the order: what kind of piece it wants. */
export function slotArt(kind) {
  if (kind === 'chest') return svg(at(26, -13, chest(), 1.35), { x: -2, y: -58, w: 60, h: 60 });
  return svg(kind === 'any' ? ANY : kind === 'gold' ? goldWagon('musica') : wagon(kind), { x: -2, y: -58, w: 60, h: 60 });
}

export const wagonArt = (topic, options) => svg(wagon(topic, options), { x: -2, y: -56, w: 60, h: 58 });
export { wagonBody };

const tool = (inner) => svg(inner, { x: -16, y: -14, w: 32, h: 28 });
/** One of the pictures of the memory cards. It was a tool before the joker. */
export const WHISTLE = tool(`<path d="M-3,-5 H13 Q15,-5 15,-3 V0 Q15,2 13,2 H5 A8,8 0 1 1 -3,-5 Z" fill="${BRAND.sun}"/><path d="M5,2 A8,8 0 0 1 -11,4 A9,9 0 0 0 4,-1 Z" fill="${BRAND.sunDark}"/><circle cx="-3" cy="3" r="3.4" fill="${INK}"/><path d="M3,-9 V-12 M8,-9 L10,-12 M-2,-9 L-4,-12" stroke="${BRAND.sun}" stroke-width="2.4" stroke-linecap="round"/>`);
/** The joker of a pack of cards, with the cap of a jester. */
const JOKER = `<g transform="rotate(-8)"><rect x="-10" y="-12.4" width="20" height="25" rx="4.4" fill="#fff" stroke="${BRAND.grape}" stroke-width="2"/>
  <path d="M0,5 H-6 C-5.8,1.4 -6.2,-1.4 -7.4,-3 C-4.8,-3.6 -3,-2.4 -2.2,-.2 C-1.9,-3.4 -1.1,-6 0,-7.8 Z" fill="${BRAND.mint}"/><path d="M0,5 H6 C5.8,1.4 6.2,-1.4 7.4,-3 C4.8,-3.6 3,-2.4 2.2,-.2 C1.9,-3.4 1.1,-6 0,-7.8 Z" fill="${BRAND.grape}"/>
  <rect x="-6.6" y="4.4" width="13.2" height="3.4" rx="1.7" fill="${BRAND.sunDark}"/>${[[-7.2, -3.2], [0, -8], [7.2, -3.2]].map(([x, y]) => `<circle cx="${x}" cy="${y}" r="1.9" fill="${BRAND.sun}" stroke="${BRAND.sunDark}" stroke-width=".7"/>`).join('')}</g>`;
export const TOOLS = {
  whistle: { name: 'Comodín', hint: 'Quita una opción mala', art: tool(JOKER) },
  brake: { name: 'Freno', hint: 'Perdona un fallo', art: tool(`<path d="M-5,-12 H5 L12,-5 V5 L5,12 H-5 L-12,5 V-5 Z" fill="${BRAND.mint}"/><path d="M12,-1 V5 L5,12 H-5 L-12,5 V3 C-4,10 8,8 12,-1 Z" fill="#C91F43"/><rect x="-7" y="-3" width="14" height="6" rx="3" fill="#fff"/>`) },
  shunt: { name: 'Desvío', hint: 'Manda un vagón atrás', art: tool(`<path d="M-13,8 H-3 C5,8 2,-7 10,-7 M-13,-7 H-7" fill="none" stroke="${BRAND.grape}" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"/><path d="M6,-12.5 L12.5,-7 L6,-1.5" fill="none" stroke="${BRAND.grape}" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"/>`) },
};
