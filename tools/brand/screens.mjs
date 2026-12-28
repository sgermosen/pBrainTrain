// Puts a title over screens of the game, at the size that Google Play asks for (1080x1920).
//   SCALE=3 node game/dev/tour.mjs <folder> 360x640 first 5:miss week       takes the screens
//   node tools/brand/screens.mjs <folder> [out]                             puts the titles on them
// The dev server must be running: node game/dev/serve.mjs
import { mkdir, readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { openBrowser } from '../../game/test/browser.mjs';

const [from, out = fileURLToPath(new URL('../../docs/store-assets/phone', import.meta.url))] = process.argv.slice(2);
const { PORT = 5180 } = process.env;
const SCREENS = [
  ['first-3-card-1', 'Acierta y engancha el vagón', '#6C4DFF', '#8F74FF'],
  ['5-miss-2-yard-1', 'Tú escoges por qué vía sale', '#0E9FC9', '#35BFE6'],
  ['first-5-gold-2', 'Tres iguales se funden en oro', '#F0901A', '#FFB02E'],
  ['5-miss-5-wrong', 'Si fallas, un rival se lo lleva', '#E23A6E', '#FF5F8D'],
  ['5-miss-4-inspector', '¿Qué pasó por la ventana?', '#17893B', '#35BF5C'],
  ['week-1-map', 'Doce estaciones junto al mar', '#6C4DFF', '#8F74FF'],
  ['5-miss-5-right', 'Cada respuesta trae su porqué', '#0E9FC9', '#35BFE6'],
  ['5-miss-7-arrival-end', 'Llega con carbón y gana estrellas', '#F0901A', '#FFB02E'],
];

await mkdir(out, { recursive: true });
const browser = await openBrowser();
try {
  await Promise.all(SCREENS.map(async ([name, title, dark, light], i) => {
    const picture = `data:image/png;base64,${await readFile(`${from}/360-${name}.png`, 'base64')}`;
    const page = await browser.page({ width: 360, height: 640, scale: 3, touch: false });
    await page.goto(`http://localhost:${PORT}/?test=7&mute`);
    await page.evaluate(`(async () => {
      const [{ sticker, spark }, { svg }] = await Promise.all(['logo', 'sprites'].map((m) => import('/js/art/' + m + '.js')));
      const box = (style, html = '') => { const el = document.createElement('div'); el.innerHTML = html; Object.assign(el.style, { position: 'absolute' }, style); return el; };
      const drawing = (inner, size, style) => box({ width: size + 'px', height: size + 'px', ...style }, svg(inner, { x: -42, y: -42, w: 84, h: 84 }));
      const stage = box({ position: 'fixed', inset: 0, overflow: 'hidden', background: 'repeating-conic-gradient(from 4deg at 50% 62%, ${light} 0 15deg, ${dark} 15deg 30deg)' });
      const title = box({ left: '18px', right: '18px', top: '14px', height: '74px', display: 'grid', placeItems: 'center', textAlign: 'center', textWrap: 'balance', font: "31px/1.12 'Lilita One'", color: '#fff', webkitTextStroke: '7px #2B1650', paintOrder: 'stroke fill' }, ${JSON.stringify(title)});
      const phone = box({ left: '30px', top: '100px', width: '300px', height: '533px', boxSizing: 'border-box', borderRadius: '26px', border: '5px solid #2B1650', boxShadow: '0 0 0 4px #fff, 0 12px 22px rgba(30, 10, 70, .35)', background: 'url(${picture}) 0 0 / 100% 100%' });
      const extra = ${i % 2} ? [drawing(spark(), 58, { left: '-4px', top: '78px' }), drawing(spark(), 38, { right: '6px', top: '590px' })] : [drawing(spark(), 58, { right: '-4px', top: '78px' }), drawing(spark(), 38, { left: '6px', top: '590px' })];
      stage.append(phone, title, ...extra);
      document.body.replaceChildren(stage);
      await document.fonts.load("31px 'Lilita One'");
      await new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done)));
    })()`);
    await page.shot(`${out}/${i + 1}.png`);
    if (page.errors.length) throw new Error(page.errors.join('\n'));
  }));
} finally { await browser.close(); }
