import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';

const kept = new Map();
globalThis.location = { hostname: 'localhost' };
globalThis.document = { documentElement: { style: { setProperty() {} } } };
globalThis.localStorage = { getItem: (key) => kept.get(key) ?? null, setItem: (key, text) => { kept.set(key, text); } };
const { Host } = await import('../js/host.js');

const KEY = 'braintrain.save';
const save = (coins, saves) => JSON.stringify({ coins, saves });

/** A tab of the browser: its own window over the storage that all of them share. */
async function tab() {
  globalThis.window = new EventTarget();
  const host = await new Host().connect();
  host.onElsewhere = () => { host.asked = (host.asked ?? 0) + 1; };
  return { host, store: host.store, window: globalThis.window };
}

beforeEach(() => kept.clear());

test('a tab keeps writing while nobody else does', async () => {
  const { store, host } = await tab();
  store.save(save(5, 1));
  store.save(save(10, 2));
  assert.equal(kept.get(KEY), save(10, 2));
  assert.equal(host.asked, undefined);
});

test('the older of two tabs gives way instead of erasing what was won in the other', async () => {
  const old = await tab();
  old.store.save(save(25, 7));
  const recent = await tab();
  assert.equal(recent.store.load(), save(25, 7));
  recent.store.save(save(125, 8));
  old.store.save(save(25, 8));
  old.store.save(save(25, 9));
  assert.equal(kept.get(KEY), save(125, 8));
  assert.equal(old.host.asked, 1);
  assert.equal(recent.host.asked, undefined);
});

test('it notices at once, before it has anything to save', async () => {
  const old = await tab();
  old.store.save(save(25, 7));
  const recent = await tab();
  recent.store.save(save(30, 8));
  old.window.dispatchEvent(new Event('storage'));
  assert.equal(old.host.asked, 1);
  recent.window.dispatchEvent(new Event('storage'));
  assert.equal(recent.host.asked, undefined, 'the late news of its own words is not somebody else');
});

test('of the copies that could not be opened, the one that stays aside is the one with more in it', async () => {
  const { store } = await tab();
  const [long, short] = ['{"facts":{"a":1,"b":2},"saves":90', '{"facts":{},"saves":92'];
  store.aside(short);
  store.aside(long);
  store.aside(short);
  assert.equal(kept.get(`${KEY}.broken`), long);
});

test('the app says what it lives on; a browser, and an app of before, live on nothing', async () => {
  const { host } = await tab();
  const said = () => [host.funding, host.policy];
  assert.deepEqual(said(), [{ ads: false, shop: false }, false]);
  host.greet({ save: null, platform: 'android', version: '2.0', ads: true, shop: false, policy: true });
  assert.deepEqual(said(), [{ ads: true, shop: false }, true]);
  host.greet({ save: null, platform: 'android', version: '1.0' });
  assert.deepEqual(said(), [{ ads: false, shop: false }, false]);
});

test('a browser that forgets or forbids the storage does not stop the game', async () => {
  const { store, host } = await tab();
  store.save(save(5, 1));
  kept.clear();
  store.save(save(10, 2));
  assert.equal(kept.get(KEY), save(10, 2));
  globalThis.localStorage.setItem = () => { throw new Error('private mode'); };
  store.save(save(15, 3));
  store.save(save(20, 4));
  assert.equal(host.asked, undefined);
});
