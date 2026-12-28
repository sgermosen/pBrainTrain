// Takes the wide picture of the Play listing (1024x500) from the game itself: its scene, its train and its logo.
//   node tools/brand/feature.mjs [file.png]      the dev server must be running: node game/dev/serve.mjs
import { fileURLToPath } from 'node:url';
import { openBrowser } from '../../game/test/browser.mjs';

const out = process.argv[2] ?? fileURLToPath(new URL('../../docs/store-assets/feature-1024x500.png', import.meta.url));
const { PORT = 5180, WAIT = 5600 } = process.env;
/** The scene is laid out wider than the picture and shrunk, so that the whole train fits and the size comes out exact. */
const SHRINK = 0.8;
const browser = await openBrowser();
try {
  const page = await browser.page({ width: 512, height: 250, scale: 2, touch: false });
  await page.goto(`http://localhost:${PORT}/?test=7&mute`);
  await page.evaluate(`(async () => {
    const [{ RideScene }, { COSTA }, { logo, LOGO_BOX }, { svg }] = await Promise.all(['scene/ride', 'art/worlds', 'art/logo', 'art/sprites'].map((m) => import('/js/' + m + '.js')));
    const [stage, canvas, sign] = ['div', 'canvas', 'div'].map((tag) => document.createElement(tag));
    sign.innerHTML = svg(logo(), LOGO_BOX);
    Object.assign(stage.style, { position: 'fixed', left: 0, top: 0, width: '${512 / SHRINK}px', height: '${250 / SHRINK}px', transformOrigin: '0 0' });
    Object.assign(canvas.style, { position: 'absolute', left: 0, top: 0, width: '100%', height: '100%' });
    Object.assign(sign.style, { position: 'absolute', left: '${(512 / SHRINK - 268) / 2}px', top: '10px', width: '268px', height: '192px' });
    stage.append(canvas, sign);
    document.body.replaceChildren(stage);
    const scene = new RideScene(canvas, COSTA);
    await scene.load(['musica', 'mundo', 'deporte', 'palabras', 'gold:sabor']);
    stage.style.transform = 'scale(${SHRINK})';
    scene.measure = () => {};
    scene.hitch([{ topic: 'musica' }, { topic: 'mundo' }, { topic: 'sabor', gold: true }, { topic: 'deporte' }, { topic: 'palabras' }]);
    scene.setCombo(2);
    scene.start();
  })()`);
  await page.pause(Number(WAIT));
  await page.shot(out);
  if (page.errors.length) throw new Error(page.errors.join('\n'));
} finally { await browser.close(); }
