// Static server for the game client during development: node game/dev/serve.mjs [port]. The tests that open a browser start their own.
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, join, normalize, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { packIfMissing } from './bank.mjs';

const root = normalize(fileURLToPath(new URL('..', import.meta.url)));
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8', '.json': 'application/json', '.woff2': 'font/woff2', '.png': 'image/png', '.svg': 'image/svg+xml' };

/**
 * @param port 0 takes any that is free
 * @param dress what becomes of the page before it leaves: an app may carry its own
 * @returns the server, once it listens, and its address
 */
export const serve = (port, dress = (page) => page) => new Promise((done, fail) => {
  const server = createServer(async (req, res) => {
    const path = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
    const file = normalize(join(root, path.endsWith('/') ? `${path}index.html` : path));
    if (!file.startsWith(root.endsWith(sep) ? root : root + sep)) { res.writeHead(403).end(); return; }
    try {
      const body = await readFile(file);
      res.writeHead(200, { 'content-type': types[extname(file)] || 'application/octet-stream', 'cache-control': 'no-store' }).end(extname(file) === '.html' ? dress(String(body)) : body);
    } catch { res.writeHead(404).end('Not found'); }
  });
  server.once('error', fail);
  server.listen(port, '127.0.0.1', () => done({ server, url: `http://localhost:${server.address().port}/` }));
});

if (process.argv[1]?.endsWith('serve.mjs')) {
  await packIfMissing();
  console.log((await serve(Number(process.argv[2] || 5180))).url);
}
