// The three candidates to laugh at the player, drawn like the cast of the train (game/js/art): flat colors, no outlines,
// the origin on the ground, y negative upwards and the light from the top left. All fit in x -88..88, y -196..6.
// It is a classic script, not a module, so that the mock-up opens by double click.
const Cast = (() => {
const INK = '#2B1650';
const fill = (d, color, opacity = 1) => `<path d="${d}" fill="${color}"${opacity < 1 ? ` opacity="${opacity}"` : ''}/>`;
const line = (d, color, width) => `<path d="${d}" fill="none" stroke="${color}" stroke-width="${width}" stroke-linecap="round" stroke-linejoin="round"/>`;
const oval = (x, y, rx, ry, color, opacity = 1) => `<ellipse cx="${x}" cy="${y}" rx="${rx}" ry="${ry}" fill="${color}"${opacity < 1 ? ` opacity="${opacity}"` : ''}/>`;
const put = (x, y, inner, { turn = 0, flip = false, scale = 1, cls = '' } = {}) => `<g${cls ? ` class="${cls}"` : ''} transform="translate(${x} ${y})${turn ? ` rotate(${turn})` : ''}${scale !== 1 || flip ? ` scale(${flip ? -scale : scale} ${scale})` : ''}">${inner}</g>`;

const COATS = {
  pio: { coat: '#FFCB3D', shade: '#F39A1B', pale: '#FFEBAC', bill: '#FF7F27', billDark: '#D9560F', wear: '#1FA08F', wearDark: '#0E756B', wearLight: '#5BD0BE', shoe: '#EF3E55', shoeDark: '#B91F3A' },
  rosa: { coat: '#F7F1EA', shade: '#D6C7D8', pale: '#FFFFFF', bill: '#FFA62B', billDark: '#D9750F', wear: '#F0669B', wearDark: '#C23C75', wearLight: '#FFB0CC', shoe: '#2CC7AC', shoeDark: '#168C78' },
  paco: { coat: '#3E8E6B', shade: '#256348', pale: '#CFEBD9', bill: '#FFC22E', billDark: '#D98A0B', wear: '#E9E3F5', wearDark: '#BFB4DA', wearLight: '#FFFFFF', shoe: '#FF9A3D', shoeDark: '#CF6A12' },
};

/* ---------- hands: feathers that work as fingers ---------- */
const HAND = {
  open: 'M-8,5 C-12,-3 -9,-12 -5,-17 C-3,-20 1,-19 1,-15 C3,-21 9,-21 9,-15 C13,-19 18,-16 16,-10 C20,-10 21,-4 16,-1 C13,8 -1,12 -8,5 Z',
  point: 'M-9,4 C-11,-5 -5,-10 3,-9.5 L22,-12 C28,-12.5 28,-4.5 22,-4 L11,-2.5 C14,1 12,5 8,5 C8,9 3,11 0,9 C-4,11 -8,8 -9,4 Z',
  fist: 'M-9,3 C-11,-7 -2,-12 6,-9 C13,-7 14,3 8,7 C2,11 -8,10 -9,3 Z',
};
/** A sleeve that follows a line, and its hand at the end. */
const arm = (c, d, end) => { const sleeve = line(d, c.wearDark, 19) + line(d, c.wear, 15); if (!end) return sleeve; const [x, y, turn, hand, flip] = end; return `${sleeve}${put(x, y, fill(HAND[hand], c.coat) + (hand === 'open' ? line('M1,-13 L0,-6 M9,-13 L6,-6', c.shade, 2) : hand === 'point' ? line('M8,-2 L2,-1 M8,4 L2,3', c.shade, 2) : line('M8,-3 L2,-2 M9,2 L3,3', c.shade, 2)), { turn, flip })}`; };

const POSES = {
  // [arms behind the body, arms in front of it]
  stand: (c) => ['', arm(c, 'M-33,-60 C-50,-52 -50,-36 -34,-34', [-29, -35, 10, 'fist']) + arm(c, 'M33,-60 C50,-52 52,-38 38,-32', [32, -32, 190, 'fist', true])],
  laugh: (c) => ['', arm(c, 'M34,-60 C48,-44 34,-32 14,-36', [8, -37, 176, 'open', true]) + arm(c, 'M-33,-62 C-48,-62 -56,-70 -62,-82', [-65, -88, -128, 'point'])],
  smug: (c) => ['', arm(c, 'M34,-58 C46,-42 24,-30 -14,-38') + arm(c, 'M-34,-58 C-46,-40 -22,-30 14,-37', [20, -39, -8, 'fist'])],
  palm: (c) => ['', arm(c, 'M-33,-58 C-50,-50 -46,-34 -28,-34', [-22, -35, 4, 'fist']) + arm(c, 'M34,-58 C58,-56 54,-86 34,-96', [26, -102, -62, 'open'])],
  shrug: (c) => ['', arm(c, 'M-34,-58 C-52,-44 -66,-56 -66,-72', [-67, -79, -18, 'open', true]) + arm(c, 'M34,-58 C52,-44 66,-56 66,-72', [67, -79, 18, 'open'])],
  wow: (c) => ['', arm(c, 'M-34,-58 C-52,-56 -56,-72 -47,-84', [-45, -90, 16, 'open']) + arm(c, 'M34,-58 C52,-56 56,-72 47,-84', [45, -90, -16, 'open', true])],
};
const MOOD = { stand: 'sly', laugh: 'laugh', smug: 'sly', palm: 'tired', shrug: 'doubt', wow: 'wow' };

/* ---------- the face ---------- */
function eyes(c, mood, [lx, rx, y, w, h]) {
  const lash = mood === 'laugh';
  if (lash) return line(`M${lx - w},${y + 4} Q${lx},${y - h - 2} ${lx + w},${y + 4} M${rx - w},${y + 4} Q${rx},${y - h - 2} ${rx + w},${y + 4}`, INK, 5.4);
  const one = (x, lid, dx, dy, r) => `${oval(x, y, w, h, '#fff')}<g class="pupil">${oval(x + dx, y + dy, r, r * 1.08, INK)}${oval(x + dx - r * 0.3, y + dy - r * 0.42, r * 0.32, r * 0.32, '#fff')}</g>${lid ? `<path d="M${x - w - 1},${y + lid[0]} A${w + 1},${h + 1} 0 0 1 ${x + w + 1},${y + lid[1]} Z" fill="${c.shade}"/>${line(`M${x - w - 0.5},${y + lid[0]} L${x + w + 0.5},${y + lid[1]}`, INK, 3)}` : ''}`;
  const set = {
    sly: [one(lx, [-3, 0], 4, 3, w * 0.5), one(rx, [-6, -7], 3, 3, w * 0.5)],
    tired: [one(lx, [1, 1], 0, 6, w * 0.42), one(rx, [1, 1], 0, 6, w * 0.42)],
    doubt: [one(lx, [-5, -2], 2, 2, w * 0.48), one(rx, null, 0, 0, w * 0.48)],
    wow: [one(lx, null, 0, 0, w * 0.3), one(rx, null, 0, 0, w * 0.3)],
  };
  return set[mood].join('');
}
const BROWS = {
  sly: ([lx, rx, y, w, h]) => `M${lx - w},${y - h - 3} Q${lx},${y - h - 5} ${lx + w - 1},${y - h + 3} M${rx - w + 2},${y - h - 9} Q${rx + 2},${y - h - 17} ${rx + w + 2},${y - h - 7}`,
  laugh: ([lx, rx, y, w, h]) => `M${lx - w},${y - h - 5} Q${lx - 2},${y - h - 13} ${lx + w - 3},${y - h - 8} M${rx - w + 3},${y - h - 8} Q${rx + 2},${y - h - 13} ${rx + w},${y - h - 5}`,
  tired: ([lx, rx, y, w, h]) => `M${lx - w},${y - h - 1} L${lx + w - 2},${y - h - 5} M${rx - w + 2},${y - h - 5} L${rx + w},${y - h - 1}`,
  doubt: ([lx, rx, y, w, h]) => `M${lx - w},${y - h - 2} Q${lx},${y - h - 6} ${lx + w - 1},${y - h + 1} M${rx - w + 1},${y - h - 8} Q${rx + 1},${y - h - 18} ${rx + w + 3},${y - h - 9}`,
  wow: ([lx, rx, y, w, h]) => `M${lx - w + 1},${y - h - 8} Q${lx},${y - h - 17} ${lx + w - 1},${y - h - 9} M${rx - w + 1},${y - h - 9} Q${rx},${y - h - 17} ${rx + w - 1},${y - h - 8}`,
};
const TEARS = `<g class="tears">${fill('M-52,-112 C-62,-106 -66,-98 -61,-93 C-56,-89 -49,-94 -49,-101 Z', '#5CC8FF')}${fill('M52,-112 C62,-106 66,-98 61,-93 C56,-89 49,-94 49,-101 Z', '#5CC8FF')}</g>`;

/** A short beak. @param y where its corners are */
function beak(c, mood, y) {
  if (mood === 'laugh') return `${fill(`M-21,${y - 2} C-12,${y - 6} 12,${y - 6} 21,${y - 2} C23,${y + 16} 13,${y + 30} 0,${y + 30} C-13,${y + 30} -23,${y + 16} -21,${y - 2} Z`, '#7A1440')}${fill(`M-12,${y + 22} C-8,${y + 11} 8,${y + 11} 12,${y + 22} C9,${y + 28} 4,${y + 30} 0,${y + 30} C-4,${y + 30} -9,${y + 28} -12,${y + 22} Z`, '#FF6F91')}${fill(`M-24,${y - 1} C-16,${y - 17} 16,${y - 17} 24,${y - 1} C14,${y + 5} -14,${y + 5} -24,${y - 1} Z`, c.bill)}${fill(`M8,${y - 12.5} C16,${y - 11} 21,${y - 7} 24,${y - 1} C17,${y + 3} 8,${y + 4} 0,${y + 3.5} C10,${y} 12,${y - 6} 8,${y - 12.5} Z`, c.billDark, 0.75)}`;
  if (mood === 'wow') return `${oval(0, y + 6, 9, 11, '#7A1440')}${fill(`M-13,${y - 1} C-8,${y - 11} 8,${y - 11} 13,${y - 1} C7,${y + 3} -7,${y + 3} -13,${y - 1} Z`, c.bill)}${fill(`M-9,${y + 11} C-5,${y + 19} 5,${y + 19} 9,${y + 11} C5,${y + 14} -5,${y + 14} -9,${y + 11} Z`, c.billDark)}`;
  const flat = mood === 'tired' || mood === 'doubt';
  return `${fill(`M-17,${y} C-12,${y - 13} 12,${y - 13} 17,${y - 2} C15,${y + 8} 6,${y + 13} 0,${y + 13} C-7,${y + 13} -15,${y + 8} -17,${y} Z`, c.bill)}${fill(`M6,${y - 9} C12,${y - 8} 16,${y - 5} 17,${y - 2} C15,${y + 8} 6,${y + 13} 0,${y + 13} C9,${y + 7} 11,${y - 2} 6,${y - 9} Z`, c.billDark, 0.7)}${line(flat ? `M-13,${y + 3} Q0,${y + 1} 14,${y + 3}` : `M-13,${y + 2} C-4,${y + 7} 8,${y + 6} 16,${y - 3}`, c.billDark, 3)}`;
}

/* ---------- the three ---------- */
const sneakers = (c) => [-1, 1].map((side) => put(side * 17, 0, `${line('M0,-26 V-12', c.billDark, 6.4)}${fill('M-12,-3 C-13,-14 -9,-17 -3,-17 H4 C6,-12 13,-12 17,-8 C19,-6 19,-4 19,-3 Z', c.shoe)}${fill('M4,-17 C6,-12 13,-12 17,-8 C19,-6 19,-4 19,-3 H8 C10,-8 7,-13 1,-17 Z', c.shoeDark, 0.7)}<rect x="-13" y="-4" width="33" height="6" rx="3" fill="#fff"/>${line('M3,-13 L8,-15 M6,-10 L11,-12', '#fff', 2.2)}`, { flip: side < 0 })).join('');

const PIO = {
  face: [-18, 18, -112, 15, 17], mouth: -91,
  body: (c) => `${fill('M-37,-58 C-45,-38 -44,-24 -32,-20 C-14,-14 14,-14 32,-20 C44,-24 45,-38 37,-58 C30,-76 -30,-76 -37,-58 Z', c.wear)}${fill('M20,-71 C30,-69 35,-65 37,-58 C45,-38 44,-24 32,-20 C22,-17 10,-15 0,-15.500 C24,-22 30,-46 20,-71 Z', c.wearDark, 0.65)}
    ${line('M-31,-23 C-14,-17 14,-17 31,-23', c.wearDark, 6)}${fill('M-19,-28 L-14,-42 H14 L19,-28 C8,-25 -8,-25 -19,-28 Z', c.wearDark, 0.55)}
    ${put(0, -38, `${fill('M-13,2 C-17,-6 -8,-12 -2,-9 C3,-14 14,-10 13,-2 C18,4 9,11 2,8 C-4,12 -13,9 -13,2 Z', '#fff')}${oval(0, -1, 5.4, 5, '#FFC629')}${oval(-1.6, -2.6, 1.6, 1.3, '#FFF1B8')}`)}`,
  collar: (c) => `${fill('M-42,-76 C-48,-62 -22,-54 0,-54 C22,-54 48,-62 42,-76 C32,-66 -32,-66 -42,-76 Z', c.wearLight)}${fill('M12,-54.5 C30,-56 47,-63 42,-76 C36,-70 26,-68 16,-67 C20,-62 18,-57 12,-54.5 Z', c.wear)}${line('M-13,-57 L-14,-50 M13,-57 L14,-51', '#fff', 2.6)}`,
  head: (c) => `${fill('M-47,-104 L-57,-101 L-49,-95 L-56,-88 L-44,-87 Z M47,-104 L57,-101 L49,-95 L56,-88 L44,-87 Z', c.shade)}
    ${fill('M-49,-106 C-51,-134 -28,-154 0,-154 C28,-154 51,-134 49,-106 C48,-80 26,-67 0,-67 C-26,-67 -48,-80 -49,-106 Z', c.coat)}${fill('M24,-148 C43,-139 50,-124 49,-106 C48,-80 26,-67 0,-67 C-7,-67 -13,-68 -19,-69.5 C16,-74 40,-98 24,-148 Z', c.shade, 0.62)}
    ${oval(-35, -92, 8, 5, '#FF7A59', 0.5)}${oval(36, -92, 8, 5, '#FF5C4D', 0.45)}`,
  top: (c) => `${fill('M10,-150 C16,-166 32,-174 46,-168 C44,-155 30,-146 14,-146 Z', c.shade)}${fill('M-4,-148 C-2,-172 12,-190 32,-192 C34,-174 24,-156 10,-147 Z', c.coat)}${fill('M12,-150 C22,-160 30,-174 32,-192 C34,-174 24,-156 10,-147 Z', c.shade, 0.7)}${fill('M-18,-147 C-30,-160 -28,-180 -14,-190 C-2,-180 2,-162 -2,-147 Z', c.coat)}${fill('M-8,-149 C-4,-162 -6,-178 -14,-190 C-2,-180 2,-162 -2,-147 Z', c.shade, 0.55)}`,
};

const ROSA = {
  face: [-17, 17, -110, 14, 14], mouth: -92,
  body: (c) => `${fill('M-44,-52 C-58,-34 -56,-20 -40,-17 C-16,-12 16,-12 40,-17 C56,-20 58,-34 44,-52 C34,-74 -34,-74 -44,-52 Z', c.wear)}${fill('M24,-69 C34,-66 40,-60 44,-52 C58,-34 56,-20 40,-17 C28,-14 12,-13 0,-13.5 C30,-20 38,-44 24,-69 Z', c.wearDark, 0.6)}
    ${[[-30, -40], [-14, -26], [6, -44], [24, -28], [40, -34], [-42, -26]].map(([x, y]) => put(x, y, [0, 72, 144, 216, 288].map((a) => `<ellipse cx="0" cy="-3.8" rx="2.6" ry="3.400" fill="#fff" transform="rotate(${a})"/>`).join('') + oval(0, 0, 2, 2, '#FFC629'))).join('')}
    ${line('M0,-60 V-15', c.wearDark, 3)}`,
  collar: (c) => `${fill('M-36,-74 C-42,-58 -20,-50 0,-50 C20,-50 42,-58 36,-74 C26,-64 -26,-64 -36,-74 Z', c.wearLight)}${oval(0, -55, 5, 5, '#8B5CF6')}`,
  head: (c) => `${fill('M-45,-104 C-47,-130 -26,-148 0,-148 C26,-148 47,-130 45,-104 C44,-80 26,-68 0,-68 C-26,-68 -44,-80 -45,-104 Z', c.coat)}${fill('M22,-142 C39,-134 46,-120 45,-104 C44,-80 26,-68 0,-68 C-6,-68 -12,-69 -17,-70 C16,-75 38,-96 22,-142 Z', c.shade, 0.7)}
    ${oval(-33, -92, 8, 5, '#FF5C93', 0.5)}${oval(33, -92, 8, 5, '#FF5C93', 0.5)}${fill('M-6,-80 C-10,-70 -6,-62 -1,-63 C2,-64 2,-72 0,-79 Z M2,-79 C2,-70 6,-63 10,-65 C14,-68 11,-76 6,-81 Z', '#EF3E55')}`,
  top: () => `${fill('M-14,-146 C-20,-158 -6,-166 0,-156 C4,-168 18,-164 14,-150 Z', '#EF3E55')}${[[-34, -132, -38], [-22, -147, -22], [0, -153, 0], [22, -147, 22], [34, -132, 38]].map(([x, y, turn]) => put(x, y, `<rect x="-11" y="-9" width="22" height="18" rx="8" fill="#8FD3FF"/><path d="M2,-9 H3 A8,9 0 0 1 3,9 H-3 C6,6 7,-5 2,-9 Z" fill="#4BA3DE" opacity=".8"/>${line('M-6,-4 H6 M-6,3 H6', '#fff', 1.8)}`, { turn })).join('')}`,
};

const PACO = {
  face: [-16, 16, -122, 15, 15], mouth: -100,
  body: (c) => `${fill('M38,-34 C54,-40 66,-52 66,-60 C58,-58 50,-58 44,-52 Z', c.shade)}${fill('M-36,-56 C-46,-36 -44,-22 -30,-18 C-12,-13 12,-13 30,-18 C44,-22 46,-36 36,-56 C28,-74 -28,-74 -36,-56 Z', c.wear)}${fill('M20,-69 C29,-67 33,-63 36,-56 C46,-36 44,-22 30,-18 C20,-15 9,-14 0,-14.5 C22,-20 30,-44 20,-69 Z', c.wearDark, 0.65)}
    ${fill('M-6,-62 H6 L9,-34 L0,-24 L-9,-34 Z', '#EF3E55')}${fill('M1,-62 H6 L9,-34 L0,-24 C4,-36 4,-50 1,-62 Z', '#B91F3A', 0.8)}`,
  collar: (c) => `${fill('M-20,-92 C-22,-76 -24,-66 -26,-60 H26 C24,-66 22,-76 20,-92 Z', c.coat)}${fill('M6,-92 H20 C22,-76 24,-66 26,-60 H8 C14,-70 12,-82 6,-92 Z', c.shade, 0.7)}<rect x="-25" y="-71" width="50" height="8" rx="4" fill="#fff"/>${fill('M-26,-64 L-4,-54 L-14,-48 Z M26,-64 L4,-54 L14,-48 Z', '#fff')}`,
  head: (c) => `${fill('M-42,-118 C-44,-144 -24,-160 0,-160 C24,-160 44,-144 42,-118 C41,-96 24,-84 0,-84 C-24,-84 -41,-96 -42,-118 Z', c.coat)}${fill('M20,-155 C36,-147 43,-134 42,-118 C41,-96 24,-84 0,-84 C-6,-84 -11,-85 -16,-86 C15,-90 34,-112 20,-155 Z', c.shade, 0.7)}`,
  top: (c) => `${fill('M-8,-158 C-12,-172 -2,-182 10,-178 C4,-174 6,-168 14,-168 C18,-164 12,-156 4,-156 Z', c.shade)}`,
};
/** The bill of a duck: wide, and always serious. */
function bill(c, mood, y) {
  if (mood === 'laugh' || mood === 'wow') return `${fill(`M-26,${y} C-20,${y + 22} 20,${y + 22} 26,${y} Z`, '#7A1440')}${fill(`M-14,${y + 13} C-6,${y + 6} 6,${y + 6} 14,${y + 13} C8,${y + 18} -8,${y + 18} -14,${y + 13} Z`, '#FF6F91')}${fill(`M-33,${y + 1} C-32,${y - 11} -14,${y - 13} 0,${y - 13} C14,${y - 13} 32,${y - 11} 33,${y + 1} C22,${y + 6} -22,${y + 6} -33,${y + 1} Z`, c.bill)}${fill(`M12,${y - 12} C24,${y - 11} 32,${y - 7} 33,${y + 1} C24,${y + 5} 10,${y + 5} 0,${y + 5} C14,${y} 18,${y - 6} 12,${y - 12} Z`, c.billDark, 0.6)}`;
  return `${fill(`M-32,${y + 3} C-32,${y - 10} -14,${y - 13} 0,${y - 13} C14,${y - 13} 32,${y - 10} 32,${y + 3} C28,${y + 14} -28,${y + 14} -32,${y + 3} Z`, c.bill)}${fill(`M12,${y - 12} C24,${y - 11} 32,${y - 6} 32,${y + 3} C28,${y + 11} 12,${y + 12} 0,${y + 11.5} C16,${y + 6} 19,${y - 5} 12,${y - 12} Z`, c.billDark, 0.55)}${line(`M-27,${y + 4} C-12,${y + 7} 12,${y + 7} 27,${y + 4}`, c.billDark, 3)}${oval(-6, y - 7, 1.8, 2.6, c.billDark)}${oval(6, y - 7, 1.8, 2.6, c.billDark)}`;
}

const CAST = {
  pio: { name: 'Pío', line: 'el sobrino que todo lo sabe', parts: PIO, mouth: beak },
  rosa: { name: 'Doña Rosa', line: 'la vecina que te mira y suspira', parts: ROSA, mouth: beak },
  paco: { name: 'Paco', line: 'no se ríe: te mira', parts: PACO, mouth: bill },
};

/* ---------- what each folder won puts on them ---------- */
const CROWN = { pio: -148, rosa: -150, paco: -156 };
const WEAR = {
  glasses: (who) => { const [lx, rx, y, w] = CAST[who].parts.face; const r = Math.min(w + 3, (rx - lx) / 2); return `${oval(lx, y, r, r, '#fff', 0.1)}${oval(rx, y, r, r, '#fff', 0.1)}<g fill="none" stroke="#EF3E55" stroke-width="4.4" stroke-linecap="round"><circle cx="${lx}" cy="${y}" r="${r}"/><circle cx="${rx}" cy="${y}" r="${r}"/><path d="M${lx + r - 1},${y - 3} Q0,${y - 9} ${rx - r + 1},${y - 3}"/></g>`; },
  pencil: (who) => put(who === 'pio' ? 51 : 46, CROWN[who] + 34, `<rect x="-22" y="-5" width="34" height="10" fill="#EF3E55"/><rect x="-22" y="1" width="34" height="4" fill="#B91F3A"/>${fill('M12,-5 L25,0 L12,5 Z', '#FFE0A8')}${fill('M20,-2 L25,0 L20,2 Z', INK)}<rect x="-27" y="-5" width="6" height="10" fill="#D5CDE6"/><rect x="-33" y="-5" width="7" height="10" rx="3" fill="#FF9DB6"/>`, { turn: -68 }),
  beard: (who) => { const y = CAST[who].parts.mouth; return `${fill(`M-27,${y - 3} C-33,${y + 18} -17,${y + 40} 0,${y + 50} C17,${y + 40} 33,${y + 18} 27,${y - 3} C16,${y + 9} -16,${y + 9} -27,${y - 3} Z`, '#FFFFFF')}${fill(`M27,${y - 3} C33,${y + 18} 17,${y + 40} 0,${y + 50} C10,${y + 34} 17,${y + 20} 16,${y + 5} Z`, '#D5CDE6')}${line(`M-10,${y + 22} L-5,${y + 34} M4,${y + 20} V${y + 33}`, '#D5CDE6', 3)}`; },
  cap: (who) => put(0, CROWN[who], `${fill('M-32,8 C-32,-12 32,-12 32,8 C14,1 -14,1 -32,8 Z', '#241046')}${fill('M-58,-15 L0,-37 L58,-15 L0,5 Z', '#4A2C8F')}${fill('M0,5 L58,-15 L58,-11 L0,10 L-58,-11 L-58,-15 Z', '#33196B')}${line('M0,-16 C18,-14 36,-11 42,-5 V9', '#FFC629', 3.4)}${fill('M38,8 H46 L48,21 H36 Z', '#FFC629')}`),
};

const viewer = (box, inner) => `<svg viewBox="${box}" aria-hidden="true">${inner}</svg>`;
/** The head, with what it wears. */
const face = (who, mood, wear) => {
  const c = COATS[who]; const { parts, mouth } = CAST[who]; const has = (thing) => (wear.includes(thing) ? WEAR[thing](who) : '');
  return `${parts.head(c)}${wear.includes('cap') && who === 'pio' ? '' : parts.top(c)}${eyes(c, mood, parts.face)}${has('glasses')}${line(BROWS[mood](parts.face), INK, 5.4)}${has('beard')}${mouth(c, mood, parts.mouth)}${mood === 'laugh' ? TEARS : ''}${has('pencil')}${has('cap')}`;
};

return {
  CAST,
  /** @param pose 'stand' | 'laugh' | 'smug' | 'palm' | 'shrug' | 'wow'
   *  @param wear what was won: 'glasses', 'pencil', 'beard', 'cap' */
  bird(who, pose = 'stand', wear = []) {
    const c = COATS[who]; const { parts } = CAST[who]; const [back, front] = POSES[pose](c);
    return viewer('-100 -200 200 210', `<circle class="disc" cx="0" cy="-94" r="97"/><g class="bird ${pose}">${oval(0, 0, 44, 6, INK, 0.18)}${sneakers(c)}${back}${parts.body(c)}${parts.collar(c)}<g class="head">${face(who, MOOD[pose], wear)}</g>${front}</g>`);
  },
  head: (who, mood = 'sly') => viewer('-64 -198 128 136', face(who, mood, [])),
};
})();
