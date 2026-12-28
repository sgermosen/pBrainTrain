// Writes the icon, the splash and the pictures of the store that carry the icon, from the same art that the game draws with.
//   node tools/brand/icons.mjs
import { mkdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { sticker, spark } from '../../game/js/art/logo.js';
import { at, BRAND } from '../../game/js/art/sprites.js';
import { openBrowser } from '../../game/test/browser.mjs';

const root = fileURLToPath(new URL('../../', import.meta.url));
const SIZE = 456;
const MIDDLE = SIZE / 2;
const n1 = (n) => Math.round(n * 10) / 10;

/** On yellow, the sparks are cream. */
const flash = spark('#FFF3C2', '#fff');
const head = sticker('happy');

/** The cap is taller than the chin: the middle of the head is not its origin. */
const face = (k, sparks) => `<g transform="translate(${MIDDLE} ${n1(MIDDLE + 7.4 * k)}) rotate(-6)">${at(0, 0, head, k)}${sparks
  ? at(-31.5 * k, -24.5 * k, flash, k * 0.42, { rotate: -8 }) + at(34.5 * k, -20.5 * k, flash, k * 0.31, { rotate: 12 }) + at(31 * k, 20.5 * k, flash, k * 0.25) : ''}</g>`;

function rays(count) {
  let d = '';
  for (let i = 0; i < count; i++) {
    const [a, b] = [i, i + 0.5].map((turn) => (turn / count) * 2 * Math.PI - 0.1);
    d += `M${MIDDLE},${MIDDLE} L${n1(MIDDLE + 340 * Math.cos(a))},${n1(MIDDLE + 340 * Math.sin(a))} L${n1(MIDDLE + 340 * Math.cos(b))},${n1(MIDDLE + 340 * Math.sin(b))} Z`;
  }
  return `<path d="${d}" fill="#FFF3C2"/>`;
}
const sun = `<defs><radialGradient id="g" cx=".5" cy=".5" r=".72"><stop offset="0" stop-color="#FFE27A"/><stop offset=".55" stop-color="${BRAND.sun}"/><stop offset="1" stop-color="#F98F12"/></radialGradient></defs>
  <rect width="${SIZE}" height="${SIZE}" fill="url(#g)"/><g opacity=".34">${rays(12)}</g>`;

const file = (inner) => `<svg width="${SIZE}" height="${SIZE}" viewBox="0 0 ${SIZE} ${SIZE}" xmlns="http://www.w3.org/2000/svg">\n  ${inner}\n</svg>\n`;
const app = `${root}mobile/src/BrainTrain.App/Resources/`;
writeFileSync(`${app}AppIcon/appicon.svg`, file(sun));
// A launcher may cut the icon down to a circle of 66 of its 108 units: whatever matters is inside.
writeFileSync(`${app}AppIcon/appiconfg.svg`, file(face(3.25, true)));
// From Android 12 on, the splash is seen through a circle of two thirds of the picture.
writeFileSync(`${app}Splash/splash.svg`, file(face(3.7, false)));

// Android 13 can paint every icon with one color. The drawing in color would be a blot: this one is only lines.
const LINES = [
  { d: 'M-21,-21 C-30,-20 -34,-10 -28,-3 C-33,5 -27,15 -18,15 C-14,22 -4,22 0,17 C4,22 14,22 18,15 C27,15 33,5 28,-3 C34,-10 30,-20 21,-21', width: 4 },
  { d: 'M-18.6,-25 C-19,-40 19,-40 18.6,-25 Z M1.2,-34.4 L-3.2,-29.2 H-0.6 L-1.6,-26 L3.2,-31.2 H0.6 Z' },
  { d: 'M-18,-20.4 H18', width: 5 },
  { d: 'M-13.4,-2 a3.9,5.2 0 1,0 7.8,0 a3.9,5.2 0 1,0 -7.8,0 Z M5.6,-2 a3.9,5.2 0 1,0 7.8,0 a3.9,5.2 0 1,0 -7.8,0 Z' },
  { d: 'M-7,8 Q0,14.6 7,8', width: 3.6 },
];
const LINE_SCALE = 0.82;
const line = ({ d, width }) => (width ? `android:strokeColor="#FFFFFFFF" android:strokeWidth="${width}" android:strokeLineCap="round" android:strokeLineJoin="round"` : 'android:fillColor="#FFFFFFFF" android:fillType="evenOdd"') + ` android:pathData="${d}"`;
const android = `${root}mobile/src/BrainTrain.App/Platforms/Android/Resources/`;
mkdirSync(`${android}mipmap-anydpi-v33`, { recursive: true });
writeFileSync(`${android}drawable/appicon_lines.xml`, `<?xml version="1.0" encoding="utf-8"?>
<!-- Written by tools/brand/icons.mjs -->
<vector xmlns:android="http://schemas.android.com/apk/res/android" android:width="108dp" android:height="108dp" android:viewportWidth="108" android:viewportHeight="108">
  <group android:translateX="54" android:translateY="${n1(54 + 8.6 * LINE_SCALE)}" android:scaleX="${LINE_SCALE}" android:scaleY="${LINE_SCALE}" android:rotation="-6">
${LINES.map((one) => `    <path ${line(one)} />`).join('\n')}
  </group>
</vector>
`);
for (const name of ['appicon', 'appicon_round']) {
  writeFileSync(`${android}mipmap-anydpi-v33/${name}.xml`, `<?xml version="1.0" encoding="utf-8"?>
<!-- Written by tools/brand/icons.mjs. The one of MAUI, for older phones, has no drawing of its own in one color. -->
<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
  <background android:drawable="@mipmap/appicon_background" />
  <foreground android:drawable="@mipmap/appicon_foreground" />
  <monochrome android:drawable="@drawable/appicon_lines" />
</adaptive-icon>
`);
}

const browser = await openBrowser();
try {
  for (const size of [512, 1024]) {
    const page = await browser.page({ width: size, height: size, scale: 1 });
    await page.goto(`data:text/html,${encodeURIComponent(`<meta name="viewport" content="width=device-width"><body style="margin:0">${file(sun + face(4.7, true)).replace(`width="${SIZE}" height="${SIZE}"`, `width="${size}" height="${size}" style="display:block"`)}`)}`);
    await page.shot(`${root}docs/store-assets/icon-${size}.png`);
  }
} finally { await browser.close(); }
