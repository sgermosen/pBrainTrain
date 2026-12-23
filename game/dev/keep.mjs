// Keeps one headless Chrome open, so that a quick look does not pay for its start. Stop it with Ctrl+C.
//   node game/dev/keep.mjs <file>      then, for the other tools: CHROME_WS=$(cat <file>)
import { writeFile } from 'node:fs/promises';
import { openBrowser } from '../test/browser.mjs';

const browser = await openBrowser();
await writeFile(process.argv[2], browser.endpoint);
console.log(browser.endpoint);
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, async () => { await browser.close(); process.exit(); });
setInterval(() => {}, 1 << 30);
