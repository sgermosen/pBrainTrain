// Worlds: palette and parallax strips for the ride. Each strip tiles horizontally and declares the
// distance from its bottom edge to the rail, so the scene can place it at any height.
import { at, balloon, boat, cloud, gumdrop, house, INK, lighthouse, lollipop, palm, starfish, umbrella } from './sprites.js';

const wave = (x, y, w, o = 0.55) =>
  `<path d="M${x},${y} q${w / 4},-4 ${w / 2},0 t${w / 2},0" fill="none" stroke="#fff" stroke-width="2.4" stroke-linecap="round" opacity="${o}"/>`;

/** Smooth hill line that starts and ends at the same height, so the strip tiles without a seam. */
function hills(width, height, bumps, fill, edge) {
  let d = `M0,${height} V${bumps[0][1]}`;
  for (let i = 0; i < bumps.length; i++) {
    const [x0, y0] = bumps[i];
    const [x1, y1] = i + 1 < bumps.length ? bumps[i + 1] : [width, bumps[0][1]];
    const mid = (x0 + x1) / 2;
    d += ` C${mid},${y0} ${mid},${y1} ${x1},${y1}`;
  }
  const line = d.replace(`M0,${height} V${bumps[0][1]}`, `M0,${bumps[0][1]}`);
  return `<path d="${d} V${height} Z" fill="${fill}"/>${edge ? `<path d="${line}" fill="none" stroke="${edge}" stroke-width="4"/>` : ''}`;
}

const sleepers = (w, h, step, { wood, ballast, ballastDark, rail, railLight }) => {
  let s = `<rect y="5" width="${w}" height="${h}" fill="${ballast}"/><rect y="22" width="${w}" height="${h}" fill="${ballastDark}"/>`;
  for (let x = 0; x < w; x += step) s += `<rect x="${x + 4}" y="4" width="${step - 9}" height="11" rx="2.5" fill="${wood}"/><rect x="${x + 4}" y="4" width="${step - 9}" height="3.2" rx="1.6" fill="#fff" opacity=".22"/>`;
  return `${s}<rect width="${w}" height="5" fill="${rail}"/><rect width="${w}" height="1.8" fill="${railLight}"/>`;
};

export const COSTA = {
  key: 'costa',
  name: 'Costa de Coco',
  sky: ['#35BFE6', '#93E4EE', '#FFF1D0'],
  sun: ['#FFFDF0', '#FFE79A'],
  sea: ['#35CDD5', '#12A3BE'],
  accent: '#FF5C7F', accentDark: '#D2305A', surface: '#FFF9EE',
  tunnel: { dark: '#24114F', brick: '#33196B', rim: '#8A4B2A', rimLight: '#C98544' },
  strips: {
    clouds: { w: 1000, h: 96, bottom: 128, speed: 0.03, draw: () => [
      at(120, 78, cloud({ shade: '#FFD0E7' }), 0.95), at(372, 46, cloud({ shade: '#FFE1F0' }), 0.6),
      at(590, 88, cloud({ shade: '#FFD0E7' }), 0.8), at(818, 56, cloud({ shade: '#FFE1F0' }), 1.05)].join('') },
    far: { w: 900, h: 46, bottom: 90, speed: 0.07, draw: () =>
      `<path d="M40,46 C70,18 96,4 126,10 C150,-2 186,14 214,30 C228,38 240,44 252,46 Z" fill="#7FC9DE"/><path d="M126,10 C150,-2 186,14 214,30 C228,38 240,44 252,46 H150 C166,30 150,18 126,10 Z" fill="#6AB6D2"/>
       <path d="M470,46 C500,30 520,22 548,26 C580,6 620,18 650,34 C664,42 676,45 690,46 Z" fill="#8ED3E2"/><path d="M548,26 C580,6 620,18 650,34 C664,42 676,45 690,46 H590 C600,36 580,30 548,26 Z" fill="#74C0D6"/>` },
    waves: { w: 480, h: 46, bottom: 42, speed: 0.13, draw: () =>
      [[20, 10, 34, 0.5], [96, 24, 46, 0.55], [190, 8, 28, 0.45], [250, 32, 54, 0.6], [330, 16, 36, 0.5], [420, 28, 44, 0.6]].map((a) => wave(...a)).join('') },
    boats: { w: 1700, h: 62, bottom: 44, speed: 0.17, draw: () =>
      at(260, 46, boat(), 0.72) + at(900, 42, boat('#FFB81F', '#E08A00'), 0.5, { flip: true }) + at(1360, 48, boat('#8257FF', '#5A30D6'), 0.62) },
    // The group leaves 40 px above the hills for the tallest palms.
    coast: { w: 1260, h: 172, bottom: 12, speed: 0.38, draw: () => `<g transform="translate(0 40)">${
      hills(1260, 132, [[0, 96], [130, 74], [300, 98], [470, 80], [640, 101], [820, 72], [1000, 98], [1130, 86]], '#53CF7F', '#8BEBA2')
      + hills(1260, 132, [[0, 116], [180, 106], [420, 118], [700, 104], [960, 118]], '#33B76B')
      + at(64, 100, palm(), 0.78) + at(110, 92, gumdrop('#FFB81F', '#E08A00'), 0.7) + at(168, 88, house(), 0.72)
      + at(236, 98, palm({ stripe: '#8257FF' }), 0.66, { flip: true }) + at(330, 104, lollipop('#2C93FF', 46, 15), 0.86)
      + at(362, 106, lollipop('#FF5CA8', 60, 18), 0.86) + at(440, 92, house({ wall: '#38C7D6', wallDark: '#1590A3', roof: '#FF5C7F', roofDark: '#C9284F' }), 0.74)
      + at(500, 92, palm(), 0.84) + at(566, 102, gumdrop('#FF5CA8', '#CF2A79'), 0.9) + at(596, 104, gumdrop('#8257FF', '#5A30D6'), 0.6)
      + at(700, 100, palm({ stripe: '#FFB81F' }), 0.7) + at(740, 92, palm(), 0.9, { flip: true }) + at(828, 84, lighthouse(), 0.72)
      + at(912, 98, lollipop('#35BF5C', 50, 16), 0.86) + at(975, 104, house({ wall: '#FFC531', wallDark: '#E08A00', roof: '#12B5AE', roofDark: '#067C7C' }), 0.74)
      + at(1050, 102, gumdrop('#35BF5C', '#17893B'), 1) + at(1110, 98, palm(), 0.8) + at(1192, 104, lollipop('#FF6A3C', 54, 17), 0.86)}</g>` },
    dunes: { w: 980, h: 58, bottom: -4, speed: 0.72, draw: () =>
      hills(980, 58, [[0, 34], [140, 20], [310, 38], [480, 24], [660, 38], [830, 22]], '#FFE4A6', '#FFF6DC')
      + hills(980, 58, [[0, 50], [200, 42], [470, 52], [760, 42]], '#F8CF7E')
      + at(92, 34, umbrella(), 0.82) + at(210, 40, starfish(), 0.8) + at(296, 44, gumdrop('#FF6A3C', '#CC3D13'), 0.85) + at(328, 46, gumdrop('#FFB81F', '#E08A00'), 0.6)
      + at(470, 36, umbrella('#12B5AE', '#FFF3C9'), 0.88) + at(560, 46, starfish('#FF5CA8'), 0.7) + at(655, 46, gumdrop('#2C93FF', '#0E62C9'), 0.8)
      + at(815, 34, umbrella('#8257FF', '#fff'), 0.84) + at(905, 46, gumdrop('#FF5CA8', '#CF2A79'), 0.72) },
    track: { w: 440, h: 46, bottom: -46, speed: 1, draw: () =>
      sleepers(440, 46, 22, { wood: '#8A4B2A', ballast: '#EBC27C', ballastDark: '#DDA95B', rail: '#6B5B8E', railLight: '#E9E2FF' }) },
    front: { w: 1500, h: 54, bottom: -50, speed: 1.55, draw: () =>
      at(210, 56, gumdrop('#35BF5C', '#17893B'), 1.5) + at(262, 58, gumdrop('#12B5AE', '#067C7C'), 1.05) + at(820, 58, gumdrop('#FF5CA8', '#CF2A79'), 1.35)
      + at(1290, 58, gumdrop('#8257FF', '#5A30D6'), 1.5) + at(1340, 58, gumdrop('#FFB81F', '#E08A00'), 1) },
  },
};

/** Things that cross the window. The inspector may ask about them later. */
export const SIGHTS = {
  'balloon-red': { draw: () => balloon('#FF4668', '#FFF3C9'), box: [-32, -88, 64, 90], scale: 0.9, y: 118 },
  'balloon-blue': { draw: () => balloon('#2C93FF', '#FFF3C9'), box: [-32, -88, 64, 90], scale: 0.9, y: 118 },
  'balloon-green': { draw: () => balloon('#35BF5C', '#FFF3C9'), box: [-32, -88, 64, 90], scale: 0.9, y: 118 },
  'balloon-yellow': { draw: () => balloon('#FFC531', '#FF8A3D'), box: [-32, -88, 64, 90], scale: 0.9, y: 118 },
};

export const PUFFS = [
  `<path d="M-13,6 C-21,6 -22,-5 -14,-7 C-15,-17 -1,-20 3,-12 C11,-16 20,-7 14,-1 C20,4 14,9 8,6 C4,11 -7,11 -13,6 Z" fill="#FFC2E0"/><path d="M-13,6 C-18,6 -20,2 -18,-2 C-14,4 -6,4 -2,0 C4,5 11,3 14,-1 C20,4 14,9 8,6 C4,11 -7,11 -13,6 Z" fill="#FF9ECF"/>`,
  `<path d="M-11,8 C-20,7 -19,-4 -12,-5 C-14,-14 -3,-19 2,-12 C8,-19 20,-13 16,-4 C22,2 15,10 8,7 C2,12 -6,12 -11,8 Z" fill="#FFD6EC"/><path d="M-11,8 C-17,7 -18,2 -16,-1 C-11,5 -4,4 0,1 C6,5 13,2 16,-4 C22,2 15,10 8,7 C2,12 -6,12 -11,8 Z" fill="#FFB0D8"/>`,
];

export const SPRINKLES = ['#FF4668', '#FFC531', '#35BF5C', '#2C93FF', '#8257FF', '#FF5CA8', '#12B5AE'];
export { INK };
