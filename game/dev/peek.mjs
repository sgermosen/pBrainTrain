// Runs a list of steps in one page and takes pictures, for a quick look while building.
//   node game/dev/peek.mjs <folder> <WxH> <url> "<js>" "@name" "~300" "#selector" …
// Each step is JavaScript to run, "@name" for a picture, "~ms" to wait or "#css" to tap.
import { openBrowser } from '../test/browser.mjs';

const [out, size, url, ...steps] = process.argv.slice(2);
const [width, height] = size.split('x').map(Number);
const browser = await openBrowser();
const page = await browser.page({ width, height, scale: 1.5 });
try {
  await page.goto(`http://localhost:5180/${url}`);
  for (const step of steps) {
    if (step[0] === '@') await page.shot(`${out}/${step.slice(1)}.png`);
    else if (step[0] === '~') await page.pause(Number(step.slice(1)));
    else if (step.startsWith('until ')) await page.until(step.slice(6));
    else if (step.startsWith('tap ')) await page.tap(step.slice(4));
    else console.log(JSON.stringify(await page.evaluate(step)));
  }
} catch (error) { console.log('FAILED', error.message); process.exitCode = 1; } finally {
  console.log('page errors:', page.errors.length ? page.errors : 'none');
  await browser.close();
}
