// The five rivals: five ways a mind fails. Same convention as sprites.js: origin on the ground, y negative
// upwards. Moods: 'smug' when they carry a wagon away, 'beaten' when the player takes it back.
import { BRAND, INK } from './sprites.js';

function eyes(xs, y, r, mood, lid) {
  return xs.map((x) => (mood === 'smug'
    ? `<circle cx="${x}" cy="${y}" r="${r}" fill="#fff"/><circle cx="${x + r * 0.35}" cy="${y + r * 0.25}" r="${r * 0.52}" fill="${INK}"/><path d="M${x - r - 0.6},${y - r * 0.1} A${r + 0.6},${r + 0.6} 0 0 1 ${x + r + 0.6},${y - r * 0.1} Z" fill="${lid}"/><circle cx="${x + r * 0.2}" cy="${y + r * 0.05}" r="${r * 0.16}" fill="#fff"/>`
    : `<circle cx="${x}" cy="${y}" r="${r * 1.12}" fill="#fff"/><circle cx="${x}" cy="${y - r * 0.25}" r="${r * 0.38}" fill="${INK}"/><path d="M${x - r},${y - r * 1.7} Q${x},${y - r * 2.2} ${x + r},${y - r * 1.6}" fill="none" stroke="${INK}" stroke-width="${r * 0.32}" stroke-linecap="round"/>`)).join('');
}

/** Did not know it: a toad very comfortable in its puddle. */
const laguna = (mood) => `<ellipse cx="0" cy="-1" rx="27" ry="5.5" fill="#2FB9E0"/><ellipse cx="-7" cy="-2.4" rx="12" ry="1.7" fill="#fff" opacity=".6"/>
  <path d="M-19,-3 C-24,-19 -13,-28 0,-28 C13,-28 24,-19 19,-3 Z" fill="#4CCB6C"/><path d="M7,-27.4 C18,-24 23,-15 19,-3 H5 C13,-9 14,-20 7,-27.4 Z" fill="#1F9348" opacity=".7"/>
  <ellipse cx="-1" cy="-8" rx="12" ry="6.6" fill="#E2F9BF"/><circle cx="-9.5" cy="-29" r="7.4" fill="#4CCB6C"/><circle cx="9.5" cy="-29" r="7.4" fill="#33AE57"/>
  ${eyes([-9.5, 9.5], -29.5, 4.8, mood, '#2F9E4E')}
  ${mood === 'smug' ? `<path d="M-9,-17 Q0.9,-10.25 9,-20.15" fill="none" stroke="${INK}" stroke-width="2.2" stroke-linecap="round"/>` : `<ellipse cx="0" cy="-16" rx="2.9" ry="3.8" fill="${INK}"/>`}
  <path d="M-1,-9.5 L-8,-13.5 V-5.5 Z M1,-9.5 L8,-13.5 V-5.5 Z" fill="${BRAND.mint}"/><circle cx="0" cy="-9.5" r="2.2" fill="#C2233A"/>`;

/** Answered without reading: a hummingbird with goggles and a stopwatch. */
const prisa = (mood) => `<path d="M-34,-30 H-22 M-36,-22 H-26 M-33,-14 H-24" stroke="#fff" stroke-width="2.4" stroke-linecap="round" opacity=".8"/>
  <g transform="translate(0 ${mood === 'smug' ? 0 : 3}) rotate(${mood === 'smug' ? -8 : 10} 0 -24)">
    <ellipse cx="-9" cy="-36" rx="15" ry="5" fill="#A8F0FF" opacity=".75" transform="rotate(28 -9 -36)"/><ellipse cx="-11" cy="-31" rx="15" ry="4.4" fill="#D7FAFF" opacity=".8" transform="rotate(8 -11 -31)"/>
    <path d="M-20,-9 L-13,-20 L-7,-12 Z" fill="#0E7F9C"/><path d="M-14,-19 C-12,-33 2,-40 12,-35 C20,-31 18,-18 8,-13 C-1,-9 -12,-11 -14,-19 Z" fill="#12B5AE"/>
    <path d="M-10,-14 C-2,-9 12,-13 15,-24 C16,-17 11,-12 5,-10 C0,-8.6 -7,-9.8 -10,-14 Z" fill="#067C7C"/><path d="M2,-13 C7,-13.5 12,-17 13.5,-22 C9,-25 3,-22 0,-17 Z" fill="${BRAND.mint}"/>
    <path d="M16,-29 L38,-25.5 L16,-25 Z" fill="${INK}"/><path d="M-6,-33 Q4,-39 17,-33" fill="none" stroke="#7A3E12" stroke-width="3"/>
    <circle cx="8" cy="-30" r="7.6" fill="${BRAND.sun}"/><circle cx="8" cy="-30" r="5.6" fill="#EAFBFF"/>
    <circle cx="${mood === 'smug' ? 10 : 8}" cy="${mood === 'smug' ? -29 : -31.4}" r="${mood === 'smug' ? 2.8 : 1.9}" fill="${INK}"/><path d="M4.5,-32.5 L7,-34" stroke="#fff" stroke-width="1.6" stroke-linecap="round"/>
    <path d="M-2,-12 Q-4,-5 -1,-3" fill="none" stroke="${INK}" stroke-width="1.4"/><circle cx="0" cy="1" r="6" fill="#FFF9EE" stroke="${INK}" stroke-width="1.8"/>
    <path d="M0,1 V-3 M0,1 L3,2.4" stroke="#D93060" stroke-width="1.6" stroke-linecap="round"/><rect x="-1.6" y="-7.4" width="3.2" height="2.4" fill="${INK}"/></g>`;

/** Fell in a trick: a raccoon looking for the glasses on its own forehead. */
const despiste = (mood) => `<path d="M14,-4 C30,-6 34,-20 25,-27 C22,-30 17,-27 19,-23 C23,-17 18,-11 10,-10 Z" fill="#8C84A6"/><path d="M27.5,-10 L20,-13 M30.6,-17 L22.6,-17.6 M28,-25 L21,-22.4" stroke="#4A4064" stroke-width="3.4"/>
  <path d="M-13,-1 C-15,-16 -8,-21 0,-21 C8,-21 15,-16 13,-1 Z" fill="#A79FC0"/><ellipse cx="0" cy="-7" rx="7.5" ry="6.4" fill="#EDE8F7"/><path d="M-17,-42 L-13,-33 L-7,-38 Z M17,-42 L13,-33 L7,-38 Z" fill="#8C84A6"/>
  <path d="M-19,-27 C-19,-37 -10,-41 0,-41 C10,-41 19,-37 19,-27 C19,-19 9,-15 0,-15 C-9,-15 -19,-19 -19,-27 Z" fill="#B7B0CC"/><path d="M6,-40.4 C15,-38.6 19,-33 19,-27 C19,-19 9,-15 0,-15 C9,-19 14,-29 6,-40.4 Z" fill="#8C84A6" opacity=".55"/>
  <path d="M-17,-28 C-13,-33 -4,-31 0,-28 C4,-31 13,-33 17,-28 C15,-22 6,-22 0,-25 C-6,-22 -15,-22 -17,-28 Z" fill="#4A4064"/>
  ${eyes([-8, 8], -27.2, 3.7, mood, '#3A3152')}<ellipse cx="0" cy="-20.6" rx="3" ry="2.2" fill="${INK}"/>
  ${mood === 'smug' ? `<path d="M-4,-17.4 Q0,-15.4 4.6,-18" fill="none" stroke="${INK}" stroke-width="1.8" stroke-linecap="round"/>` : `<ellipse cx="0" cy="-16.8" rx="1.8" ry="1.9" fill="${INK}"/>`}
  <g fill="#DDF6FF" stroke="#D93060" stroke-width="2.2"><circle cx="-6.6" cy="-38" r="5"/><circle cx="6.6" cy="-38" r="5"/><path d="M-1.6,-38.4 H1.6" fill="none"/></g>
  <path d="${mood === 'smug' ? 'M11,-14 Q19,-18 15,-32' : 'M11,-13 Q20,-14 22,-22 M-11,-13 Q-20,-14 -22,-22'}" fill="none" stroke="#A79FC0" stroke-width="5" stroke-linecap="round"/>`;

/** Knew it before: a polite cloud with a bowler hat and a suitcase. */
const olvido = (mood) => `<ellipse cx="0" cy="0" rx="20" ry="3.4" fill="${INK}" opacity=".14"/>
  <path d="M-19,-6 C-29,-7 -29,-20 -20,-22 C-21,-33 -8,-38 -1,-32 C7,-39 22,-33 20,-22 C29,-21 29,-7 19,-6 C15,-1 6,-2 1,-5 C-5,-1 -15,-1 -19,-6 Z" fill="#CFC6EA"/>
  <path d="M9,-34 C18,-34 22,-28 20,-22 C29,-21 29,-7 19,-6 C15,-1 6,-2 1,-5 C12,-8 18,-20 9,-34 Z" fill="#9A8DC6" opacity=".75"/><path d="M-22,-18 C-24,-14 -22,-10 -18,-9" fill="none" stroke="#fff" stroke-width="2.4" stroke-linecap="round" opacity=".8"/>
  ${eyes([-7, 7], -20, 4.6, mood, '#A79BD0')}
  ${mood === 'smug' ? `<path d="M-11,-10.6 C-7,-15 -2,-13.4 0,-11.6 C2,-13.4 7,-15 11,-10.6 C7,-9.6 3,-9 0,-10.6 C-3,-9 -7,-9.6 -11,-10.6 Z" fill="${INK}"/>`
    : `<path d="M-10,-9 C-7,-13 -2,-12.4 0,-11 C2,-12.4 7,-13 10,-9 C6,-9.6 3,-8.6 0,-9.8 C-3,-8.6 -6,-9.6 -10,-9 Z" fill="${INK}"/><ellipse cx="0" cy="-6.4" rx="2" ry="1.8" fill="${INK}"/>`}
  <g transform="translate(0 ${mood === 'smug' ? -31 : -39}) rotate(${mood === 'smug' ? -7 : 14})"><path d="M-9,0 C-9,-13 9,-13 9,0 Z" fill="${INK}"/><path d="M-9,-2 H9 V0.6 H-9 Z" fill="#8257FF"/><rect x="-15" y="-0.6" width="30" height="3.8" rx="1.9" fill="${INK}"/><path d="M-5,-7.4 Q-4,-9.4 -1.6,-9.8" stroke="#fff" stroke-width="1.6" fill="none" stroke-linecap="round" opacity=".7"/></g>
  <g transform="translate(27 -2)"><rect x="-8" y="-11" width="16" height="11.4" rx="2.4" fill="#B5652B"/><path d="M-3.4,-11 V-13.6 H3.4 V-11" fill="none" stroke="#7A3E12" stroke-width="2"/><path d="M-8,-6 H8" stroke="#7A3E12" stroke-width="1.6"/></g>`;

/** Believed what everybody repeats: a Hispaniolan parrot with a top hat. He is also the boss of the first world. */
export function embuste(mood = 'smug') {
  const [green, dark, red, horn, hornDark] = ['#2FB457', '#17803A', '#E8364F', '#F5C27A', '#C98A3B'];
  const beaten = mood === 'beaten';
  const eye = beaten
    ? `<circle cx="9" cy="-73" r="8.5" fill="#fff"/><circle cx="10" cy="-73" r="2.6" fill="${INK}"/>`
    : `<circle cx="9" cy="-72" r="7.5" fill="#fff"/><circle cx="11" cy="-70.5" r="3.4" fill="${INK}"/><circle cx="10" cy="-72" r="1.2" fill="#fff"/><path d="M0,-76 Q9,-81 18,-74 L17,-71 Q9,-76 1,-72 Z" fill="${dark}"/>`;
  const beak = beaten
    ? `<path d="M17,-72 C30,-74 36,-66 33,-57 C30,-62 25,-64 17,-63 Z" fill="${horn}"/><path d="M17,-58 C24,-58 28,-54 27,-49 C22,-48 17,-52 16,-57 Z" fill="${hornDark}"/>`
    : `<path d="M17,-72 C31,-74 38,-64 33,-52 C30,-59 25,-62 17,-61 Z" fill="${horn}"/><path d="M17,-60 C24,-60 28,-57 28,-52 C22,-50 17,-54 16,-59 Z" fill="${hornDark}"/>`;
  const wing = mood === 'bow'
    ? `<path d="M-6,-44 C-26,-40 -40,-28 -44,-12 C-28,-16 -10,-24 2,-34 Z" fill="${dark}"/><path d="M-44,-12 L-34,-24 M-36,-13 L-27,-27" stroke="#3E7BFA" stroke-width="4" stroke-linecap="round"/>`
    : `<path d="M-14,-46 C-30,-40 -34,-22 -24,-10 C-14,-16 -6,-28 -4,-42 Z" fill="${dark}"/><path d="M-24,-12 L-22,-26 M-18,-16 L-15,-30" stroke="#3E7BFA" stroke-width="4" stroke-linecap="round"/>`;
  return `<ellipse cx="0" cy="0" rx="26" ry="4.5" fill="${INK}" opacity=".18"/><path d="M-16,-14 L-34,2 L-22,-1 L-20,6 L-8,-8 Z" fill="${red}"/>
    <path d="M-7,-8 V-1 M7,-8 V-1 M-12,-1 H-2 M2,-1 H12" stroke="${hornDark}" stroke-width="4.6" stroke-linecap="round"/>
    <path d="M-20,-24 C-22,-46 -14,-60 2,-60 C18,-60 24,-44 20,-24 C17,-8 -16,-8 -20,-24 Z" fill="${green}"/><path d="M-4,-12 C-12,-26 -8,-46 6,-50 C18,-44 20,-22 12,-11 C8,-8 0,-8 -4,-12 Z" fill="${red}"/>
    <path d="M-1,-40 q4,4 8,0 q4,4 8,0 M-3,-31 q4,4 9,0 q4,4 9,0 M-1,-22 q4,4 8,0 q4,4 7,0" fill="none" stroke="#fff" stroke-width="1.8" stroke-linecap="round" opacity=".6"/>${wing}
    <path d="M-19,-70 C-21,-90 -4,-95 8,-91 C22,-87 25,-74 21,-63 C17,-52 -2,-50 -11,-56 C-17,-60 -19,-65 -19,-70 Z" fill="${green}"/><path d="M4,-91 C16,-91 24,-83 22,-73 C16,-80 8,-82 0,-81 Z" fill="#fff"/><path d="M-17,-62 C-12,-54 0,-52 10,-55 C2,-50 -8,-51 -14,-56 Z" fill="${dark}"/><ellipse cx="-7" cy="-66" rx="5" ry="3.4" fill="${red}" opacity=".55"/>
    ${beak}${eye}<path d="M3,-50 L14,-54 L14,-44 Z M14,-49 L25,-53 L25,-44 Z" fill="${BRAND.sun}" stroke="${INK}" stroke-width="1.4" stroke-linejoin="round"/><circle cx="14" cy="-49" r="2.6" fill="${INK}"/>
    <g transform="translate(-1 -88) rotate(${beaten ? -22 : -9})${beaten ? ' translate(-2 -12)' : ''}"><path d="M-14,0 L-12,-27 C-6,-31 10,-31 15,-27 L15,0 Z" fill="${INK}"/><path d="M-13.4,-8 H15 V-1 H-14 Z" fill="${BRAND.sun}"/><ellipse cx="0.5" cy="0" rx="23" ry="4.6" fill="${INK}"/><path d="M-8,-24 L-9,-10" stroke="#6A4FA8" stroke-width="3" stroke-linecap="round"/></g>`;
}

const DRAW = { laguna, prisa, despiste, olvido, embuste: (mood) => `<g transform="scale(.46)">${embuste(mood)}</g>` };

/** All five fit in this box. */
export const RIVAL_BOX = { x: -38, y: -58, w: 80, h: 68 };
export const rival = (key, mood = 'smug') => DRAW[key](mood);
