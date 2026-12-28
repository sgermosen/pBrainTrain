// Vector art for the whole game. Every sprite is an SVG fragment whose origin sits on the ground,
// at its base: y grows downwards, so everything above the ground has a negative y.
// The light always comes from the top left.

export const INK = '#2B1650';

export const BRAND = {
  grape: '#6C4DFF', grapeDark: '#4A2BC8', grapeLight: '#A08BFF', night: '#35197A',
  sun: '#FFC531', sunDark: '#F09410', sunLight: '#FFE795',
  cotton: '#FF9ECF', cottonDark: '#EE6DB0', cottonLight: '#FFD6EC',
  mint: '#FF4668',
};

/** Knowledge flavours: one colour and one emblem each. They paint wagons, chips and stations. */
export const FLAVORS = {
  ingenio:  { name: 'Ingenio',            base: '#8257FF', dark: '#5A30D6', light: '#B79EFF', icon: 'bolt' },
  palabras: { name: 'Palabras',           base: '#35BF5C', dark: '#17893B', light: '#8BE8A2', icon: 'letter' },
  ciencia:  { name: 'Ciencia',            base: '#12B5AE', dark: '#067C7C', light: '#77E6DD', icon: 'flask' },
  historia: { name: 'Historia',           base: '#D9812B', dark: '#A35410', light: '#FFC587', icon: 'hourglass' },
  mundo:    { name: 'Mundo',              base: '#2C93FF', dark: '#0E62C9', light: '#92CBFF', icon: 'globe' },
  musica:   { name: 'Música',             base: '#FF5CA8', dark: '#CF2A79', light: '#FFB0D5', icon: 'note' },
  deporte:  { name: 'Deporte',            base: '#FF6A3C', dark: '#CC3D13', light: '#FFB499', icon: 'ball' },
  pantalla: { name: 'Pantalla',           base: '#E8364F', dark: '#A81531', light: '#FF9AA8', icon: 'play' },
  sabor:    { name: 'Sabor',              base: '#FFB81F', dark: '#D07F00', light: '#FFE08A', icon: 'pop' },
  vista:    { name: 'Ojo de águila',      base: '#C44BEB', dark: '#8A1FB0', light: '#E9A8FF', icon: 'eye' },
};

const n1 = (n) => Math.round(n * 10) / 10;

/** Moves, scales, flips or rotates a sprite. */
export const at = (x, y, sprite, scale = 1, { flip = false, rotate = 0, opacity = 1 } = {}) =>
  `<g transform="translate(${n1(x)} ${n1(y)})${rotate ? ` rotate(${rotate})` : ''} scale(${flip ? -scale : scale} ${scale})"${opacity < 1 ? ` opacity="${opacity}"` : ''}>${sprite}</g>`;

/** Emblems on a 24x24 box centred on the origin, drawn with strokes in one colour. */
const ICONS = {
  bolt: '<path d="M2,-11 L-7,2 H-1 L-3,11 L7,-3 H1 Z" fill="currentColor" stroke="none"/>',
  letter: '<path d="M-7,9 L0,-9 L7,9 M-4.3,3 H4.3"/>',
  flask: '<path d="M-3,-9 H3 M-2,-9 V-2 L-8,7 Q-9,10 -6,10 H6 Q9,10 8,7 L2,-2 V-9"/><path d="M-5,4 H5 L7,8 H-7 Z" fill="currentColor" stroke="none"/>',
  hourglass: '<path d="M-6,-9 H6 M-6,9 H6 M-5,-9 C-5,-2 5,2 5,9 M5,-9 C5,-2 -5,2 -5,9"/><path d="M-4,8 Q0,2 4,8 Z" fill="currentColor" stroke="none"/>',
  globe: '<circle r="9"/><path d="M-9,0 H9 M0,-9 C-6,-4 -6,4 0,9 M0,-9 C6,-4 6,4 0,9"/>',
  note: '<path d="M-3,7 V-8 L8,-10 V4"/><ellipse cx="-6" cy="7" rx="3.6" ry="2.9" fill="currentColor" stroke="none"/><ellipse cx="5" cy="4.5" rx="3.6" ry="2.9" fill="currentColor" stroke="none"/>',
  ball: '<circle r="9"/><path d="M-5.6,-7 C-1.5,-3 -1.5,3 -5.6,7 M5.6,-7 C1.5,-3 1.5,3 5.6,7"/>',
  play: '<rect x="-9.5" y="-7.5" width="19" height="15" rx="3.5"/><path d="M-3,-4.2 L4.8,0 L-3,4.2 Z" fill="currentColor" stroke="none"/>',
  pop: '<path d="M-6,3 V-4 A6,6 0 0 1 6,-4 V3 Z"/><path d="M0,3 V10 M-2,-3 V0"/>',
  eye: '<path d="M-10,0 C-6,-7 6,-7 10,0 C6,7 -6,7 -10,0 Z"/><circle r="3.2" fill="currentColor" stroke="none"/>',
};

export const icon = (name, color = '#fff', width = 2.6) =>
  `<g color="${color}" fill="none" stroke="${color}" stroke-width="${width}" stroke-linecap="round" stroke-linejoin="round">${ICONS[name] || ICONS.bolt}</g>`;

/** Peppermint swirl: wheels, lollipops and station lights are all made of it. */
export function mint(r, a = BRAND.mint, b = '#FFFFFF', arms = 6, twist = 0.55) {
  let d = '';
  for (let i = 0; i < arms; i++) {
    const t0 = (i / arms) * Math.PI * 2;
    const t1 = t0 + Math.PI / arms;
    const p = (t, k) => `${n1(Math.cos(t) * r * k)},${n1(Math.sin(t) * r * k)}`;
    d += `M0,0Q${p(t0 - twist, 0.6)} ${p(t0, 1)}A${r},${r} 0 0 1 ${p(t1, 1)}Q${p(t1 - twist, 0.6)} 0,0Z`;
  }
  return `<circle r="${r}" fill="${b}"/><path d="${d}" fill="${a}"/>`;
}

export const wheel = (r) =>
  `<circle r="${r}" fill="${INK}"/>${mint(r - 2.2)}<circle r="${n1(r * 0.3)}" fill="${BRAND.sun}" stroke="${INK}" stroke-width="1.4"/>`;

/* ---------- Chispa, the driver: a cotton candy brain with a conductor cap ---------- */

export const BRAIN = 'M0,-24 C-5,-31 -18,-30 -21,-21 C-30,-20 -34,-10 -28,-3 C-33,5 -27,15 -18,15 C-14,22 -4,22 0,17 C4,22 14,22 18,15 C27,15 33,5 28,-3 C34,-10 30,-20 21,-21 C18,-30 5,-31 0,-24 Z';

const FACES = {
  happy: '<path d="M-7,7 Q0,14 7,7" fill="none"/>',
  joy: `<path d="M-8,5 Q0,18 8,5 Z" fill="#7A1440"/><path d="M-4,10.6 Q0,8 4,10.6 Q0,14 -4,10.6 Z" fill="#FF6F91" stroke="none"/>`,
  think: '<path d="M-4,9 Q1,6.5 6,9" fill="none"/>',
  oops: '<path d="M-6,11 Q0,5 6,11" fill="none"/>',
  wow: '<ellipse cx="0" cy="9" rx="4" ry="5" fill="#7A1440"/>',
};

export function chispaHead(mood = 'happy', cap = true) {
  const closed = mood === 'joy';
  const eyes = closed
    ? `<path d="M-15,-2 Q-10,-8 -5,-2 M5,-2 Q10,-8 15,-2" fill="none" stroke="${INK}" stroke-width="2.6" stroke-linecap="round"/>`
    : `<ellipse cx="-9.5" cy="-2" rx="6.2" ry="7.4" fill="#fff"/><ellipse cx="9.5" cy="-2" rx="6.2" ry="7.4" fill="#fff"/>
       <g class="pupils"><circle cx="${mood === 'think' ? -7 : -8.4}" cy="${mood === 'think' ? -5 : -1.4}" r="3.8" fill="${INK}"/><circle cx="${mood === 'think' ? 12 : 10.4}" cy="${mood === 'think' ? -5 : -1.4}" r="3.8" fill="${INK}"/>
       <circle cx="-9.8" cy="-3.4" r="1.4" fill="#fff"/><circle cx="9" cy="-3.4" r="1.4" fill="#fff"/></g>`;
  const brows = mood === 'oops'
    ? `<path d="M-15,-11 Q-10,-14 -5,-11.5 M15,-11 Q10,-14 5,-11.5" fill="none" stroke="${BRAND.cottonDark}" stroke-width="2.4" stroke-linecap="round" transform="rotate(0)"/>` : '';
  const hat = cap ? `<g transform="translate(0 -21)">
      <path d="M-19,1 C-22,-17 22,-17 19,1 Z" fill="${BRAND.grape}"/>
      <path d="M6,-12 C16,-11 20,-6 19,1 H10 C11,-5 9,-9 6,-12 Z" fill="${BRAND.grapeDark}"/>
      <path d="M-15,-4 C-14,-9 -9,-11.5 -4,-12" fill="none" stroke="${BRAND.grapeLight}" stroke-width="2.4" stroke-linecap="round"/>
      <rect x="-20" y="-2" width="40" height="6.4" rx="3.2" fill="${BRAND.sun}"/>
      <path d="M-15,4 C-9,9.5 9,9.5 15,4 Z" fill="${INK}"/>
      <path d="M1.4,-11 L-3.6,-4.6 H-0.6 L-1.8,-0.4 L3.6,-6.6 H0.6 Z" fill="${BRAND.sunLight}"/>
    </g>` : '';
  return `<path d="${BRAIN}" fill="${BRAND.cotton}"/>
    <path d="M28,-3 C34,-10 30,-20 21,-21 C25,-13 24,4 10,10 C2,14 -10,14 -20,11 C-20,13 -19,14 -18,15 C-14,22 -4,22 0,17 C4,22 14,22 18,15 C27,15 33,5 28,-3 Z" fill="${BRAND.cottonDark}" opacity=".55"/>
    <path d="M-23,-14 C-20,-18 -16,-18 -13,-15 M-28,-3 C-25,-5 -21,-4 -20,-1 M23,-13 C20,-17 16,-17 14,-14 M28,-3 C25,-5 22,-4 21,-1 M-17,14 C-17,11 -14,9 -11,10 M17,14 C17,11 14,9 11,10" fill="none" stroke="${BRAND.cottonDark}" stroke-width="2.3" stroke-linecap="round"/>
    <path d="M-20,-18 C-17,-25 -10,-27 -5,-25" fill="none" stroke="${BRAND.cottonLight}" stroke-width="3" stroke-linecap="round"/>
    <ellipse cx="-18" cy="5.5" rx="4" ry="2.6" fill="#FF5C93" opacity=".55"/><ellipse cx="18" cy="5.5" rx="4" ry="2.6" fill="#FF5C93" opacity=".55"/>
    ${eyes}${brows}<g stroke="${INK}" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round">${FACES[mood] || FACES.happy}</g>${hat}`;
}

/** Full body, standing on the ground. */
export function chispa(mood = 'happy') {
  const up = mood === 'joy' || mood === 'wow';
  const arms = up
    ? 'M-20,-38 C-30,-42 -34,-52 -33,-60 M20,-38 C30,-42 34,-52 33,-60'
    : mood === 'think' ? 'M-20,-36 C-29,-32 -31,-26 -28,-20 M20,-36 C28,-30 24,-26 15,-31'
      : 'M-20,-36 C-29,-32 -31,-26 -28,-20 M20,-36 C29,-32 31,-26 28,-20';
  const hands = up ? [[-33, -62], [33, -62]] : mood === 'think' ? [[-28, -18], [13, -31]] : [[-28, -18], [28, -18]];
  return `<ellipse cx="0" cy="0" rx="22" ry="4" fill="${INK}" opacity=".18"/>
    <path d="M-8,-20 V-5 M8,-20 V-5" stroke="${BRAND.cottonDark}" stroke-width="5" stroke-linecap="round"/>
    <path d="M-15,-1 C-15,-7 -4,-7 -4,-1 Z M15,-1 C15,-7 4,-7 4,-1 Z" fill="${BRAND.night}"/>
    <path d="${arms}" fill="none" stroke="${BRAND.cottonDark}" stroke-width="5" stroke-linecap="round"/>
    ${hands.map(([x, y]) => `<circle cx="${x}" cy="${y}" r="5" fill="#fff"/>`).join('')}
    <g transform="translate(0 -38)">${chispaHead(mood)}</g>`;
}

/* ---------- Don Soleno, the ticket inspector: a Hispaniolan solenodon ---------- */

export function soleno(mood = 'ask') {
  const fur = '#C07A45';
  const furDark = '#8E5027';
  const skin = '#F4B8A4';
  const happy = mood === 'happy';
  return `<ellipse cx="0" cy="0" rx="32" ry="5" fill="${INK}" opacity=".18"/>
    <path d="M-20,-9 C-42,-4 -52,-20 -44,-36" fill="none" stroke="#E5A08E" stroke-width="5.5" stroke-linecap="round"/>
    <path d="M-14,-1 C-14,-8 2,-8 2,-1 Z M6,-1 C6,-8 23,-8 23,-1 Z" fill="${INK}"/>
    <path d="M-25,-4 C-31,-26 -23,-47 -3,-47 C18,-47 28,-28 25,-4 Z" fill="${BRAND.night}"/><path d="M8,-45 C22,-40 28,-24 25,-4 H13 C18,-20 17,-34 8,-45 Z" fill="${INK}" opacity=".5"/>
    <path d="M-24,-15 H26" stroke="${BRAND.sun}" stroke-width="3.4"/><rect x="5" y="-19" width="9" height="8" rx="2" fill="${BRAND.sun}"/><circle cx="9" cy="-28" r="2.3" fill="${BRAND.sun}"/><circle cx="7" cy="-37" r="2.3" fill="${BRAND.sun}"/>
    <ellipse cx="-15" cy="-76" rx="10" ry="11" fill="${furDark}"/><ellipse cx="-14" cy="-75" rx="6" ry="7" fill="${skin}"/>
    <path d="M-24,-59 C-26,-78 -10,-88 5,-83 C17,-79 24,-73 34,-71 C43,-69 50,-72 56,-70 C61,-68 60,-62 55,-60 C43,-56 32,-52 23,-46 C9,-38 -22,-40 -24,-59 Z" fill="${fur}"/>
    <path d="M-24,-59 C-22,-46 0,-42 14,-47 C28,-52 42,-60 57,-62 C57,-61 56,-60 55,-60 C43,-56 32,-52 23,-46 C9,-38 -22,-40 -24,-59 Z" fill="${furDark}" opacity=".55"/>
    <path d="M30,-70.5 C40,-68 50,-72 56,-70 C61,-68 60,-62 55,-60 C46,-57 38,-55 31,-51 C27,-57 27,-65 30,-70.5 Z" fill="${skin}"/>
    <ellipse cx="57" cy="-66" rx="5.2" ry="4.6" fill="#E8567C"/><ellipse cx="55.6" cy="-67.6" rx="1.6" ry="1.1" fill="#fff" opacity=".8"/>
    <path d="M43,-63 L62,-55 M42,-61.5 L58,-49 M44,-65 L64,-60" stroke="#fff" stroke-width="1.3" stroke-linecap="round" opacity=".9"/>
    <path d="M10,-49 C15,-59 31,-59 38,-49 C31,-51 29,-44 21,-43 C13,-41 8,-43 10,-49 Z" fill="#fff"/><path d="M12,-46 C18,-44 27,-46 33,-51 C30,-48 28,-44 21,-43 C15,-41.5 11,-43 12,-46 Z" fill="#E3DBF0"/>
    <circle cx="13" cy="-67" r="8" fill="#fff" stroke="${BRAND.sun}" stroke-width="2.6"/><path d="M5,-68 C-4,-70 -10,-70 -16,-67" fill="none" stroke="${BRAND.sun}" stroke-width="1.8"/>
    ${happy ? `<path d="M8.5,-65.5 Q13,-71 17.5,-65.5" fill="none" stroke="${INK}" stroke-width="2.6" stroke-linecap="round"/>` : `<circle cx="15" cy="-66.5" r="3.7" fill="${INK}"/><circle cx="13.7" cy="-68" r="1.3" fill="#fff"/>`}
    <path d="${happy ? 'M6,-79 Q13,-83 20,-77' : 'M5,-77 Q12,-83 21,-79'}" fill="none" stroke="#fff" stroke-width="3.4" stroke-linecap="round"/>
    <g transform="translate(-3 -82) rotate(-7)"><path d="M-19,2 C-23,-14 21,-16 20,0 Z" fill="${BRAND.night}"/><path d="M7,-12 C17,-11 20,-6 20,0 H11 C12,-5 11,-9 7,-12 Z" fill="${INK}" opacity=".5"/><rect x="-20" y="-2.5" width="40" height="6.4" rx="3.2" fill="${BRAND.mint}"/><path d="M8,3.5 C16,1 27,3 30,8 C22,9.5 12,8 8,3.5 Z" fill="${INK}"/><rect x="-5" y="-10" width="11" height="5.5" rx="1.8" fill="${BRAND.sun}"/></g>
    <path d="M10,-33 C20,-35 28,-30 34,-24" fill="none" stroke="${BRAND.night}" stroke-width="9" stroke-linecap="round"/><circle cx="36" cy="-22.5" r="5" fill="${skin}"/>
    <g transform="translate(41 -25) rotate(${happy ? -24 : 0})"><rect x="-3" y="-11" width="21" height="13" rx="2.5" fill="${BRAND.mint}"/><path d="M12,-11 V2" stroke="#fff" stroke-width="1.3" stroke-dasharray="1.8 1.8"/><path d="M0,-7 H8 M0,-3 H6" stroke="#fff" stroke-width="1.8" stroke-linecap="round"/></g>`;
}

/* ---------- The train ---------- */

export const LOCO = { width: 116, height: 84, wheels: [[24, -12, 12], [54, -12, 12], [82, -8.5, 8.5]], stack: [76, -76], tail: 2 };

/** Colours a player can buy for the train. The first one is the brand. */
export const PAINT = {
  uva:    { grape: BRAND.grape, grapeDark: BRAND.grapeDark, grapeLight: BRAND.grapeLight, night: BRAND.night },
  fresa:  { grape: '#FF4F86', grapeDark: '#CB2560', grapeLight: '#FF9DBD', night: '#7A1240' },
  menta:  { grape: '#17B890', grapeDark: '#0B8468', grapeLight: '#86EBCF', night: '#064C3F' },
  mango:  { grape: '#FF7A2F', grapeDark: '#CC4E0C', grapeLight: '#FFB98A', night: '#7A2A05' },
  cielo:  { grape: '#2C93FF', grapeDark: '#1463C6', grapeLight: '#94CBFF', night: '#0B3A7C' },
  noche:  { grape: '#4A3A78', grapeDark: '#2F2356', grapeLight: '#8F7CC9', night: '#1A1038' },
  dorada: { grape: '#F7B500', grapeDark: '#C07A00', grapeLight: '#FFE694', night: '#6A3B00', sun: '#6C4DFF', sunDark: '#4A2BC8', sunLight: '#C9BCFF' },
};

export function locoBody(mood = 'happy', paint = 'uva') {
  const g = { ...BRAND, ...PAINT[paint] };
  return `<rect x="4" y="-21" width="94" height="9" rx="3" fill="${INK}"/>
    <path d="M93,-20 H100 L115,-3 Q115.5,0 112,0 H92 Z" fill="${g.sunDark}"/>
    <path d="M97,-17 L106,-2 M93,-13 L98,-2 M101,-17 L112,-3" stroke="${g.sunLight}" stroke-width="2.2" stroke-linecap="round"/>
    <path d="M71,-46 L70,-60 L63,-71 H89 L82,-60 L81,-46 Z" fill="${g.night}"/>
    <path d="M66,-69 L72,-60 L73,-47" fill="none" stroke="${g.grape}" stroke-width="2.6" stroke-linecap="round"/>
    <rect x="60" y="-77" width="32" height="8" rx="4" fill="${g.sun}"/><rect x="63" y="-75.5" width="16" height="2.6" rx="1.3" fill="${g.sunLight}"/>
    <path d="M48,-46 C48,-60 66,-60 66,-46 Z" fill="${g.sun}"/><path d="M58,-56.5 C64,-55.5 66,-51 66,-46 H59 C60.5,-50 60,-54 58,-56.5 Z" fill="${g.sunDark}"/>
    <path d="M51.5,-49 C52,-52 53.5,-54 55.5,-54.5" fill="none" stroke="${g.sunLight}" stroke-width="2.2" stroke-linecap="round"/>
    <rect x="34" y="-49" width="58" height="33" rx="9" fill="${g.grape}"/>
    <path d="M34,-27 H92 V-25 C92,-20 88,-16 83,-16 H34 Z" fill="${g.grapeDark}"/>
    <rect x="42" y="-45.5" width="40" height="5.5" rx="2.75" fill="${g.grapeLight}"/>
    <rect x="51" y="-49" width="4.5" height="33" fill="${g.sun}"/><rect x="69" y="-49" width="4.5" height="33" fill="${g.sun}"/>
    <rect x="85" y="-52" width="12" height="38" rx="6" fill="${g.night}"/><rect x="87" y="-48" width="3" height="20" rx="1.5" fill="${g.grape}"/>
    <circle cx="99" cy="-37" r="7" fill="${g.sunDark}"/><circle cx="100" cy="-37" r="4.6" fill="#FFFBE0"/>
    <path d="M7,-60 H41 V-17 H12 Q7,-17 7,-22 Z" fill="${g.grapeDark}"/>
    <path d="M7,-60 H16 V-17 H12 Q7,-17 7,-22 Z" fill="${g.grape}"/>
    <rect x="12" y="-58" width="24" height="21" rx="5" fill="#FFF6CE"/>
    <clipPath id="cabw"><path d="M12,-70 H36 V-42 Q36,-37 31,-37 H17 Q12,-37 12,-42 Z"/></clipPath>
    <g clip-path="url(#cabw)"><g transform="translate(25 -44) scale(.36)">${chispaHead(mood)}</g></g>
    <rect x="12" y="-58" width="24" height="21" rx="5" fill="none" stroke="${g.sun}" stroke-width="2.6"/>
    <path d="M1,-60 C2,-70 12,-73 24,-73 C36,-73 46,-70 47,-60 Z" fill="${g.sun}"/>
    <path d="M30,-72.7 C40,-71.5 46,-68 47,-60 H36 C37,-65 35,-70 30,-72.7 Z" fill="${g.sunDark}"/>
    <path d="M8,-65 C11,-68 16,-69.5 21,-69.8" fill="none" stroke="${g.sunLight}" stroke-width="2.6" stroke-linecap="round"/>
    <path d="M22,-31 L17,-24 H20.5 L19,-19 L25,-26.5 H21.5 L23.5,-31 Z" fill="${g.sun}"/>`;
}

const rod = (angle) => {
  const x = n1(Math.cos(angle) * 6);
  const y = n1(Math.sin(angle) * 6);
  return `<rect x="${n1(22 + x)}" y="${n1(-14 + y)}" width="34" height="4" rx="2" fill="${BRAND.sunLight}" stroke="${INK}" stroke-width="1.2"/>`;
};

export const loco = (mood, paint) =>
  `${locoBody(mood, paint)}${LOCO.wheels.map(([x, y, r]) => at(x, y, wheel(r))).join('')}${rod(0.6)}`;

export const WAGON = { width: 52, height: 52, wheels: [[13, -6.5, 6.5], [39, -6.5, 6.5]] };

const CARGO = [[11, -38, 7], [24, -42, 8.5], [37, -39, 7.5], [17, -46, 5.5], [31, -47, 6]];

export function wagonBody(flavor, { unknown = false } = {}) {
  const f = FLAVORS[flavor] || FLAVORS.ingenio;
  const sweet = [f.light, f.base, f.light, '#fff', f.base];
  const cargo = unknown ? '' : CARGO.map(([x, y, r], i) =>
    `<circle cx="${x}" cy="${y}" r="${r}" fill="${sweet[i]}"/><path d="M${n1(x - r * 0.5)},${n1(y - r * 0.2)} Q${n1(x - r * 0.4)},${n1(y - r * 0.7)} ${n1(x + r * 0.1)},${n1(y - r * 0.62)}" fill="none" stroke="#fff" stroke-width="1.6" stroke-linecap="round" opacity=".85"/>`).join('');
  return `${cargo}
    <rect x="48" y="-13" width="9" height="3.6" rx="1.8" fill="${INK}"/>
    <path d="M4,-34 H48 V-15 Q48,-9 42,-9 H10 Q4,-9 4,-15 Z" fill="${f.base}"/>
    <path d="M4,-18 H48 V-15 Q48,-9 42,-9 H10 Q4,-9 4,-15 Z" fill="${f.dark}"/>
    <rect x="1" y="-38" width="50" height="7.5" rx="3.75" fill="${f.light}"/><rect x="4" y="-36.6" width="24" height="2.2" rx="1.1" fill="#fff" opacity=".7"/>
    <g transform="translate(26 -21.5) scale(.62)">${unknown
    ? '<path d="M-5,-6 C-5,-13 7,-13 6,-5 C6,0 0,0 0,5 M0,10 V10.2" fill="none" stroke="#fff" stroke-width="4" stroke-linecap="round"/>'
    : icon(f.icon, '#fff', 3)}</g>
    <rect x="5" y="-11.5" width="42" height="3.8" rx="1.9" fill="${INK}"/>`;
}

export const wagon = (flavor, options) =>
  `${wagonBody(flavor, options)}${WAGON.wheels.map(([x, y, r]) => at(x, y, wheel(r))).join('')}`;

/* ---------- Scenery ---------- */

const FROND = 'M0,0 C10,-17 34,-21 52,1 C38,-5 18,-4 0,0 Z';
const FROND_SHADE = 'M0,0 C18,-4 38,-5 52,1 C36,0 16,7 0,0 Z';

/** Palm with a candy cane trunk. */
export function palm({ stripe = '#FF5C7F', leaf = '#1FB573', leafDark = '#0C8456', nut = '#8A4B2A' } = {}) {
  const fronds = [[-168, 0.86], [-128, 0.8], [-92, 0.66], [-52, 0.82], [-14, 1], [24, 0.78], [156, 0.74]];
  return `<ellipse cx="2" cy="0" rx="17" ry="4" fill="${INK}" opacity=".13"/>
    <path d="M0,0 C-3,-26 3,-54 16,-80" fill="none" stroke="#FFFDF8" stroke-width="10.5"/>
    <path d="M0,0 C-3,-26 3,-54 16,-80" fill="none" stroke="${stripe}" stroke-width="10.5" stroke-dasharray="7 7.5"/>
    <path d="M4.2,-1 C1.5,-26 7,-53 19,-77" fill="none" stroke="${INK}" stroke-width="3" opacity=".16"/>
    <g transform="translate(16 -80)">
      ${fronds.map(([a, s]) => `<g transform="rotate(${a}) scale(${s} ${Math.abs(a) > 90 ? -s : s})"><path d="${FROND}" fill="${leaf}"/><path d="${FROND_SHADE}" fill="${leafDark}"/></g>`).join('')}
      <circle cx="-4" cy="4" r="5.6" fill="${nut}"/><circle cx="6" cy="5" r="5.6" fill="${nut}"/><circle cx="1" cy="8" r="5.2" fill="${nut}"/>
      <circle cx="-5.6" cy="2.3" r="1.6" fill="#fff" opacity=".6"/><circle cx="4.3" cy="3.3" r="1.6" fill="#fff" opacity=".6"/>
    </g>`;
}

/** Lollipop tree. */
export const lollipop = (color = '#FF5CA8', height = 58, r = 19) =>
  `<ellipse cx="0" cy="0" rx="10" ry="3" fill="${INK}" opacity=".13"/>
   <rect x="-2.6" y="${-height}" width="5.2" height="${height}" rx="2.6" fill="#fff"/><rect x="0.4" y="${-height}" width="2.2" height="${height}" fill="${INK}" opacity=".12"/>
   <g transform="translate(0 ${-height})">${mint(r, color, '#FFF6FA', 7, 0.8)}<circle r="${r}" fill="none" stroke="${color}" stroke-width="3"/>
   <path d="M${n1(-r * 0.62)},${n1(-r * 0.2)} Q${n1(-r * 0.55)},${n1(-r * 0.68)} ${n1(-r * 0.05)},${n1(-r * 0.7)}" fill="none" stroke="#fff" stroke-width="3.4" stroke-linecap="round" opacity=".9"/></g>`;

/** Sugar coated gumdrop bush. */
export function gumdrop(color = '#35BF5C', dark = '#17893B', s = 1) {
  const sugar = [[-9, -8], [-3, -15], [5, -12], [0, -5], [9, -6], [-6, -3], [4, -18]];
  return `<g transform="scale(${s})"><path d="M-17,0 C-17,-29 17,-29 17,0 Z" fill="${color}"/>
    <path d="M6,-20.5 C14,-17 17,-9 17,0 H7 C11,-8 10,-15 6,-20.5 Z" fill="${dark}" opacity=".7"/>
    ${sugar.map(([x, y]) => `<circle cx="${x}" cy="${y}" r="1.1" fill="#fff" opacity=".85"/>`).join('')}
    <path d="M-11,-9 Q-9,-17 -3,-19" fill="none" stroke="#fff" stroke-width="2.8" stroke-linecap="round" opacity=".55"/></g>`;
}

/** Caribbean wooden house with an icing roof. */
export function house({ wall = '#FF8A5C', wallDark = '#E0602F', roof = '#7B3FF2', roofDark = '#5423BE', door = '#FFF3C9' } = {}) {
  const planks = [8, 16, 24, 32, 40, 48].map((x) => `M${x - 28},-34 V0`).join(' ');
  const drip = 'M-34,-34 H34 V-30 C34,-26 29,-26 28.5,-30 C28,-24 21,-24 20.5,-30 C20,-26.5 14,-26.5 13.5,-30 C13,-23 6,-23 5.5,-30 C5,-26.5 -1,-26.5 -1.5,-30 C-2,-24 -9,-24 -9.5,-30 C-10,-26.5 -16,-26.5 -16.5,-30 C-17,-23 -24,-23 -24.5,-30 C-25,-26 -34,-26 -34,-30 Z';
  return `<ellipse cx="3" cy="0" rx="35" ry="4" fill="${INK}" opacity=".13"/>
    <rect x="-28" y="-36" width="56" height="36" fill="${wall}"/><rect x="12" y="-36" width="16" height="36" fill="${wallDark}" opacity=".45"/>
    <path d="${planks}" stroke="${wallDark}" stroke-width="1" opacity=".45"/>
    <path d="M-7,0 V-19 C-7,-26 7,-26 7,-19 V0 Z" fill="${door}"/><path d="M0,-24 C5,-24 7,-22 7,-19 V0 H0 Z" fill="#F2C56B" opacity=".7"/><circle cx="4" cy="-10" r="1.3" fill="${INK}"/>
    <rect x="-24" y="-22" width="12" height="12" rx="2" fill="#BFF3FF"/><path d="M-18,-22 V-10 M-24,-16 H-12" stroke="#fff" stroke-width="1.6"/>
    <rect x="12" y="-22" width="12" height="12" rx="2" fill="#8FDDF2"/><path d="M18,-22 V-10 M12,-16 H24" stroke="#fff" stroke-width="1.6"/>
    <path d="M-36,-33 L-14,-60 H14 L36,-33 Z" fill="${roof}"/><path d="M14,-60 L36,-33 H8 L4,-60 Z" fill="${roofDark}" opacity=".65"/>
    <path d="M-27,-39 L-12,-56 M-15,-39 L-5,-56" stroke="#fff" stroke-width="1.8" opacity=".35" stroke-linecap="round"/>
    <path d="${drip}" fill="#fff"/><rect x="-16" y="-63" width="32" height="5" rx="2.5" fill="#fff"/>`;
}

/** Cotton candy cloud. */
export function cloud({ base = '#FFFFFF', shade = '#FFD9EC' } = {}) {
  return `<g><path d="M-44,0 C-58,0 -60,-19 -45,-21 C-46,-38 -23,-43 -17,-31 C-10,-49 19,-47 21,-28 C34,-36 51,-24 43,-13 C54,-11 52,0 42,0 Z" fill="${base}"/>
    <path d="M-44,0 C-54,0 -58,-9 -53,-15 C-50,-6 -36,-5 -29,-10 C-20,-2 -2,-3 6,-10 C16,-3 32,-5 45,-13 C54,-10 51,0 42,0 Z" fill="${shade}"/></g>`;
}

export const boat = (sail = '#FF5C7F', sailDark = '#D92F57') =>
  `<path d="M-2,-6 V-42" stroke="#8A4B2A" stroke-width="2.4"/><path d="M1,-42 C18,-30 22,-18 21,-9 H1 Z" fill="${sail}"/><path d="M1,-24 C10,-23 17,-20 20.5,-16 L21,-9 H1 Z" fill="${sailDark}" opacity=".7"/>
   <path d="M-5,-38 C-16,-26 -19,-17 -18,-9 H-5 Z" fill="#fff"/>
   <path d="M-24,-7 H26 C24,2 17,6 9,6 H-9 C-17,6 -22,1 -24,-7 Z" fill="#FFF3D9"/><path d="M-22.5,-2 H25 C22.5,3.5 16,6 9,6 H-9 C-16,6 -20,3 -22.5,-2 Z" fill="${INK}" opacity=".25"/>`;

export const umbrella = (a = '#FF5C7F', b = '#fff') =>
  `<ellipse cx="4" cy="0" rx="20" ry="4" fill="${INK}" opacity=".12"/><path d="M0,0 V-38" stroke="#FFF7E6" stroke-width="3"/>
   <path d="M-26,-30 C-24,-52 24,-52 26,-30 C20,-34 14,-34 9,-30 C5,-34 -5,-34 -9,-30 C-14,-34 -20,-34 -26,-30 Z" fill="${a}"/>
   <path d="M-9,-30 C-8,-44 -3,-47 0,-47 C3,-47 8,-44 9,-30 C5,-34 -5,-34 -9,-30 Z" fill="${b}"/>`;

export const starfish = (c = '#FF8A3D') =>
  `<path d="M0,-9 C2,-4 4,-3 9,-3 C5,0 4,2 6,8 C2,5 -2,5 -6,8 C-4,2 -5,0 -9,-3 C-4,-3 -2,-4 0,-9 Z" fill="${c}" stroke="${c}" stroke-width="2" stroke-linejoin="round"/><circle cx="-2" cy="-1" r=".9" fill="#fff"/><circle cx="2" cy="-1" r=".9" fill="#fff"/><circle cx="0" cy="2" r=".9" fill="#fff"/>`;

/** Hot air balloon: one of the things worth noticing through the window. */
export const balloon = (a = '#FF5C7F', b = '#FFF3C9') =>
  `<path d="M-7,-14 L-13,-34 M7,-14 L13,-34" stroke="#8A4B2A" stroke-width="1.4"/><rect x="-7" y="-14" width="14" height="10" rx="2.5" fill="#C98544"/><rect x="-7" y="-14" width="14" height="3" rx="1.5" fill="#8A4B2A"/>
   <path d="M-13,-32 C-32,-46 -30,-84 0,-84 C30,-84 32,-46 13,-32 Z" fill="${a}"/><path d="M-6,-32 C-15,-48 -13,-82 0,-84 C13,-82 15,-48 6,-32 Z" fill="${b}"/>
   <path d="M13,-32 C32,-46 30,-80 6,-83.6 C22,-74 22,-46 8,-32 Z" fill="${INK}" opacity=".14"/><path d="M-19,-60 C-18,-69 -14,-75 -8,-78" fill="none" stroke="#fff" stroke-width="3" stroke-linecap="round" opacity=".7"/>`;

export const gull = () =>
  `<path d="M-12,-4 C-8,-10 -3,-9 0,-4 C3,-9 8,-10 12,-4" fill="none" stroke="#fff" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"/>`;

export const star = (fill = BRAND.sun, edge = BRAND.sunDark) =>
  `<path d="M0,-13 C1.6,-13 2.4,-11.8 3.6,-8.8 C4.6,-6.2 5,-5.6 8,-5.2 C12,-4.7 13.8,-4.3 13.8,-2.6 C13.8,-1.3 12.6,-.2 10,2 C7.8,3.9 7.6,4.4 8.2,7.3 C9,11 9.1,12.8 7.4,13.3 C6.2,13.7 4.6,12.7 2.2,11.3 C.4,10.3 -.4,10.3 -2.2,11.3 C-4.6,12.7 -6.2,13.7 -7.4,13.3 C-9.1,12.8 -9,11 -8.2,7.3 C-7.6,4.4 -7.8,3.9 -10,2 C-12.6,-.2 -13.8,-1.3 -13.8,-2.6 C-13.8,-4.3 -12,-4.7 -8,-5.2 C-5,-5.6 -4.6,-6.2 -3.6,-8.8 C-2.4,-11.8 -1.6,-13 0,-13 Z" fill="${fill}" stroke="${edge}" stroke-width="2.2" stroke-linejoin="round"/>
   <path d="M-7.5,-3 C-5,-3.4 -3.2,-4.3 -2.2,-7.4" fill="none" stroke="#fff" stroke-width="2.2" stroke-linecap="round" opacity=".75"/>`;

export const coin = () =>
  `<circle r="11" fill="${BRAND.sunDark}"/><circle cy="-1.3" r="10.3" fill="${BRAND.sun}"/><circle cy="-1.3" r="7.3" fill="none" stroke="${BRAND.sunDark}" stroke-width="1.6" opacity=".7"/><path d="M1.5,-7 L-3.6,-.4 H-.4 L-1.6,4.4 L3.8,-2.4 H.6 Z" fill="${BRAND.sunDark}"/>`;

/** A video that the player may choose to watch. */
export const clip = () => `<rect x="-13" y="-10" width="26" height="20" rx="5.5" fill="${BRAND.grape}"/><path d="M-3.4,-4.8 L5,0 L-3.4,4.8 Z" fill="#fff" stroke="#fff" stroke-width="2.4" stroke-linejoin="round"/>`;

/** A ticket for a ride that somebody sent. */
export const ticket = (c = BRAND.mint, d = '#C91F43') =>
  `<g transform="rotate(-12)"><path d="M-13,-8.5 H13 Q14.5,-8.5 14.5,-7 V-3.2 A3.2,3.2 0 0 0 14.5,3.2 V7 Q14.5,8.5 13,8.5 H-13 Q-14.5,8.5 -14.5,7 V3.2 A3.2,3.2 0 0 0 -14.5,-3.2 V-7 Q-14.5,-8.5 -13,-8.5 Z" fill="${c}"/>
   <path d="M-14.5,5 V7 Q-14.5,8.5 -13,8.5 H13 Q14.5,8.5 14.5,7 V5 Z" fill="${d}"/><path d="M6,-8 V8" stroke="#fff" stroke-width="1.5" stroke-dasharray="2.2 2.2"/><path d="M-10,-2.5 H1 M-10,2 H-3" stroke="#fff" stroke-width="2.2" stroke-linecap="round"/></g>`;

export const flame = () =>
  `<path d="M1,-13 C3,-7 10,-4 9.5,4 C9,10 4.5,13 0,13 C-5,13 -9.5,9.5 -9.5,4 C-9.5,0 -7,-2 -6,-5 C-4,-4 -3,-2.5 -3,-1 C0,-4 1.5,-8 1,-13 Z" fill="#FF7A2F"/><path d="M.5,0 C2,3 5,4.5 4.5,8 C4.2,11 2,12.5 0,12.5 C-2.5,12.5 -4.5,10.8 -4.5,8 C-4.5,5 -.5,4 .5,0 Z" fill="${BRAND.sun}"/>`;

/* ---------- Landmarks ---------- */

export const lighthouse = () =>
  `<ellipse cx="3" cy="0" rx="26" ry="5" fill="${INK}" opacity=".13"/><path d="M-16,0 L-10,-78 H10 L16,0 Z" fill="#fff"/>
   <path d="M-14.8,-15 L-13.3,-35 H13.3 L14.8,-15 Z M-12.1,-51 L-10.6,-70 H10.6 L12.1,-51 Z" fill="#FF4668"/><path d="M3,-78 H10 L16,0 H6 Z" fill="${INK}" opacity=".13"/>
   <rect x="-14" y="-83" width="28" height="6" rx="3" fill="${INK}"/><rect x="-8" y="-97" width="16" height="14" fill="#FFF3B0"/><path d="M-8,-97 V-83 M0,-97 V-83 M8,-97 V-83" stroke="${INK}" stroke-width="1.8"/>
   <path d="M-12,-96 C-8,-110 8,-110 12,-96 Z" fill="#7B3FF2"/><circle cx="0" cy="-109" r="3" fill="${BRAND.sun}"/>`;

/** End of the world: a station hall with a clock, an arch and icing. */
export function grandStation({ wall = '#FFE3B3', wallDark = '#F2B45E', roof = '#FF5C7F', roofDark = '#C9284F' } = {}) {
  const arch = (x, w, h) => `<path d="M${x - w},0 V${-h} A${w},${w} 0 0 1 ${x + w},${-h} V0 Z" fill="${BRAND.night}"/><path d="M${x - w},0 V${-h} A${w},${w} 0 0 1 ${x + w},${-h} V0" fill="none" stroke="#fff" stroke-width="4"/>`;
  return `<ellipse cx="0" cy="2" rx="112" ry="8" fill="${INK}" opacity=".15"/>
    <rect x="-100" y="-62" width="200" height="62" fill="${wall}"/><rect x="62" y="-62" width="38" height="62" fill="${wallDark}" opacity=".5"/>
    <path d="M-108,-60 L-92,-84 H-34 V-60 Z M108,-60 L92,-84 H34 V-60 Z" fill="${roof}"/><path d="M108,-60 L92,-84 H70 L76,-60 Z" fill="${roofDark}" opacity=".7"/>
    <path d="M-38,0 V-92 C-38,-126 38,-126 38,-92 V0 Z" fill="${wall}"/><path d="M18,-115 C32,-111 38,-104 38,-92 V0 H24 V-90 C24,-101 22,-109 18,-115 Z" fill="${wallDark}" opacity=".55"/>
    <path d="M-44,-92 C-44,-134 44,-134 44,-92 C36,-96 36,-88 28,-92 C22,-98 16,-90 10,-94 C4,-98 -4,-98 -10,-94 C-16,-90 -22,-98 -28,-92 C-36,-88 -36,-96 -44,-92 Z" fill="${roof}"/>
    <path d="M-44,-92 C-36,-96 -36,-88 -28,-92 C-22,-98 -16,-90 -10,-94 C-4,-98 4,-98 10,-94 C16,-90 22,-98 28,-92 C36,-88 36,-96 44,-92 L43,-101 C36,-104 34,-97 27,-101 C21,-106 16,-99 10,-103 C4,-107 -4,-107 -10,-103 C-16,-99 -21,-106 -27,-101 C-34,-97 -36,-104 -43,-101 Z" fill="#fff"/>
    <circle cy="-72" r="14" fill="#fff" stroke="${BRAND.sunDark}" stroke-width="3.6"/><path d="M0,-72 V-81 M0,-72 L6,-68" stroke="${INK}" stroke-width="2.6" stroke-linecap="round"/>
    ${arch(0, 20, 30)}${arch(-68, 12, 24)}${arch(68, 12, 24)}
    <path d="M0,-122 V-146" stroke="#8A4B2A" stroke-width="3"/><path d="M1,-146 C10,-150 16,-141 26,-145 V-132 C16,-128 10,-137 1,-133 Z" fill="${BRAND.grape}"/>`;
}

export const svg = (inner, { w, h, x = 0, y = 0, cls = '', label = '' }) =>
  `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${x} ${y} ${w} ${h}"${cls ? ` class="${cls}"` : ''} ${label ? `role="img" aria-label="${label}"` : 'aria-hidden="true"'}>${inner}</svg>`;
