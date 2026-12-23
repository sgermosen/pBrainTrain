// Sweet boulders fallen on the track, and the picks that break them.
import { INK } from './sprites.js';

const SHAPES = [
  'M14,58 C2,44 8,20 30,14 C52,2 88,4 112,8 C140,6 158,20 158,42 C160,62 146,76 122,78 C92,84 52,84 34,78 C24,76 18,68 14,58 Z',
  'M8,46 C6,24 24,10 48,12 C70,0 104,4 126,12 C150,16 160,36 154,54 C150,74 128,80 104,78 C76,84 40,82 24,74 C12,68 8,58 8,46 Z',
  'M10,52 C4,32 18,12 42,10 C66,4 98,0 122,10 C146,12 162,30 156,50 C156,70 136,82 112,80 C84,80 56,86 36,80 C20,76 12,64 10,52 Z'];
const SHADES = [['#FFB0D5', '#E77CB2'], ['#B79EFF', '#8E70E8'], ['#92CBFF', '#5CA3E8'], ['#FFD98A', '#EBB04A'], ['#A5E9B4', '#6CC683'], ['#FFC0A3', '#EE916B'], ['#8FE6DE', '#4FC2B8']];

export function rock(i) {
  const [light, dark] = SHADES[i % SHADES.length];
  const shape = SHAPES[i % SHAPES.length];
  const sugar = [[34, 26], [58, 17], [94, 14], [126, 24], [146, 44], [24, 50], [44, 68], [118, 68]];
  return `<svg viewBox="0 0 166 88" preserveAspectRatio="none" aria-hidden="true"><path d="${shape}" fill="${dark}"/><g transform="translate(0 -5)"><path d="${shape}" fill="${light}"/></g>
    <path d="M26,30 C36,20 54,18 70,14" fill="none" stroke="#fff" stroke-width="5" stroke-linecap="round" opacity=".75"/>${sugar.map(([x, y]) => `<circle cx="${x}" cy="${y}" r="2" fill="#fff" opacity=".8"/>`).join('')}</svg>`;
}

export const pick = `<svg viewBox="-14 -14 28 28" aria-hidden="true"><path d="M-9,11 L5,-5" stroke="#8A4B2A" stroke-width="4.5" stroke-linecap="round"/><path d="M-6,-10 C2,-11 10,-4 11,7" fill="none" stroke="${INK}" stroke-width="5" stroke-linecap="round"/><path d="M-5,-10.5 C1,-10.5 7,-6 9.5,1" fill="none" stroke="#C9D4E3" stroke-width="2" stroke-linecap="round"/></svg>`;
