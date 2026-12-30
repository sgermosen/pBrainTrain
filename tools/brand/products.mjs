// Draws the picture of each product that the stores sell, from the art that the game draws with: no words, as Google Play asks.
//   node tools/brand/products.mjs [folder]
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { at, coin, loco } from '../../game/js/art/sprites.js';
import { openBrowser } from '../../game/test/browser.mjs';

const out = process.argv[2] ?? fileURLToPath(new URL('../../docs/store-assets/products', import.meta.url));
const SIZE = 512;
const heap = (spots, scale) => spots.map(([x, y, turn]) => at(x, y, coin(), scale, { rotate: turn })).join('');
const rays = Array.from({ length: 12 }, (_, i) => `<path d="M256,256 L${[i, i + 0.5].map((k) => { const a = (k / 12) * 2 * Math.PI; return `${(256 + 400 * Math.cos(a)).toFixed(1)},${(256 + 400 * Math.sin(a)).toFixed(1)}`; }).join(' L')} Z"/>`).join('');
const tile = (id, light, dark, inner) => `<svg xmlns="http://www.w3.org/2000/svg" width="${SIZE}" height="${SIZE}" viewBox="0 0 512 512"><defs><radialGradient id="${id}" r=".75"><stop stop-color="${light}"/><stop offset="1" stop-color="${dark}"/></radialGradient><clipPath id="${id}t"><rect width="512" height="512" rx="96"/></clipPath></defs>
  <g clip-path="url(#${id}t)"><rect width="512" height="512" fill="url(#${id})"/><g fill="#fff" opacity=".13">${rays}</g><ellipse cx="256" cy="408" rx="172" ry="20" fill="#2B1650" opacity=".22"/>${inner}</g></svg>`;

const products = {
  coins_300: tile('a', '#8E76FF', '#4A2BC8', heap([[176, 322, -10], [336, 322, 12], [256, 206, 0]], 6.4)),
  coins_1000: tile('b', '#4FD3CB', '#067C7C', heap([[108, 352, -14], [404, 352, 14], [206, 352, -6], [306, 352, 8], [158, 262, -8], [256, 262, 0], [354, 262, 10], [208, 172, -6], [304, 172, 8]], 4.6)),
  golden_ticket: tile('c', '#FF8FC2', '#CF2A79', at(20, 408, loco('joy', 'dorada'), 4.05)),
};

mkdirSync(out, { recursive: true });
const browser = await openBrowser();
try {
  const page = await browser.page({ width: SIZE, height: SIZE, scale: 1, touch: false });
  // Google Play wants 32 bits: the corners that are cut keep the fourth channel, with a see-through page behind.
  await page.call('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } });
  for (const [id, art] of Object.entries(products)) {
    await page.evaluate(`document.documentElement.innerHTML = '<body style="margin:0;background:none">' + ${JSON.stringify(art)}`);
    await page.pause(300);
    const { data } = await page.call('Page.captureScreenshot', { format: 'png' });
    const png = Buffer.from(data, 'base64');
    if (png.readUInt32BE(16) !== SIZE || png[25] !== 6) throw new Error(`${id}: ${png.readUInt32BE(16)} wide, colour type ${png[25]}`);
    writeFileSync(join(out, `${id}.png`), png);
    console.log(id, png.length);
  }
} finally { await browser.close(); }
