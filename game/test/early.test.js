import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const read = (file) => readFileSync(new URL(`../${file}`, import.meta.url), 'utf8');

test('whoever cannot start the game is told so, and nobody else', () => {
  for (const type of ['error', 'unhandledrejection']) {
    const window = new EventTarget();
    const words = { textContent: 'Calentando la caldera…' };
    let boot = { firstElementChild: words };
    runInNewContext(read('js/early.js'), { window, document: { getElementById: () => boot } });
    assert.equal(words.textContent, 'Calentando la caldera…');
    window.dispatchEvent(new Event(type));
    assert.match(words.textContent, /ábrelo otra vez/);
    boot = null;
    window.dispatchEvent(new Event(type));
  }
});

test('it comes before the game and is written for browsers that cannot read the game', () => {
  const page = read('index.html');
  assert.ok(page.indexOf('js/early.js') > 0 && page.indexOf('js/early.js') < page.indexOf('js/main.js'));
  assert.doesNotMatch(read('js/early.js'), /=>|`|\?\.|\?\?|\b(const|let|import|export|await)\b/);
});
