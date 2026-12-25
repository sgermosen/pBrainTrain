import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const read = (file) => readFileSync(new URL(`../${file}`, import.meta.url), 'utf8');

const LOADING = 'Calentando la caldera…';

/** The page while it loads, as far as this script knows it. */
function load({ modules = true } = {}) {
  const listeners = [];
  const words = { textContent: LOADING };
  const listen = (type, listener, capture = false) => { listeners.push({ type, listener, capture }); };
  const page = {
    boot: { firstElementChild: words },
    get text() { return words.textContent; },
    /** What happens to a piece of the page does not bubble: the window hears it on its way down or not at all. */
    hear(type, piece) { for (const l of listeners) if (l.type === type && (l.capture || !piece)) l.listener({ target: piece ?? {} }); },
  };
  const document = { getElementById: () => page.boot, createElement: () => (modules ? { noModule: false } : {}), addEventListener: listen };
  runInNewContext(read('js/early.js'), { window: { addEventListener: listen }, document });
  return page;
}

test('whoever cannot start the game is told so, and nobody else', () => {
  for (const [type, piece] of [['error'], ['unhandledrejection'], ['error', { tagName: 'SCRIPT', type: 'module' }]]) {
    const page = load();
    page.hear('DOMContentLoaded');
    page.hear('error', { tagName: 'LINK', type: '' });
    page.hear('error', { tagName: 'SCRIPT', type: '' });
    assert.equal(page.text, LOADING);
    page.hear(type, piece);
    assert.match(page.text, /ábrelo otra vez/, `${type} ${piece?.tagName ?? ''}`);
    page.boot = null;
    page.hear(type, piece);
  }
});

test('a browser that does not know modules skips the game without an error, and it is told too', () => {
  const page = load({ modules: false });
  assert.equal(page.text, LOADING);
  page.hear('DOMContentLoaded');
  assert.match(page.text, /necesita una actualización/);
});

test('it comes before the game and is written for browsers that cannot read the game', () => {
  const page = read('index.html');
  assert.ok(page.indexOf('js/early.js') > 0 && page.indexOf('js/early.js') < page.indexOf('js/main.js'));
  assert.doesNotMatch(read('js/early.js'), /=>|`|\?\.|\?\?|\b(const|let|import|export|await)\b/);
});
