// Map of the first world: sugar islands joined by railway bridges. Coordinates are on a 390 px wide canvas.
import { at, boat, cloud, grandStation, gumdrop, house, INK, lighthouse, lollipop, mint, palm, starfish, umbrella } from './sprites.js';

export const WIDTH = 390;
export const HEIGHT = 2070;

/** Track from the first beach to the tunnel that leads to the next world. */
const TRACK = [[-40, 1912], [96, 1852], [236, 1800], [318, 1692], [214, 1598], [84, 1522], [104, 1384], [250, 1322], [320, 1200], [206, 1112], [80, 1012], [146, 878], [196, 706], [196, 470]];

/** Where the train stops: the twelve stations and, past the last one, the open line. */
export const STOPS = TRACK.slice(1);

const LANDS = [
  [[-60, 2140], [-60, 1800], [30, 1772], [130, 1790], [226, 1742], [300, 1762], [322, 1826], [276, 1886], [318, 1960], [296, 2050], [330, 2140]],
  [[258, 1700], [282, 1648], [350, 1626], [450, 1640], [450, 1752], [370, 1750], [296, 1744]],
  [[-60, 1668], [50, 1640], [160, 1664], [258, 1644], [278, 1590], [232, 1548], [168, 1522], [156, 1462], [178, 1398], [156, 1336], [90, 1322], [10, 1344], [-60, 1334]],
  [[202, 1336], [222, 1284], [268, 1258], [256, 1200], [280, 1140], [350, 1118], [450, 1140], [450, 1376], [350, 1390], [246, 1382]],
  [[-60, 1140], [50, 1112], [146, 1162], [236, 1156], [256, 1100], [206, 1062], [150, 1040], [152, 988], [214, 934], [226, 862], [172, 814], [82, 816], [16, 852], [-60, 862]],
  [[-60, 764], [30, 748], [120, 768], [226, 742], [326, 766], [450, 742], [450, -60], [-60, -60]],
];

const GREENS = [
  [[-60, 2140], [-60, 1826], [20, 1802], [70, 1812], [60, 1890], [120, 1936], [200, 1896], [244, 1956], [236, 2050], [262, 2140]],
  [[330, 1668], [380, 1650], [450, 1658], [450, 1730], [372, 1728]],
  [[-60, 1640], [30, 1612], [120, 1630], [150, 1600], [60, 1570], [30, 1510], [50, 1430], [40, 1372], [-60, 1362]],
  [[300, 1354], [290, 1300], [350, 1262], [370, 1180], [450, 1160], [450, 1356], [370, 1366]],
  [[-60, 1112], [30, 1086], [110, 1118], [130, 1090], [40, 1050], [20, 990], [80, 930], [90, 862], [30, 870], [-60, 886]],
  [[-60, 736], [40, 716], [120, 736], [160, 700], [150, 560], [240, 560], [236, 700], [290, 738], [450, 712], [450, -60], [-60, -60]],
];

function curve(points, closed) {
  const n = points.length;
  const out = [];
  const get = (i) => (closed ? points[(i + n) % n] : points[Math.max(0, Math.min(n - 1, i))]);
  for (let i = 0; i < (closed ? n : n - 1); i++) {
    const [p0, p1, p2, p3] = [get(i - 1), get(i), get(i + 1), get(i + 2)];
    for (let k = 0; k < 24; k++) {
      const t = k / 24;
      const f = (a, b, c, d) => 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
      out.push([f(p0[0], p1[0], p2[0], p3[0]), f(p0[1], p1[1], p2[1], p3[1])]);
    }
  }
  if (!closed) out.push(points[n - 1]);
  return out;
}

const path = (points, closed) => `M${points.map(([x, y]) => `${x.toFixed(1)},${y.toFixed(1)}`).join('L')}${closed ? 'Z' : ''}`;

function inside([x, y], polygon) {
  let hit = false;
  for (let i = 0, j = polygon.length - 1; i < polygon.length; j = i++) {
    const [xi, yi] = polygon[i];
    const [xj, yj] = polygon[j];
    if (yi > y !== yj > y && x < ((xj - xi) * (y - yi)) / (yj - yi) + xi) hit = !hit;
  }
  return hit;
}

/** Track sampled at equal distances, with its direction, so the train can run along it. */
export const track = (() => {
  const raw = curve(TRACK, false);
  const samples = [];
  let carry = 0;
  let total = 0;
  for (let i = 1; i < raw.length; i++) {
    const [ax, ay] = raw[i - 1];
    const [bx, by] = raw[i];
    const d = Math.hypot(bx - ax, by - ay);
    for (let s = carry; s < d; s += 4) samples.push({ x: ax + ((bx - ax) * s) / d, y: ay + ((by - ay) * s) / d, dx: (bx - ax) / d, dy: (by - ay) / d, at: total + s });
    carry = (Math.ceil((d - carry) / 4) * 4 + carry) - d;
    total += d;
  }
  const near = ([x, y]) => samples.reduce((best, p, i) => (Math.hypot(p.x - x, p.y - y) < Math.hypot(samples[best].x - x, samples[best].y - y) ? i : best), 0);
  return { samples, stops: STOPS.map(near) };
})();

const lands = LANDS.map((l) => curve(l, true));

const donut = (c) => `<circle r="13" fill="${c}"/><circle r="13" fill="none" stroke="#fff" stroke-width="2" opacity=".5"/><circle r="5" fill="#2CC3CF"/>
  ${[[-8, -4], [6, -8], [9, 3], [-3, 9], [2, -10], [-9, 4]].map(([x, y], i) => `<rect x="${x - 2}" y="${y - 0.8}" width="4" height="1.7" rx=".8" fill="${['#fff', '#FFC531', '#8257FF'][i % 3]}" transform="rotate(${i * 50} ${x} ${y})"/>`).join('')}`;

const PROPS = [
  // First beach
  [30, 1846, palm(), 0.9], [178, 1838, umbrella(), 0.72], [204, 1868, starfish(), 0.8], [40, 1950, house({ wall: '#FFC531', wallDark: '#E08A00', roof: '#12B5AE', roofDark: '#067C7C' }), 0.85],
  [120, 1956, gumdrop('#FF5CA8', '#CF2A79'), 0.9], [150, 1962, gumdrop('#8257FF', '#5A30D6'), 0.6], [214, 1954, lollipop('#2C93FF', 50, 16), 0.9], [278, 1802, palm({ stripe: '#8257FF' }), 0.72], [86, 2040, palm(), 0.9], [180, 2050, lollipop('#FF5CA8', 58, 18), 0.95], [268, 2010, umbrella('#8257FF', '#fff'), 0.8],
  // Right islet
  [372, 1700, palm(), 0.78], [350, 1734, gumdrop('#FFB81F', '#E08A00'), 0.6],
  // Big left island
  [26, 1610, house(), 0.86], [134, 1636, palm({ stripe: '#FFB81F' }), 0.74], [180, 1646, umbrella('#12B5AE', '#FFF3C9'), 0.66], [22, 1484, lollipop('#FF5CA8', 60, 18), 0.95], [44, 1496, lollipop('#35BF5C', 40, 13), 0.95],
  [152, 1498, palm(), 0.8], [30, 1398, palm({ stripe: '#8257FF' }), 0.84], [62, 1356, gumdrop('#FF6A3C', '#CC3D13'), 0.8], [18, 1540, gumdrop('#8257FF', '#5A30D6'), 0.8],
  // Right island
  [352, 1330, house({ wall: '#38C7D6', wallDark: '#1590A3', roof: '#FF5C7F', roofDark: '#C9284F' }), 0.88], [300, 1372, palm(), 0.76], [370, 1246, lollipop('#FF6A3C', 56, 17), 0.95], [372, 1160, palm({ stripe: '#FFB81F' }), 0.72],
  [280, 1256, starfish('#FF5CA8'), 0.8], [338, 1376, gumdrop('#35BF5C', '#17893B'), 0.75],
  // Left island with the lighthouse
  [34, 958, lighthouse(), 0.92], [30, 1080, house({ wall: '#FF8AB8', wallDark: '#E0558E', roof: '#2C93FF', roofDark: '#0E62C9' }), 0.82], [150, 1142, palm(), 0.74], [128, 1080, gumdrop('#FFB81F', '#E08A00'), 0.7],
  [194, 914, palm({ stripe: '#8257FF' }), 0.78], [84, 868, lollipop('#8257FF', 46, 15), 0.9],
  // Mainland
  [70, 712, house({ wall: '#FFC531', wallDark: '#E08A00', roof: '#8257FF', roofDark: '#5A30D6' }), 0.9], [330, 716, house(), 0.92], [26, 660, palm(), 0.9], [366, 640, palm({ stripe: '#8257FF' }), 0.9], [286, 742, gumdrop('#FF5CA8', '#CF2A79'), 0.8],
  [118, 744, gumdrop('#12B5AE', '#067C7C'), 0.75], [58, 560, lollipop('#FF5CA8', 60, 19), 1.05], [338, 548, lollipop('#2C93FF', 58, 18), 1.05], [94, 588, gumdrop('#FFB81F', '#E08A00'), 0.9], [304, 588, gumdrop('#8257FF', '#5A30D6'), 0.9],
  [30, 470, palm({ stripe: '#FFB81F' }), 0.9], [362, 456, palm(), 0.9], [110, 474, gumdrop('#FF6A3C', '#CC3D13'), 1], [286, 470, gumdrop('#35BF5C', '#17893B'), 1.1],
];

const WATER = [[330, 1560, boat(), 0.8], [70, 1236, boat('#FFB81F', '#E08A00'), 0.72], [322, 1010, boat('#8257FF', '#5A30D6'), 0.78], [352, 1880, donut('#FF9ECF'), 1], [32, 1722, donut('#FFB81F'), 0.9], [318, 880, donut('#FF9ECF'), 0.9], [176, 1244, donut('#8BE8A2'), 0.85]];
const WAVES = [[352, 1930, 40], [120, 1716, 36], [180, 1700, 26], [300, 1530, 44], [338, 1480, 34], [240, 1470, 40], [80, 1280, 40], [20, 1200, 30], [150, 1216, 34], [300, 1066, 40], [352, 940, 34], [276, 960, 28], [300, 820, 40], [40, 792, 30], [250, 1520, 30], [350, 1420, 36]];

function rails() {
  const { samples } = track;
  const side = (p, d) => [p.x - p.dy * d, p.y + p.dx * d];
  const line = (d) => path(samples.map((p) => side(p, d)), false);
  const wet = samples.map((p) => !lands.some((l) => inside([p.x, p.y], l)));
  const center = path(samples.map((p) => [p.x, p.y]), false);
  let deck = '';
  let piles = '';
  let run = [];
  samples.forEach((p, i) => {
    if (wet[i]) { run.push([p.x, p.y]); if (i % 6 === 0) { const [ax, ay] = side(p, 13); const [bx, by] = side(p, -13); for (const [x, y] of [[ax, ay], [bx, by]]) piles += `<ellipse cx="${x.toFixed(1)}" cy="${(y + 15).toFixed(1)}" rx="6" ry="2.6" fill="#fff" opacity=".55"/><rect x="${(x - 3).toFixed(1)}" y="${(y - 2).toFixed(1)}" width="6" height="17" rx="2" fill="#7A3F22"/>`; } }
    if ((!wet[i] || i === samples.length - 1) && run.length) { deck += path(run, false); run = []; }
  });
  let ties = '';
  for (let i = 0; i < samples.length; i += 3) {
    const [ax, ay] = side(samples[i], 9.5);
    const [bx, by] = side(samples[i], -9.5);
    ties += `M${ax.toFixed(1)},${ay.toFixed(1)}L${bx.toFixed(1)},${by.toFixed(1)}`;
  }
  return `<path d="${deck}" fill="none" stroke="${INK}" stroke-width="30" opacity=".16" transform="translate(5 17)"/>${piles}
    <path d="${center}" fill="none" stroke="#E2AE64" stroke-width="27" stroke-linecap="round" transform="translate(0 2)"/><path d="${center}" fill="none" stroke="#F3CF92" stroke-width="25" stroke-linecap="round"/>
    <path d="${deck}" fill="none" stroke="#9C5A30" stroke-width="30"/><path d="${deck}" fill="none" stroke="#C98544" stroke-width="26"/>
    <path d="${ties}" stroke="#8A4B2A" stroke-width="5" stroke-linecap="round"/>
    <path d="${line(6)}${line(-6)}" fill="none" stroke="#5B4A80" stroke-width="3.4"/><path d="${line(6)}${line(-6)}" fill="none" stroke="#DCD3F7" stroke-width="1.3" transform="translate(-.5 -.7)"/>`;
}

export function mapArt() {
  const shore = lands.map((l) => path(l, true)).join('');
  const greens = GREENS.map((l) => path(curve(l, true), true)).join('');
  const byDepth = [...PROPS].sort((a, b) => a[1] - b[1]);
  return `<defs><linearGradient id="sea" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#1FB4CB"/><stop offset=".6" stop-color="#2CC3CF"/><stop offset="1" stop-color="#4FD8D6"/></linearGradient></defs>
    <rect width="${WIDTH}" height="${HEIGHT}" fill="url(#sea)"/>
    <path d="${shore}" fill="none" stroke="#7DE9E3" stroke-width="58" stroke-linejoin="round" opacity=".45"/><path d="${shore}" fill="none" stroke="#A9F4EC" stroke-width="30" stroke-linejoin="round" opacity=".6"/>
    ${WAVES.map(([x, y, w]) => `<path d="M${x - w / 2},${y} q${w / 4},-5 ${w / 2},0 t${w / 2},0" fill="none" stroke="#fff" stroke-width="2.8" stroke-linecap="round" opacity=".55"/>`).join('')}
    ${WATER.map(([x, y, s, k]) => at(x, y, s, k)).join('')}
    <path d="${shore}" fill="#D98F4E" transform="translate(0 13)"/><path d="${shore}" fill="#F2B871" transform="translate(0 6)"/><path d="${shore}" fill="#FFE9BD" stroke="#FFF8E6" stroke-width="5" stroke-linejoin="round"/>
    <path d="${greens}" fill="#2FAF67" transform="translate(0 7)"/><path d="${greens}" fill="#6FDB88"/><path d="${greens}" fill="none" stroke="#A4F0B0" stroke-width="4" opacity=".7"/>
    ${rails()}
    ${byDepth.map(([x, y, s, k]) => at(x, y, s, k)).join('')}
    ${at(196, 676, grandStation(), 0.98)}
    ${[[40, 372, 1.5], [330, 384, 1.6], [190, 350, 1.9], [90, 300, 1.8], [310, 296, 1.9]].map(([x, y, k], i) => at(x, y, cloud({ shade: i % 2 ? '#FFD0E7' : '#FFE1F0' }), k)).join('')}
    <rect width="${WIDTH}" height="262" fill="#FFF4FA"/>
    ${[[20, 262, 1.7], [130, 270, 1.6], [250, 264, 1.8], [370, 270, 1.7]].map(([x, y, k]) => at(x, y, cloud({ base: '#FFF4FA', shade: '#FFD9EC' }), k)).join('')}
    ${at(330, 120, mint(17, '#FF9ECF', '#fff', 7, 0.8), 1)}${at(62, 176, mint(12, '#FFC531', '#fff', 7, 0.8), 1)}`;
}
