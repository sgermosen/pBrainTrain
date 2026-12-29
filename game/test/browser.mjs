// Minimal Chrome driver over the DevTools protocol: enough to play the game in tests without dependencies.
import { spawn } from 'node:child_process';
import { existsSync, readdirSync } from 'node:fs';
import { mkdtemp, rm, writeFile } from 'node:fs/promises';
import { constants, setPriority, tmpdir } from 'node:os';
import { join } from 'node:path';

/** The headless shell that Playwright downloads: it draws without a window or a graphics card, so a busy computer slows it down far less. */
function shells() {
  const home = join(process.env.LOCALAPPDATA ?? join(process.env.HOME ?? '', '.cache'), 'ms-playwright');
  if (!existsSync(home)) return [];
  return readdirSync(home).filter((name) => name.startsWith('chromium_headless_shell')).sort().reverse()
    .flatMap((name) => ['chrome-headless-shell-win64/chrome-headless-shell.exe', 'chrome-headless-shell-linux64/chrome-headless-shell', 'chrome-linux/headless_shell'].map((file) => join(home, name, file)));
}

const CANDIDATES = [process.env.CHROME_PATH, ...shells(), 'C:/Program Files/Google/Chrome/Application/chrome.exe', '/usr/bin/google-chrome', '/usr/bin/chromium', '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome'];
const pause = (ms) => new Promise((done) => { setTimeout(done, ms); });

const found = () => CANDIDATES.find((p) => p && existsSync(p));
/** Whether the tests that need a browser can run here. */
export const hasBrowser = () => Boolean(process.env.CHROME_WS || found());

async function launch() {
  const binary = found();
  if (!binary) throw new Error('Chrome not found: set CHROME_PATH');
  const profile = await mkdtemp(join(tmpdir(), 'bt-chrome-'));
  const child = spawn(binary, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profile}`, '--no-first-run', '--no-default-browser-check',
    '--disable-extensions', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows', '--disable-background-networking', '--disable-component-update', '--disable-sync', '--hide-scrollbars', '--mute-audio',
    '--autoplay-policy=no-user-gesture-required', ...(process.env.CI ? ['--no-sandbox'] : []), 'about:blank'], { stdio: ['ignore', 'ignore', 'pipe'] });
  const endpoint = await new Promise((done, fail) => {
    let log = '';
    const timer = setTimeout(() => fail(new Error(`Chrome did not start: ${log.slice(-400)}`)), 60000);
    child.stderr.on('data', (chunk) => { log += chunk; const m = log.match(/DevTools listening on (ws:\S+)/); if (m) { clearTimeout(timer); done(m[1]); } });
    child.on('exit', (code) => fail(new Error(`Chrome exited with ${code}`)));
  });
  return { child, profile, endpoint };
}

/** Starts Chrome, or uses the one of game/dev/keep.mjs when CHROME_WS has its address. */
export async function openBrowser() {
  const kept = process.env.CHROME_WS;
  const { child, profile, endpoint } = kept ? { endpoint: kept } : await launch();
  const socket = new WebSocket(endpoint);
  await new Promise((done, fail) => { socket.onopen = done; socket.onerror = fail; });
  let id = 0;
  const waiting = new Map();
  const listeners = new Set();
  socket.onmessage = ({ data }) => {
    const message = JSON.parse(data);
    if (message.id) { const w = waiting.get(message.id); waiting.delete(message.id); if (message.error) w.fail(new Error(message.error.message)); else w.done(message.result); } else listeners.forEach((l) => l(message));
  };
  const send = (method, params = {}, sessionId) => new Promise((done, fail) => { id += 1; waiting.set(id, { done, fail }); socket.send(JSON.stringify({ id, method, params, sessionId })); });

  const contexts = new Set();
  /** On a busy computer the page under test has to come first, or it draws one frame per second. */
  const hurry = async () => {
    if (process.env.CI) return;
    const { processInfo } = await send('SystemInfo.getProcessInfo');
    for (const id of [0, ...processInfo.map((p) => p.id)]) try { setPriority(id, constants.priority.PRIORITY_ABOVE_NORMAL); } catch { /* it has just gone */ }
  };
  return {
    endpoint,
    /** @param beside another page, to be a second tab that shares its storage */
    async page({ width = 390, height = 844, scale = 2, touch = true, beside = null } = {}) {
      // A context of its own: nothing is shared with other pages, and none of them is ever in the background. It goes
      // away with whoever opened it, also when a script is cut: a page left alone goes on drawing the train for nobody.
      const { browserContextId } = beside ?? await send('Target.createBrowserContext', { disposeOnDetach: true });
      contexts.add(browserContextId);
      const { targetId } = await send('Target.createTarget', { url: 'about:blank', browserContextId, newWindow: true });
      const { sessionId } = await send('Target.attachToTarget', { targetId, flatten: true });
      await hurry();
      const call = (method, params) => send(method, params, sessionId);
      const errors = [];
      listeners.add((m) => {
        if (m.sessionId !== sessionId) return;
        if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text);
        if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') errors.push(m.params.args.map((a) => a.value ?? a.description).join(' '));
        if (m.method === 'Log.entryAdded' && m.params.entry.level === 'error') errors.push(`${m.params.entry.text} ${m.params.entry.url ?? ''}`);
      });
      await Promise.all([call('Page.enable'), call('Runtime.enable'), call('Log.enable')]);
      await call('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: scale, mobile: touch });
      if (touch) await call('Emulation.setTouchEmulationEnabled', { enabled: true });
      await call('Page.addScriptToEvaluateOnNewDocument', { source: 'addEventListener("pointercancel", () => { window.givenUp = (window.givenUp ?? 0) + 1; }, { capture: true });' });
      const evaluate = async (expression) => {
        const { result, exceptionDetails } = await call('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
        if (exceptionDetails) throw new Error(exceptionDetails.exception?.description ?? exceptionDetails.text);
        return result.value;
      };
      let touched = 0;
      /** Two taps in less than this are a double one for the game, and a person who means two takes longer. */
      const rest = () => pause(touched + 360 - Date.now());
      const page = {
        errors, call, evaluate, pause, browserContextId,
        goto: async (url) => { await call('Page.navigate', { url }); await hurry(); await page.until('document.readyState === "complete"', 60000); },
        until: async (expression, timeout = 30000) => {
          const end = Date.now() + timeout;
          for (;;) {
            const value = await evaluate(`(() => { try { return ${expression}; } catch { return null; } })()`);
            if (value) return value;
            if (Date.now() > end) throw new Error(`Timed out waiting for: ${expression}`);
            await pause(60);
          }
        },
        /** A finger on a point of the screen, whatever is there. When the page is late the browser gives the touch up, and a person touches again. */
        touch: async ({ x, y }) => {
          for (let turn = 0; turn < 3; turn += 1) {
            await rest();
            const lost = await evaluate('window.givenUp ?? 0');
            // No pause between both events: on a busy machine any wait turns the tap into a long press.
            const start = call('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] });
            await Promise.all([start, call('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })]);
            touched = Date.now();
            // A tap may take the page away, and then there is nobody to ask.
            if (await evaluate('window.givenUp ?? 0').catch(() => lost) === lost) return;
          }
        },
        /** Real input at the centre of the element, so overlays and hidden buttons fail like they would for a person.
         *  What is out of sight is scrolled to, as a person would, and noted in `scrolled`. What is moving is waited for: by the
         *  time that the finger comes down it is not there any more. */
        tap: async (selector) => {
          await rest();
          const spot = await page.until(`(() => { const el = document.querySelector(${JSON.stringify(selector)}); if (!el || el.disabled) return null; const r = el.getBoundingClientRect(); if (!r.width) return null; const x = r.left + r.width / 2, y = r.top + r.height / 2; const top = document.elementFromPoint(x, y); if (el.contains(top)) { const now = performance.now(), was = window.spotted?.el === el ? window.spotted : { x, y, since: now, first: now }; const same = Math.hypot(was.x - x, was.y - y) < 2; window.spotted = { el, x, y, since: same ? was.since : now, first: was.first }; return now - window.spotted.since > 40 || now - was.first > 1500 ? { x, y } : null; } const box = (() => { for (let p = el.parentElement; p; p = p.parentElement) if (/auto|scroll/.test(getComputedStyle(p).overflowY) && p.scrollHeight > p.clientHeight) return p.getBoundingClientRect(); return { top: 0, bottom: innerHeight }; })(); if (x < 0 || x > innerWidth || y < Math.max(0, box.top) || y > Math.min(innerHeight, box.bottom)) { el.scrollIntoView({ block: 'nearest', behavior: 'instant' }); (window.scrolledTo ??= new Set()).add(${JSON.stringify(selector)}); } return null; })()`);
          await page.touch(spot);
        },
        shot: async (file) => { const { data } = await call('Page.captureScreenshot', { format: 'png' }); await writeFile(file, Buffer.from(data, 'base64')); },
        close: () => { contexts.delete(browserContextId); return send('Target.disposeBrowserContext', { browserContextId }); },
      };
      return page;
    },
    async close() {
      if (kept) {
        await Promise.all([...contexts].map((browserContextId) => send('Target.disposeBrowserContext', { browserContextId }).catch(() => {})));
        socket.close();
        return;
      }
      // Chrome may drop the connection before it answers, so its exit is the signal to wait for.
      const gone = new Promise((done) => { child.once('exit', done); });
      send('Browser.close').catch(() => {});
      await Promise.race([gone, pause(8000).then(() => child.kill())]);
      await rm(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }).catch(() => {});
    },
  };
}
